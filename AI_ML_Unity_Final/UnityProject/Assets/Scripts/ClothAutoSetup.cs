using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(Cloth))]
public class ClothAutoSetup : MonoBehaviour
{
    [Tooltip("Animator가 붙은 캐릭터 (Mia)")]
    public Animator body;

    [Tooltip("옷 위에서부터 몇 %를 고정할지 (0.4 = 위 40% 고정)")]
    public float fixTopRatio = 0.4f;
    [Tooltip("밑단이 움직일 수 있는 거리 (치마 길이 대비 비율)")]
    public float hemFreeRatio = 0.3f;
    [Tooltip("키 1.7 기준 굵기 (자동으로 키에 맞춰 조절됨)")]
    public float thighRadius = 0.07f, calfRadius = 0.05f;
    public float armRadius = 0.035f, handRadius = 0.04f;

    float Height()
    {
        float head = body.GetBoneTransform(HumanBodyBones.Head).position.y;
        float foot = body.GetBoneTransform(HumanBodyBones.LeftFoot).position.y;
        return (head - foot) * 1.1f;
    }

    // ------------------------------------------------------------
    // 0. 몸판·소매를 뼈에 자동 연결 (스키닝)
    // ------------------------------------------------------------
    [Tooltip("소매로 인정할 높이: 어깨에서 위팔 길이의 몇 %까지 (0.5 = 위팔 절반)")]
    public float sleeveRatio = 0.5f;

    [ContextMenu("0. 몸판·소매를 뼈에 자동 연결 (스키닝)")]
    void AutoSkin()
    {
        var smr = GetComponent<SkinnedMeshRenderer>();
        Mesh src = smr.sharedMesh;
        Mesh mesh = Instantiate(src);
        mesh.name = src.name.Replace("(Clone)", "").Replace("_skinned", "") + "_skinned";

        // 뼈 사슬: 몸통, 왼팔, 오른팔 (팔은 어깨·위팔까지만 묶고 팔뚝은 끝점으로만 사용)
        var chains = new HumanBodyBones[][]
        {
            new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest,
                    HumanBodyBones.UpperChest, HumanBodyBones.Neck },
            new[] { HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm },
            new[] { HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm },
        };

        var bones = new List<Transform>();
        var segA = new List<Vector3>();
        var segB = new List<Vector3>();
        int torsoCount = -1;
        foreach (var chain in chains)
        {
            var list = new List<Transform>();
            foreach (var b in chain)
            {
                Transform t = body.GetBoneTransform(b);
                if (t != null) list.Add(t);
            }
            for (int k = 0; k + 1 < list.Count; k++)
            {
                bones.Add(list[k]);
                segA.Add(list[k].position);
                segB.Add(list[k + 1].position);
            }
            if (torsoCount == -1) torsoCount = bones.Count;   // 첫 사슬(몸통) 뼈 개수
        }
        int hipsIndex = 0;

        // 소매 높이 기준: 어깨에서 위팔 길이의 sleeveRatio만큼 아래
        Vector3 lu = body.GetBoneTransform(HumanBodyBones.LeftUpperArm).position;
        Vector3 ll = body.GetBoneTransform(HumanBodyBones.LeftLowerArm).position;
        Vector3 ru = body.GetBoneTransform(HumanBodyBones.RightUpperArm).position;
        Vector3 rl = body.GetBoneTransform(HumanBodyBones.RightLowerArm).position;
        float armMinY = Mathf.Max(lu.y - sleeveRatio * (lu.y - ll.y),
                                  ru.y - sleeveRatio * (ru.y - rl.y));

        // 옷 점의 월드 위치와 고정선
        Vector3[] v = mesh.vertices;
        Vector3[] w = new Vector3[v.Length];
        float top = float.MinValue, bottom = float.MaxValue;
        for (int i = 0; i < v.Length; i++)
        {
            w[i] = transform.TransformPoint(v[i]);
            top = Mathf.Max(top, w[i].y);
            bottom = Mathf.Min(bottom, w[i].y);
        }
        float fixY = top - fixTopRatio * (top - bottom);

