using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

// 얼굴이 잘 보이도록 무대 보조 조명을 씬에 배치해요.
//   Key_Front  : 카메라 쪽 위에서 얼굴 정면을 비춤 (그림자 O)
//   Fill_L / R : 양옆에서 약하게, 얼굴 그림자를 풀어줌
//   Rim_Back   : 전광판 위 뒤쪽에서, 윤곽선(뒷모습 실루엣)
// 사용법: 빈 오브젝트(StageLights)에 붙이고 Model에 Mia를 넣은 뒤
//        컴포넌트 오른쪽 ⋮ → "조명 배치". 세기와 색은 Inspector에서 바로 바뀌어요.
// 이 스크립트는 Play 중에 조명을 건드리지 않아요 (플레이 전후 똑같이 보임).
public class StageLightsSetup : MonoBehaviour
{
    public Animator model;                    // Mia (Animator 있는 오브젝트)
    public Camera viewCamera;                 // 비워두면 Main Camera

    [Header("세기 · 색 (바꾸면 바로 적용)")]
    [Range(0, 5)] public float keyIntensity = 1.5f;
    [Range(0, 2)] public float fillIntensity = 0.4f;
    [Range(0, 3)] public float rimIntensity = 0.8f;
    public Color keyColor = new Color(1f, 0.95f, 0.88f);
    public Color fillColor = Color.white;
    public Color rimColor = new Color(0.75f, 0.85f, 1f);

    [Header("위치 (바꾼 뒤 '조명 배치'를 다시 실행)")]
    [Tooltip("정면 조명이 놓일 곳: 0 = 모델 시작 위치, 1 = 카메라 위치")]
    [Range(0.5f, 1.2f)] public float keyAlong = 0.9f;
    [Tooltip("정면 조명 높이 (모델 키의 몇 배)")]
    [Range(0.8f, 3f)] public float keyHeight = 1.6f;
    [Tooltip("양옆 조명이 런웨이에서 떨어진 거리 (모델 키의 몇 배)")]
    [Range(0.5f, 3f)] public float fillSide = 1.2f;

    const string ROOT = "StageLights_Built";

    void OnValidate() { Apply(); }

    void Apply()
    {
        var root = transform.Find(ROOT);
        if (root == null) return;
        foreach (var l in root.GetComponentsInChildren<Light>(true))
        {
            if (l.name == "Key_Front") { l.intensity = keyIntensity; l.color = keyColor; }
            else if (l.name.StartsWith("Fill")) { l.intensity = fillIntensity; l.color = fillColor; }
            else if (l.name == "Rim_Back") { l.intensity = rimIntensity; l.color = rimColor; }
        }
    }

    static Light MakeSpot(Transform root, string name, Vector3 pos, Vector3 target, float angle, float range, LightShadows sh)
    {
        var g = new GameObject(name);
        g.transform.SetParent(root, true);
        g.transform.position = pos;
        g.transform.LookAt(target);
        var l = g.AddComponent<Light>();
        l.type = LightType.Spot;
        l.spotAngle = angle;
        l.range = range;
        l.shadows = sh;
        return l;
    }

    // from에서 aim 방향으로 비출 때 p1, p2가 모두 빛 안에 들어오는 각도
    static float Cover(Vector3 from, Vector3 aim, Vector3 p1, Vector3 p2)
    {
        Vector3 d = (aim - from).normalized;
        float m = Mathf.Max(Vector3.Angle(d, p1 - from), Vector3.Angle(d, p2 - from));
        return Mathf.Clamp(2f * m + 15f, 30f, 120f);
    }

#if UNITY_EDITOR
    [ContextMenu("조명 배치")]
    void Build()
    {
        if (Application.isPlaying) { Debug.LogWarning("[StageLights] Play를 끄고 실행하세요"); return; }
        if (model == null) { Debug.LogError("[StageLights] Model에 Mia(Animator)를 넣어주세요"); return; }
        if (viewCamera == null) viewCamera = Camera.main;
        if (viewCamera == null) { Debug.LogError("[StageLights] 카메라를 찾지 못했어요. View Camera를 넣어주세요"); return; }

        var old = transform.Find(ROOT);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        Transform head = model.GetBoneTransform(HumanBodyBones.Head);
        Transform hips = model.GetBoneTransform(HumanBodyBones.Hips);
        Transform lf = model.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rf = model.GetBoneTransform(HumanBodyBones.RightFoot);
        if (head == null || hips == null || lf == null || rf == null)
        { Debug.LogError("[StageLights] Mia의 Humanoid 뼈를 찾지 못했어요"); return; }

        float groundY = Mathf.Min(lf.position.y, rf.position.y);
        float H = Mathf.Max(head.position.y - groundY, 0.1f) * 1.08f;   // 모델 키
        Vector3 up = Vector3.up;
        float face = 0.9f * H;                                           // 얼굴 높이

        // 런웨이: 모델 시작 위치(a) → 카메라(c)
        Vector3 a = hips.position; a.y = groundY;
        Vector3 c = viewCamera.transform.position; c.y = groundY;
        Vector3 dir = c - a;
        float L = Mathf.Max(dir.magnitude, 0.1f);
        dir /= L;
        Vector3 side = Vector3.Cross(up, dir).normalized;

        Vector3 startFace = a + up * face;                        // 런웨이 시작의 얼굴
        Vector3 endFace = a + dir * (0.85f * L) + up * face;      // 런웨이 끝 근처의 얼굴
        Vector3 mid = a + dir * (0.45f * L) + up * face;

        var root = new GameObject(ROOT).transform;
        root.SetParent(transform, true);

        // 1. 정면 키 조명
        Vector3 kp = a + dir * (keyAlong * L) + up * (keyHeight * H);
        MakeSpot(root, "Key_Front", kp, mid, Cover(kp, mid, startFace, endFace),
                 Vector3.Distance(kp, a) * 1.3f + H, LightShadows.Soft);

        // 2. 양옆 필 조명
        foreach (int s in new[] { -1, 1 })
        {
            Vector3 fp = a + dir * (0.7f * L) + side * (s * fillSide * H) + up * (1.1f * face);
            MakeSpot(root, s < 0 ? "Fill_L" : "Fill_R", fp, mid, Cover(fp, mid, startFace, endFace),
                     Vector3.Distance(fp, a) * 1.3f + H, LightShadows.None);
        }

        // 3. 뒤쪽 림 조명 (전광판 위)
        Vector3 rp = a - dir * (0.3f * H) + up * (2.0f * H);
        Vector3 rt = a + dir * (0.25f * L) + up * (0.8f * H);
        MakeSpot(root, "Rim_Back", rp, rt, 60f, Vector3.Distance(rp, rt) * 2f + H, LightShadows.None);

        Apply();
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Stage Lights");
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
        Debug.Log("[StageLights] 조명 4개를 배치했어요 (모델 키 " + H.ToString("0.00") + ", 런웨이 길이 " + L.ToString("0.00") + "). Ctrl+S로 저장하세요.");
    }

    [ContextMenu("조명 지우기")]
    void Clear()
    {
        var old = transform.Find(ROOT);
        if (old != null) { Undo.DestroyObjectImmediate(old.gameObject); EditorSceneManager.MarkSceneDirty(gameObject.scene); }
    }
#endif
}
