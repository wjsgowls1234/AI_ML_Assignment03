using System.Collections.Generic;
using UnityEngine;

// 손이 Mia의 몸통을 뚫지 않게 하는 보정 (Unity 쪽, Mia의 실제 몸 크기 기준)
//
// 동작
//  1) 시작할 때 Mia의 body 메시에서 골반·허리·가슴 뼈에 붙은 정점만 모아, 뼈마다 타원체(몸통 부피)를 만든다.
//  2) 애니메이션이 적용된 뒤(LateUpdate) 손가락이 몸에 들어가면 먼저 손목을 꺾어 손가락을 빼고,
//     그래도 손·아래팔이 들어가 있으면 팔꿈치와 어깨를 살짝 돌려(2-bone IK) 손을 몸 밖으로 꺼낸다.
//     손가락 위치는 Mia의 실제 손가락 뼈로 계산한다 (데이터에는 손 방향이 없어서 Mia 손은 기본 모양 그대로라
//     아래팔 방향으로만 추정하면 손끝이 몸을 뚫는 걸 놓침).
//  3) 갑자기 튀지 않게 밀어내는 양을 부드럽게 바꾼다.
// 사용법: Mia(Animator가 있는 오브젝트)에 붙이기 → Play. 몸통 타원체는 Scene 화면에서 오브젝트를 선택하면 초록 선으로 보임.
[DefaultExecutionOrder(1000)]
public class HandBodyFix : MonoBehaviour
{
    public Animator model;                         // 비워두면 이 오브젝트의 Animator
    public SkinnedMeshRenderer bodyRenderer;       // 비워두면 이름이 "body"인 메시

    [Header("몸통 크기")]
    [Tooltip("몸통 타원체를 메시보다 이만큼 키움 (1 = 그대로)")]
    [Range(0.9f, 1.4f)] public float bodyInflate = 1.08f;
    [Tooltip("손을 몸 표면에서 이만큼 띄움 (m)")]
    [Range(0f, 0.05f)] public float margin = 0.01f;

    [Header("손")]
    [Tooltip("손가락 뼈가 없을 때만 사용: 손 길이 = 아래팔 길이 x 이 값")]
    [Range(0.2f, 0.8f)] public float handLengthRatio = 0.45f;
    [Tooltip("손가락을 빼려고 손목을 꺾을 수 있는 최대 각도 (도)")]
    [Range(0f, 80f)] public float maxWristBend = 50f;
    [Tooltip("밀어내기 반응 속도 (클수록 빨리 따라감)")]
    public float pushInSpeed = 30f;
    public float releaseSpeed = 8f;

    public bool showGizmos = true;

    [Header("확인용 (Play 중 값이 바뀜)")]
    public int bodyParts;                          // 몸통 타원체 수
    public float leftInsideCm, rightInsideCm;      // 보정 전 손이 몸에 들어간 깊이 (cm)
    public float leftAfterCm, rightAfterCm;        // 보정 후 남은 깊이 (cm)

    class Ellipsoid { public Transform bone; public Vector3 center; public Vector3 radii; }
    readonly List<Ellipsoid> body = new List<Ellipsoid>();

    class Arm
    {
        public Transform upper, lower, hand;
        public Vector3 offset;                     // 지금 적용 중인 손 이동량 (월드)
        public Quaternion wrist = Quaternion.identity;   // 지금 적용 중인 손목 꺾음 (월드 회전 차이)
        public Quaternion origU, origL, origH, setU, setL, setH;
        public bool hasSet;
        public List<Transform[]> fingers = new List<Transform[]>();   // (마디, 끝마디) 쌍
    }
    Arm left, right;
    float unit = 1f;                               // 캐릭터 키 / 1.7m (씬 단위가 미터가 아닐 때 여유 간격·최대 이동량을 맞춤)

    void Start()
    {
        if (model == null) model = GetComponent<Animator>();
        if (model == null || !model.isHuman) { Debug.LogError("[HandBodyFix] Humanoid Animator(Mia)를 넣어주세요"); enabled = false; return; }
        if (bodyRenderer == null)
        {
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.name == "body") { bodyRenderer = r; break; }
        }
        if (bodyRenderer == null) { Debug.LogError("[HandBodyFix] body 메시(SkinnedMeshRenderer)를 찾지 못했어요. Body Renderer 칸에 넣어주세요"); enabled = false; return; }