        var bw = new BoneWeight[v.Length];
        int sleeveCount = 0;
        for (int i = 0; i < v.Length; i++)
        {
            if (w[i].y < fixY)   // 고정선보다 아래 = 치마: 골반에만
            {
                bw[i] = new BoneWeight { boneIndex0 = hipsIndex, weight0 = 1f };
                continue;
            }
            bool belowArmpit = w[i].y < armMinY;   // 겨드랑이보다 아래면 팔 뼈 금지

            int b1 = -1, b2 = -1;
            float d1 = float.MaxValue, d2 = float.MaxValue;
            for (int k = 0; k < bones.Count; k++)
            {
                bool isArmBone = k >= torsoCount;
                if (isArmBone && belowArmpit) continue;

                float d = DistToSegment(w[i], segA[k], segB[k]);
                if (d < d1) { d2 = d1; b2 = b1; d1 = d; b1 = k; }
                else if (d < d2) { d2 = d; b2 = k; }
            }
            if (b1 >= torsoCount) sleeveCount++;

            float w1 = 1f / Mathf.Pow(d1 + 1e-4f, 2);
            float w2 = (b2 == -1) ? 0f : 1f / Mathf.Pow(d2 + 1e-4f, 2);
            float sum = w1 + w2;
            bw[i] = new BoneWeight
            {
                boneIndex0 = b1,
                weight0 = w1 / sum,
                boneIndex1 = Mathf.Max(b2, 0),
                weight1 = w2 / sum
            };
        }

        var bind = new Matrix4x4[bones.Count];
        for (int k = 0; k < bones.Count; k++)
            bind[k] = bones[k].worldToLocalMatrix * transform.localToWorldMatrix;

        mesh.boneWeights = bw;
        mesh.bindposes = bind;

#if UNITY_EDITOR
        string path = "Assets/Character/Mia/" + mesh.name + ".asset";
        AssetDatabase.CreateAsset(mesh, AssetDatabase.GenerateUniqueAssetPath(path));
        AssetDatabase.SaveAssets();
        Undo.RecordObject(smr, "Auto Skin");
#endif
        smr.sharedMesh = mesh;
        smr.bones = bones.ToArray();
        smr.rootBone = null;
        smr.updateWhenOffscreen = true;
#if UNITY_EDITOR
        EditorUtility.SetDirty(smr);
#endif
        Debug.Log("[ClothAutoSetup] 스키닝 완료: 뼈 " + bones.Count + "개, 점 " + v.Length +
                  "개, 소매 점 " + sleeveCount + "개, 고정선 y=" + fixY.ToString("F2") +
                  ", 겨드랑이 y=" + armMinY.ToString("F2") + "  → 이제 메뉴 1번을 다시 누르세요");
    }

    static float DistToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-8f));
        return Vector3.Distance(p, a + ab * t);
    }

    // ------------------------------------------------------------
    // 1. 고정 영역 자동 칠하기
    // ------------------------------------------------------------
    [ContextMenu("1. 고정 영역 자동 칠하기")]
    void SetupConstraints()
    {
        var cloth = GetComponent<Cloth>();
        Vector3[] v = cloth.vertices;
        ClothSkinningCoefficient[] c = cloth.coefficients;
        if (v.Length == 0 || v.Length != c.Length)
        {
            Debug.LogError("점 개수가 안 맞아요: vertices " + v.Length + ", coefficients " + c.Length);
            return;
        }

        // 옷 자체 좌표에서 '위쪽' 방향 높이
        Vector3 upLocal = transform.InverseTransformDirection(Vector3.up).normalized;
        float top = float.MinValue, bottom = float.MaxValue;
        float[] h = new float[v.Length];
        for (int i = 0; i != v.Length; i++)
        {
            h[i] = Vector3.Dot(v[i], upLocal);
            top = Mathf.Max(top, h[i]);
            bottom = Mathf.Min(bottom, h[i]);
        }
        float total = Mathf.Max(top - bottom, 1e-6f);

        float fixLine = top - fixTopRatio * total;          // 이 높이보다 위는 고정
        float skirt = Mathf.Max(fixLine - bottom, 1e-6f);   // 고정선~밑단 길이
        float maxFree = hemFreeRatio * skirt;               // 밑단이 움직일 수 있는 거리

#if UNITY_EDITOR
        Undo.RecordObject(cloth, "Cloth Auto Setup");
#endif
        int fixedCount = 0;
        for (int i = 0; i != c.Length; i++)
        {
            float t = Mathf.Clamp01((fixLine - h[i]) / skirt);
            c[i].maxDistance = t * maxFree;
            c[i].collisionSphereDistance = 0f;
            if (t == 0f) fixedCount++;
        }
        cloth.coefficients = c;

        cloth.useGravity = true;
        cloth.stretchingStiffness = 0.95f;
        cloth.bendingStiffness = 0.3f;
        cloth.damping = 0.3f;                 // 턴할 때 덜 튀도록 낮춘 값
        cloth.worldVelocityScale = 0.1f;
        cloth.worldAccelerationScale = 0.1f;

#if UNITY_EDITOR
        EditorUtility.SetDirty(cloth);
#endif
        Debug.Log("[ClothAutoSetup] 점 " + c.Length + "개 중 고정 " + fixedCount + "개 | 옷 범위 " +
                  bottom.ToString("F2") + "~" + top.ToString("F2") + ", 고정선 " + fixLine.ToString("F2") +
                  ", 밑단 최대 " + maxFree.ToString("F3"));
    }

    // ------------------------------------------------------------
    // 2. 다리·팔 충돌체 자동 추가
    // ------------------------------------------------------------
    [Tooltip("켜면 팔·손 충돌체도 추가 (손이 치마를 밀어 천이 움찔거릴 수 있음). 기본은 다리만")]
    public bool includeArmColliders = false;

    [ContextMenu("2. 다리·팔 충돌체 자동 추가")]
    void SetupColliders()
    {
        var cloth = GetComponent<Cloth>();
        float s = Height() / 1.7f;
        var list = new List<CapsuleCollider>
        {
            MakeCapsule(HumanBodyBones.LeftUpperLeg,  HumanBodyBones.LeftLowerLeg,  thighRadius * s),
            MakeCapsule(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, thighRadius * s),
            MakeCapsule(HumanBodyBones.LeftLowerLeg,  HumanBodyBones.LeftFoot,      calfRadius * s),
            MakeCapsule(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,     calfRadius * s),
        };
        if (includeArmColliders)                       // 팔·손이 치마를 밀어 움찔거리므로 기본은 다리만
        {
            list.Add(MakeCapsule(HumanBodyBones.LeftLowerArm,  HumanBodyBones.LeftHand,      armRadius * s));
            list.Add(MakeCapsule(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,     armRadius * s));
            list.Add(MakeHandCapsule(HumanBodyBones.LeftLowerArm,  HumanBodyBones.LeftHand,  handRadius * s));
            list.Add(MakeHandCapsule(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, handRadius * s));
        }
#if UNITY_EDITOR
        Undo.RecordObject(cloth, "Cloth Colliders");
#endif
        cloth.capsuleColliders = list.ToArray();
#if UNITY_EDITOR
        EditorUtility.SetDirty(cloth);
#endif
        Debug.Log("[ClothAutoSetup] 충돌체 " + list.Count + "개 연결 완료");
    }

    CapsuleCollider GetOrAddCapsule(Transform t)
    {
        CapsuleCollider col = t.GetComponent<CapsuleCollider>();
        if (col == null)
        {
#if UNITY_EDITOR
            col = Undo.AddComponent<CapsuleCollider>(t.gameObject);
#else
            col = t.gameObject.AddComponent<CapsuleCollider>();
#endif
        }
        return col;
    }

    static int LongestAxis(Vector3 local)
    {
        Vector3 a = new Vector3(Mathf.Abs(local.x), Mathf.Abs(local.y), Mathf.Abs(local.z));
        if (a.x >= a.y && a.x >= a.z) return 0;
        if (a.y >= a.z) return 1;
        return 2;
    }

    CapsuleCollider MakeCapsule(HumanBodyBones from, HumanBodyBones to, float radius)
    {
        Transform a = body.GetBoneTransform(from);
        Transform b = body.GetBoneTransform(to);
        CapsuleCollider col = GetOrAddCapsule(a);

        Vector3 local = a.InverseTransformPoint(b.position);   // 뼈 기준 다음 관절 위치
        float r = radius / a.lossyScale.x;
        col.direction = LongestAxis(local);
        col.center = local * 0.5f;
        col.radius = r;
        col.height = local.magnitude + 2f * r;
        return col;
    }

    // 손: 손목에서 팔뚝 방향으로 손 길이만큼 뻗은 캡슐
    CapsuleCollider MakeHandCapsule(HumanBodyBones lowerArm, HumanBodyBones hand, float radius)
    {
        Transform arm = body.GetBoneTransform(lowerArm);
        Transform h = body.GetBoneTransform(hand);
        CapsuleCollider col = GetOrAddCapsule(h);

        Vector3 dirWorld = h.position - arm.position;
        float handLen = dirWorld.magnitude * 0.7f;               // 손 길이 ≈ 팔뚝의 70%
        Vector3 local = h.InverseTransformDirection(dirWorld.normalized) * (handLen / h.lossyScale.x);

        float r = radius / h.lossyScale.x;
        col.direction = LongestAxis(local);
        col.center = local * 0.5f;
        col.radius = r;
        col.height = local.magnitude + 2f * r;
        return col;
    }
}