        var headT = model.GetBoneTransform(HumanBodyBones.Head);
        var footT = model.GetBoneTransform(HumanBodyBones.LeftFoot);
        if (headT != null && footT != null) unit = Mathf.Max((headT.position.y - footT.position.y) * 1.08f / 1.7f, 1e-3f);
        left = MakeArm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
        right = MakeArm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
        if (left == null || right == null) { Debug.LogError("[HandBodyFix] 팔 뼈를 찾지 못했어요"); enabled = false; return; }
        BuildBody();
    }

    // SkinnedMeshRenderer를 지금 자세로 구운 정점의 '월드 좌표'.
    // BakeMesh 결과에 스케일이 들어가는지가 Unity 버전·설정마다 달라서, 여러 방법 중 렌더러의 실제 범위(bounds)와 가장 잘 맞는 것을 고른다.
    static Vector3[] BakedWorldVertices(SkinnedMeshRenderer r)
    {
        Vector3[] best = null; float bestScore = float.MaxValue;
        Bounds target = r.bounds;
        foreach (bool useScale in new[] { false, true })
        {
            var m = new Mesh();
            r.BakeMesh(m, useScale);
            var v = m.vertices;
            Object.DestroyImmediate(m);
            if (v.Length == 0) continue;
            foreach (var M in new[] { r.transform.localToWorldMatrix, Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one) })
            {
                var w = new Vector3[v.Length];
                Vector3 mn = Vector3.one * float.MaxValue, mx = Vector3.one * float.MinValue;
                for (int i = 0; i < v.Length; i++) { w[i] = M.MultiplyPoint3x4(v[i]); mn = Vector3.Min(mn, w[i]); mx = Vector3.Max(mx, w[i]); }
                float score = ((mn + mx) * 0.5f - target.center).magnitude + ((mx - mn) - target.size).magnitude;
                if (score < bestScore) { bestScore = score; best = w; }
            }
        }
        return best ?? new Vector3[0];
    }

    Arm MakeArm(HumanBodyBones u, HumanBodyBones l, HumanBodyBones h)
    {
        var a = new Arm { upper = model.GetBoneTransform(u), lower = model.GetBoneTransform(l), hand = model.GetBoneTransform(h) };
        if (a.upper == null || a.lower == null || a.hand == null) return null;
        bool isLeft = h == HumanBodyBones.LeftHand;
        // 손가락: (Proximal, Intermediate, Distal) 순서. 엄지·검지·중지·약지·새끼
        int first = isLeft ? (int)HumanBodyBones.LeftThumbProximal : (int)HumanBodyBones.RightThumbProximal;
        for (int f = 0; f < 5; f++)
        {
            var p = model.GetBoneTransform((HumanBodyBones)(first + f * 3));
            var m = model.GetBoneTransform((HumanBodyBones)(first + f * 3 + 1));
            var d = model.GetBoneTransform((HumanBodyBones)(first + f * 3 + 2));
            if (d != null && (m != null || p != null)) a.fingers.Add(new[] { m != null ? m : p, d, p != null ? p : m });
        }
        Debug.Log("[HandBodyFix] " + (isLeft ? "왼손" : "오른손") + " 손가락 뼈 " + a.fingers.Count + "개 사용" + (a.fingers.Count == 0 ? " (없어서 아래팔 방향으로 추정)" : ""));
        return a;
    }

    // 손가락 끝·마디 위치 (손가락 뼈가 없으면 아래팔 방향으로 추정)
    List<Vector3> HandPoints(Arm a)
    {
        var pts = new List<Vector3>();
        if (a.fingers.Count > 0)
        {
            foreach (var f in a.fingers)
            {
                Vector3 mid = f[0].position, dist = f[1].position;
                pts.Add(f[2].position);                                   // 손가락 뿌리 마디
                pts.Add(dist);
                pts.Add(dist + (dist - mid) * 0.8f);                       // 손가락 끝 (끝마디 길이만큼 연장)
            }
        }
        else
        {
            Vector3 dir = a.hand.position - a.lower.position;
            pts.Add(a.hand.position + dir * handLengthRatio * 0.5f);
            pts.Add(a.hand.position + dir * handLengthRatio);
        }
        return pts;
    }

    Vector3 Outward(Arm a)
    {
        Vector3 o = a.hand.position - model.GetBoneTransform(HumanBodyBones.Hips).position;
        o.y = 0;
        return o;
    }

    void BuildBody()
    {
        body.Clear();
        // 몸통 뼈: 목(또는 머리)에서 골반까지 거슬러 올라가는 모든 뼈 (Humanoid에 연결 안 된 Spine1·Spine2 같은 뼈도 포함)
        var torso = new List<Transform>();
        var hipsT = model.GetBoneTransform(HumanBodyBones.Hips);
        var top = model.GetBoneTransform(HumanBodyBones.Neck);
        if (top == null) top = model.GetBoneTransform(HumanBodyBones.Head);
        for (var t = top != null ? top.parent : null; t != null; t = t.parent)
        {
            torso.Add(t);
            if (t == hipsT) break;
        }
        if (!torso.Contains(hipsT) && hipsT != null) torso.Add(hipsT);
        var mesh = bodyRenderer.sharedMesh;
        var weights = mesh.boneWeights;
        var bones = bodyRenderer.bones;
        if (weights == null || weights.Length == 0) { Debug.LogError("[HandBodyFix] body 메시에 뼈 가중치가 없어요"); return; }

        var verts = BakedWorldVertices(bodyRenderer);      // 지금 자세의 정점 (월드 좌표)
        var tr = bodyRenderer.transform;
        var perBone = new Dictionary<Transform, List<Vector3>>();
        foreach (var t in torso) perBone[t] = new List<Vector3>();
        for (int i = 0; i < verts.Length && i < weights.Length; i++)
        {
            var w = weights[i];
            if (w.weight0 < 0.5f || w.boneIndex0 >= bones.Length) continue;
            var bt = bones[w.boneIndex0];
            if (bt == null || !perBone.ContainsKey(bt)) continue;
            perBone[bt].Add(bt.InverseTransformPoint(verts[i]));
        }

        foreach (var kv in perBone)
        {
            if (kv.Value.Count < 30) continue;
            var lo = new Vector3(); var hi = new Vector3();
            for (int ax = 0; ax < 3; ax++)
            {
                var vals = new List<float>(kv.Value.Count);
                foreach (var p in kv.Value) vals.Add(p[ax]);
                vals.Sort();
                lo[ax] = vals[(int)(vals.Count * 0.03f)];
                hi[ax] = vals[(int)(vals.Count * 0.97f)];
            }
            // 상자에 꼭 맞는 타원체는 모서리를 놓치므로 조금 키움
            body.Add(new Ellipsoid { bone = kv.Key, center = (lo + hi) * 0.5f, radii = (hi - lo) * 0.5f * 1.1f });
        }
        bodyParts = body.Count;
        Debug.Log("[HandBodyFix] 몸통 타원체 " + body.Count + "개를 만들었어요 (" + string.Join(", ", body.ConvertAll(e => e.bone.name)) + ")");
    }

    // p가 몸통 안이면 밖으로 꺼낼 월드 벡터, 아니면 zero
    Vector3 PushOut(Vector3 p, Vector3 outward)
    {
        Vector3 best = Vector3.zero;
        foreach (var e in body)
        {
            Vector3 s = e.bone.lossyScale;
            float sc = Mathf.Max(1e-5f, (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f);
            Vector3 r = e.radii * bodyInflate + Vector3.one * (margin * unit / sc);
            Vector3 l = e.bone.InverseTransformPoint(p) - e.center;
            Vector3 q = new Vector3(l.x / r.x, l.y / r.y, l.z / r.z);
            float m = q.magnitude;
            if (m >= 1f) continue;
            if (m < 1e-4f)                                   // 정중앙이면 손이 있는 바깥쪽으로
            {
                Vector3 od = e.bone.InverseTransformDirection(outward);
                q = new Vector3(od.x / r.x, od.y / r.y, od.z / r.z);
                if (q.sqrMagnitude < 1e-10f) q = Vector3.right;
                m = 1e-4f;
                q = q.normalized * m;
            }
            Vector3 target = Vector3.Scale(q / m, r);
            Vector3 push = e.bone.TransformVector(target - l);
            if (push.sqrMagnitude > best.sqrMagnitude) best = push;
        }
        return best;
    }

    Vector3 NeededShift(Arm a)
    {
        Vector3 el = a.lower.position, wr = a.hand.position;
        Vector3 dir = wr - el;
        if (dir.magnitude < 1e-5f) return Vector3.zero;
        Vector3 outward = Outward(a);
        Vector3 best = Vector3.zero; float bestN = 0f;
        foreach (float s in new[] { 0.5f, 0.75f, 1f })                 // 아래팔 중간 ~ 손목
        {
            Vector3 v = PushOut(el + dir * s, outward) / s;              // 팔꿈치 기준 회전이므로 손목은 1/s배 움직여야 함
            if (v.magnitude > bestN) { best = v; bestN = v.magnitude; }
        }
        foreach (var p in HandPoints(a))                                // 손가락: 손 전체를 그만큼 옮김
        {
            Vector3 v = PushOut(p, outward);
            if (v.magnitude > bestN) { best = v; bestN = v.magnitude; }
        }
        return Vector3.ClampMagnitude(best, 0.25f * unit);
    }

    // 손가락이 몸에 들어갔으면 손목을 꺾어서 빼는 회전 (월드 회전 차이). 손목 자체는 안 움직임
    Quaternion NeededWrist(Arm a)
    {
        Vector3 w = a.hand.position, outward = Outward(a);
        Quaternion q = Quaternion.identity;
        float total = 0f;
        for (int it = 0; it < 3; it++)
        {
            Vector3 bestP = Vector3.zero, bestV = Vector3.zero;
            foreach (var p0 in HandPoints(a))
            {
                Vector3 p = w + q * (p0 - w);
                Vector3 v = PushOut(p, outward);
                if (v.sqrMagnitude > bestV.sqrMagnitude) { bestV = v; bestP = p; }
            }
            if (bestV.sqrMagnitude < 1e-8f) break;
            Vector3 r = bestP - w;
            Vector3 axis = Vector3.Cross(r, bestV);
            if (r.magnitude < 1e-4f || axis.sqrMagnitude < 1e-12f) break;
            float ang = Mathf.Atan2(bestV.magnitude, r.magnitude) * Mathf.Rad2Deg * 1.1f;
            ang = Mathf.Min(ang, maxWristBend - total);
            if (ang <= 0.01f) break;
            q = Quaternion.AngleAxis(ang, axis.normalized) * q;
            total += ang;
        }
        return q;
    }

    static void TwoBoneIK(Transform A, Transform B, Transform C, Vector3 t)
    {
        Vector3 a = A.position, b = B.position, c = C.position;
        float lab = (b - a).magnitude, lcb = (c - b).magnitude;
        if (lab < 1e-5f || lcb < 1e-5f) return;
        float lat = Mathf.Clamp((t - a).magnitude, Mathf.Abs(lab - lcb) + 1e-4f, lab + lcb - 1e-4f);

        // 1) 어깨-손 거리를 맞추도록 팔꿈치 굽힘 조정
        float ac_ab0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((c - a).normalized, (b - a).normalized), -1f, 1f));
        float ba_bc0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((a - b).normalized, (c - b).normalized), -1f, 1f));
        float ac_ab1 = Mathf.Acos(Mathf.Clamp((lcb * lcb - lab * lab - lat * lat) / (-2f * lab * lat), -1f, 1f));
        float ba_bc1 = Mathf.Acos(Mathf.Clamp((lat * lat - lab * lab - lcb * lcb) / (-2f * lab * lcb), -1f, 1f));
        Vector3 ax0 = Vector3.Cross(c - a, b - a);
        if (ax0.sqrMagnitude < 1e-10f) ax0 = Vector3.Cross(c - a, Vector3.up);
        if (ax0.sqrMagnitude < 1e-10f) ax0 = Vector3.right;
        ax0.Normalize();
        A.rotation = Quaternion.AngleAxis((ac_ab1 - ac_ab0) * Mathf.Rad2Deg, ax0) * A.rotation;
        a = A.position; b = B.position; c = C.position;
        Vector3 ax1 = Vector3.Cross(a - b, c - b);
        if (ax1.sqrMagnitude < 1e-10f) ax1 = ax0;
        ax1.Normalize();
        B.rotation = Quaternion.AngleAxis((ba_bc1 - ba_bc0) * Mathf.Rad2Deg, ax1) * B.rotation;

        // 2) 손이 목표 방향을 향하도록 어깨 회전
        a = A.position; c = C.position;
        Vector3 ac = c - a, at = t - a;
        Vector3 ax2 = Vector3.Cross(ac, at);
        if (ax2.sqrMagnitude < 1e-10f) return;
        float ang = Vector3.Angle(ac, at);
        A.rotation = Quaternion.AngleAxis(ang, ax2.normalized) * A.rotation;
    }

    void Fix(Arm a, float dt)
    {
        // 애니메이션이 이번 프레임에 뼈를 새로 넣지 않았다면(렌더 프레임이 FixedUpdate보다 잦을 때),
        // 지난번에 내가 바꾼 회전이 남아 있으므로 원래 회전으로 되돌린 뒤 다시 계산 (누적 방지)
        // 뼈마다 따로 확인 (손 뼈는 애니메이션이 아예 안 건드릴 수도 있음)
        if (a.hasSet)
        {
            if (Quaternion.Angle(a.upper.localRotation, a.setU) < 0.01f) a.upper.localRotation = a.origU;
            if (Quaternion.Angle(a.lower.localRotation, a.setL) < 0.01f) a.lower.localRotation = a.origL;
            if (Quaternion.Angle(a.hand.localRotation, a.setH) < 0.01f) a.hand.localRotation = a.origH;
        }
        a.origU = a.upper.localRotation;
        a.origL = a.lower.localRotation;
        a.origH = a.hand.localRotation;

        float before = NeededShift(a).magnitude * 100f;

        // 1) 손목 꺾기로 손가락 빼기 (부드럽게)
        Quaternion needW = NeededWrist(a);
        float ws = Quaternion.Angle(needW, Quaternion.identity) > Quaternion.Angle(a.wrist, Quaternion.identity) ? pushInSpeed : releaseSpeed;
        a.wrist = Quaternion.Slerp(a.wrist, needW, 1f - Mathf.Exp(-ws * dt));
        a.hand.rotation = a.wrist * a.hand.rotation;

        // 2) 그래도 손·아래팔이 몸 안이면 팔 전체로 손을 꺼냄 (부드럽게)
        Vector3 need = NeededShift(a);
        float speed = need.sqrMagnitude > a.offset.sqrMagnitude ? pushInSpeed : releaseSpeed;
        a.offset = Vector3.Lerp(a.offset, need, 1f - Mathf.Exp(-speed * dt));
        if (a.offset.sqrMagnitude > 1e-8f)
        {
            Quaternion hw = a.hand.rotation;
            TwoBoneIK(a.upper, a.lower, a.hand, a.hand.position + a.offset);
            a.hand.rotation = hw;                                        // 손 방향은 유지
            Vector3 rest = NeededShift(a);                               // 덜 밀린 만큼 즉시 한 번 더
            if (rest.sqrMagnitude > 1e-6f)
            {
                TwoBoneIK(a.upper, a.lower, a.hand, a.hand.position + rest);
                a.hand.rotation = hw;
                a.offset += rest;
            }
        }
        a.setU = a.upper.localRotation;
        a.setL = a.lower.localRotation;
        a.setH = a.hand.localRotation;
        a.hasSet = true;
        float after = NeededShift(a).magnitude * 100f;
        if (a == left) { leftInsideCm = before; leftAfterCm = after; }
        else { rightInsideCm = before; rightAfterCm = after; }
    }

    void LateUpdate()
    {
        if (body.Count == 0) return;
        float dt = Mathf.Max(Time.deltaTime, 1e-3f);
        Fix(left, dt);
        Fix(right, dt);
    }

    void OnDrawGizmosSelected()
    {
        if (!showGizmos) return;
        Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.8f);
        foreach (var e in body)
        {
            if (e.bone == null) continue;
            Gizmos.matrix = e.bone.localToWorldMatrix * Matrix4x4.TRS(e.center, Quaternion.identity, e.radii * bodyInflate * 2f);
            Gizmos.DrawWireSphere(Vector3.zero, 0.5f);
        }
        Gizmos.matrix = Matrix4x4.identity;
    }
}
