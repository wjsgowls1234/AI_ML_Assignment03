using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// 패션쇼 런웨이 무대.
/// - ⋮ 메뉴 "무대를 씬에 만들기": 씬에 실제 오브젝트로 만들어 저장 (직접 옮기고 고칠 수 있음)
/// - 씬에 만든 무대가 없으면 Play할 때 임시로 만든다 (Play를 끄면 사라짐)
/// - 초록 벽/바닥을 어둡게, 배경을 검게
/// - 모델 시작 위치에서 카메라 쪽으로 광택 있는 검은 런웨이 + 양옆 LED 라인
/// - 런웨이 끝(모델이 나오는 쪽)에 빛나는 백월
/// - 모델을 따라다니는 스포트라이트 + 양옆 컬러 조명
/// - 양옆 관객 실루엣, 모델이 런웨이 끝에 오면 카메라 플래시
/// 붙이는 곳: 아무 빈 오브젝트 (예: World). Model에 Mia(Animator)를 넣는다.
/// </summary>
public class RunwayStage : MonoBehaviour
{
    [Header("대상")]
    public Animator model;                 // Mia (Animator 있는 최상위)
    public Camera viewCamera;              // 비워두면 Main Camera

    [Header("에셋 무대 (FashionRunway)")]
    [Tooltip("RenderHub 런웨이 에셋을 모아둔 부모 오브젝트")]
    public Transform assetStage;
    [Tooltip("에셋 전체 크기: 원래 런웨이 폭 = 모델 키 x 이 값 (관객 키가 모델과 비슷해지는 값 ≈ 0.75)")]
    public float assetWidthRatio = 0.75f;
    [Tooltip("관객 크기는 그대로 두고 무대만 옆으로 넓히는 배율 (1 = 원래, 2 = 런웨이·무대 폭 2배, 관객석은 바깥으로 밀림)")]
    public float stageWiden = 1.8f;
    [Tooltip("모델 시작 위치가 백드롭 앞면에서 얼마나 앞인지 (모델 키 대비)")]
    public float assetStartRatio = 0.4f;

    [Header("무대")]
    [Tooltip("끄면 런웨이·LED·백월을 만들지 않음 (에셋 무대를 쓸 때). 조명·플래시·배경은 그대로")]
    public bool buildRunwayGeometry = true;
    public bool darkenGreenRoom = true;    // 초록 벽·바닥을 어둡게
    public Color runwayColor = new Color(0.04f, 0.04f, 0.05f);
    public Color ledColor = new Color(1.0f, 0.85f, 0.6f);
    public Color backWallColor = new Color(0.9f, 0.9f, 1.0f);
    [Tooltip("런웨이 폭 (모델 키 대비)")]
    public float widthRatio = 0.45f;
    [Tooltip("런웨이 앞뒤로 더 늘릴 길이 (모델 키 대비)")]
    public float extraLengthRatio = 0.6f;

    [Header("조명 (Play 중에도 바로 바뀜)")]
    public float spotIntensity = 2.5f;
    public float rimIntensity = 1.0f;
    [Tooltip("원래 Directional Light 밝기 (절대값)")]
    public float directionalIntensity = 0.35f;
    public Color leftRimColor = new Color(0.55f, 0.35f, 1.0f);
    public Color rightRimColor = new Color(0.3f, 0.7f, 1.0f);

    [Header("연출")]
    public bool audience = true;
    public bool cameraFlashes = true;
    public bool haze = true;

    const string ROOT_NAME = "RunwayStage_Built";
    const string MAT_DIR = "Assets/RunwayStage";
    Transform root;                          // 만든 오브젝트를 모아두는 부모
    bool persist;                            // true = 에디터에서 씬에 저장
    Transform hips;
    [SerializeField, HideInInspector] float H;                    // 모델 키 (유니티 단위) — 씬에 저장됨
    [SerializeField, HideInInspector] Vector3 runStart, runEnd;   // 런웨이 양 끝 (Start = 모델 등장, End = 카메라 쪽)
    Light spot;
    readonly List<Light> flashes = new List<Light>();
    readonly List<Light> rims = new List<Light>();
    readonly List<Light> directionals = new List<Light>();
    float groundY;
    readonly List<GameObject> made = new List<GameObject>();

    void Start()
    {
        if (model == null) { Debug.LogError("[RunwayStage] Model(Animator)을 넣어주세요"); enabled = false; return; }
        var built = transform.Find(ROOT_NAME);
        if (built != null)                    // 씬에 만들어 둔 무대 사용: 움직이는 조명만 찾아서 연결
        {
            hips = model.GetBoneTransform(HumanBodyBones.Hips);
            foreach (var l in built.GetComponentsInChildren<Light>(true))
            {
                if (l.name == "FollowSpot") spot = l;
                else if (l.name == "Flash") flashes.Add(l);
                else if (l.name == "RimLight") rims.Add(l);
            }
            foreach (var l in FindObjectsOfType<Light>()) if (l.type == LightType.Directional) directionals.Add(l);
            return;
        }
        persist = false;
        Build();
    }

    void Build()
    {
        if (viewCamera == null) viewCamera = Camera.main;
        var old = transform.Find(ROOT_NAME);
        if (old != null) Kill(old.gameObject);
        root = new GameObject(ROOT_NAME).transform;
        root.SetParent(transform, true);
        made.Clear(); flashes.Clear(); rims.Clear();
        hips = model.GetBoneTransform(HumanBodyBones.Hips);
        Transform head = model.GetBoneTransform(HumanBodyBones.Head);
        Transform lf = model.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rf = model.GetBoneTransform(HumanBodyBones.RightFoot);
        groundY = Mathf.Min(lf.position.y, rf.position.y) - 0.05f * (head.position.y - lf.position.y);
        H = (head.position.y - groundY) * 1.08f;

        // 런웨이 방향: 모델 시작 위치 → 카메라 (바닥 위)
        Vector3 a = hips.position; a.y = groundY;
        Vector3 c = viewCamera.transform.position; c.y = groundY;
        Vector3 dir = (c - a).normalized;
        runStart = a - dir * (extraLengthRatio * H);
        runEnd = c - dir * (0.6f * H);

        SetupEnvironment();
        if (buildRunwayGeometry) BuildRunway(dir);
        BuildLights(dir);
        if (audience) BuildAudience(dir);
    }

    void Kill(Object o)
    {
        if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
    }

    GameObject Child(GameObject g)
    {
        g.transform.SetParent(root, true);
        made.Add(g);
        return g;
    }

    // ---------------- 환경 ----------------
    void SetupEnvironment()
    {
#if UNITY_EDITOR
        if (persist && viewCamera != null) Undo.RecordObject(viewCamera, "Stage camera");
        if (persist) foreach (var l in FindObjectsOfType<Light>()) Undo.RecordObject(l, "Stage light");
#endif
        if (viewCamera != null)
        {
            viewCamera.clearFlags = CameraClearFlags.SolidColor;
            viewCamera.backgroundColor = new Color(0.01f, 0.01f, 0.015f);
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.08f, 0.08f, 0.1f);
        if (haze)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.03f, 0.03f, 0.05f);
            RenderSettings.fogDensity = 0.012f / Mathf.Max(H / 6f, 0.1f);
        }
        foreach (var l in FindObjectsOfType<Light>())
            if (l.type == LightType.Directional) l.intensity = directionalIntensity;   // 곱하지 않고 값으로 (여러 번 만들어도 계속 어두워지지 않게)

        if (darkenGreenRoom)
        {
            Material dark = null;
            foreach (var r in FindObjectsOfType<Renderer>())
            {
                string n = r.gameObject.name;
                if (!(n.StartsWith("Wall") || n.StartsWith("Ground"))) continue;
                if (persist)
                {
                    if (dark == null) dark = Mat(new Color(0.02f, 0.02f, 0.025f), 0.2f);
#if UNITY_EDITOR
                    Undo.RecordObject(r, "Darken room");
#endif
                    var arr = r.sharedMaterials;
                    for (int i = 0; i < arr.Length; i++) arr[i] = dark;
                    r.sharedMaterials = arr;
                }
                else
                {
                    foreach (var m in r.materials) { m.color = new Color(0.02f, 0.02f, 0.025f); if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.2f); }
                }
            }
        }
    }

    // ---------------- 런웨이 ----------------
    Material Mat(Color col, float smooth, float metal = 0f, Color? emission = null)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = col;
        m.SetFloat("_Glossiness", smooth);
        m.SetFloat("_Metallic", metal);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
#if UNITY_EDITOR
        if (persist)
        {
            if (!AssetDatabase.IsValidFolder(MAT_DIR)) AssetDatabase.CreateFolder("Assets", "RunwayStage");
            AssetDatabase.CreateAsset(m, AssetDatabase.GenerateUniqueAssetPath(MAT_DIR + "/Stage.mat"));
        }
#endif
        return m;
    }

    GameObject Box(string name, Vector3 center, Vector3 size, Quaternion rot, Material m, bool shadows = true)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        Kill(g.GetComponent<Collider>());                  // 옷(Cloth)·물리와 안 부딪히게
        g.transform.SetPositionAndRotation(center, rot);
        g.transform.localScale = size;
        var r = g.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        return Child(g);
    }

    void BuildRunway(Vector3 dir)
    {
        float len = Vector3.Distance(runStart, runEnd);
        float w = widthRatio * H;
        float t = 0.01f * H;
        Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
        Vector3 mid = (runStart + runEnd) / 2f;
        Vector3 right = rot * Vector3.right;

        // 바닥보다 아주 살짝 위 (발이 파묻히지 않게 두께는 얇게)
        Box("Runway", mid + Vector3.up * (t * 0.5f - 0.002f * H), new Vector3(w, t, len), rot, Mat(runwayColor, 0.93f, 0.2f));

        var led = Mat(Color.black, 0.5f, 0, ledColor * 2.5f);
        float ledW = 0.012f * H;
        Box("LED_L", mid - right * (w / 2) + Vector3.up * t, new Vector3(ledW, ledW, len), rot, led, false);
        Box("LED_R", mid + right * (w / 2) + Vector3.up * t, new Vector3(ledW, ledW, len), rot, led, false);

        // 백월 (모델이 나오는 쪽)
        Vector3 back = runStart - dir * (0.15f * H) + Vector3.up * (0.75f * H);
        Box("BackWall", back, new Vector3(w * 3.2f, 1.5f * H, 0.03f * H), rot, Mat(Color.black, 0.3f, 0, backWallColor * 1.2f), false);
        // 백월 앞 세로 라이트 바
        var bar = Mat(Color.black, 0.5f, 0, ledColor * 3f);
        for (int i = -2; i <= 2; i++)
        {
            if (i == 0) continue;
            Box("LightBar", back + right * (i * w * 0.55f) + dir * (0.03f * H), new Vector3(0.02f * H, 1.4f * H, 0.02f * H), rot, bar, false);
        }

        // 런웨이 바닥 반사 (광택이 살도록)
        var probeGo = new GameObject("RunwayReflection");
        probeGo.transform.position = mid + Vector3.up * (0.5f * H);
        var probe = probeGo.AddComponent<ReflectionProbe>();
        probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
        probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.EveryFrame;
        probe.timeSlicingMode = UnityEngine.Rendering.ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.size = new Vector3(w * 4, H * 2, len + H * 2);
        probe.resolution = 128;
        Child(probeGo);
    }

    // ---------------- 조명 ----------------
    void BuildLights(Vector3 dir)
    {
        // 모델을 따라다니는 메인 스포트라이트
        var sg = new GameObject("FollowSpot");
        spot = sg.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.spotAngle = 28f;
        spot.range = 6f * H;
        spot.intensity = spotIntensity;
        spot.color = new Color(1f, 0.96f, 0.9f);
        spot.shadows = LightShadows.Soft;
        Child(sg);
        sg.transform.position = runStart + Vector3.up * (2.2f * H);
        sg.transform.LookAt(runStart);

        // 런웨이 양옆 컬러 조명 (줄지어)
        Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
        Vector3 right = rot * Vector3.right;
        float len = Vector3.Distance(runStart, runEnd);
        int n = Mathf.Max(2, Mathf.RoundToInt(len / H));
        for (int i = 0; i <= n; i++)
        {
            Vector3 p = Vector3.Lerp(runStart, runEnd, i / (float)n);
            foreach (var side in new[] { -1, 1 })
            {
                var g = new GameObject("RimLight");
                g.transform.position = p + right * side * (widthRatio * H * 1.4f) + Vector3.up * (1.3f * H);
                g.transform.LookAt(p + Vector3.up * (0.5f * H));
                var l = g.AddComponent<Light>();
                l.type = LightType.Spot;
                l.spotAngle = 45f;
                l.range = 3f * H;
                l.intensity = rimIntensity;
                rims.Add(l);
                l.color = side < 0 ? leftRimColor : rightRimColor;
                l.shadows = LightShadows.None;
                Child(g);
            }
        }

        // 카메라 플래시 (런웨이 끝 양옆)
        if (cameraFlashes)
        {
            for (int i = 0; i < 6; i++)
            {
                var g = new GameObject("Flash");
                float side = (i % 2 == 0) ? -1 : 1;
                g.transform.position = runEnd + right * side * (widthRatio * H * (1.2f + 0.3f * (i / 2))) + Vector3.up * (0.6f * H + 0.1f * H * i) - dir * (0.2f * H * (i / 2));
                var l = g.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 2.5f * H;
                l.intensity = 0f;
                l.color = Color.white;
                l.shadows = LightShadows.None;
                flashes.Add(l);
                Child(g);
            }
        }
    }

    // ---------------- 관객 ----------------
    void BuildAudience(Vector3 dir)
    {
        Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
        Vector3 right = rot * Vector3.right;
        float len = Vector3.Distance(runStart, runEnd);
        var mat = Mat(new Color(0.015f, 0.015f, 0.02f), 0.1f);
        var rnd = new System.Random(7);
        for (int row = 0; row < 2; row++)
            foreach (var side in new[] { -1, 1 })
            {
                int count = Mathf.RoundToInt(len / (0.22f * H));
                for (int i = 0; i < count; i++)
                {
                    float f = (i + 0.5f) / count;
                    Vector3 p = Vector3.Lerp(runStart, runEnd, f) + right * side * (widthRatio * H * (1.0f + 0.35f * row) + 0.1f * H);
                    float h = (0.36f + 0.05f * (float)rnd.NextDouble()) * H * (row == 0 ? 1f : 1.12f);   // 앉은 관객
                    var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    Kill(body.GetComponent<Collider>());
                    body.name = "Audience";
                    body.transform.position = p + Vector3.up * (h * 0.5f);
                    body.transform.localScale = new Vector3(0.13f * H, h * 0.5f, 0.13f * H);
                    body.GetComponent<Renderer>().sharedMaterial = mat;
                    Child(body);
                    var headG = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Kill(headG.GetComponent<Collider>());
                    headG.name = "AudienceHead";
                    headG.transform.position = p + Vector3.up * (h + 0.05f * H);
                    headG.transform.localScale = Vector3.one * 0.09f * H;
                    headG.GetComponent<Renderer>().sharedMaterial = mat;
                    Child(headG);
                }
            }
    }

    // ---------------- 매 프레임 ----------------
    float nextFlash;
    void LateUpdate()
    {
        if (hips == null || spot == null) return;
        spot.intensity = spotIntensity;
        foreach (var r in rims) if (r != null) r.intensity = rimIntensity;
        foreach (var l in directionals) if (l != null) l.intensity = directionalIntensity;
        Vector3 target = hips.position + Vector3.up * (0.1f * H);
        Vector3 dir = (runEnd - runStart).normalized;
        spot.transform.position = target + Vector3.up * (2.2f * H) + dir * (1.2f * H);
        spot.transform.LookAt(target);

        if (cameraFlashes && flashes.Count > 0)
        {
            // 모델이 런웨이 끝 30% 구간에 있으면 플래시
            float along = Vector3.Dot(hips.position - runStart, dir) / Mathf.Max(Vector3.Distance(runStart, runEnd), 1e-3f);
            foreach (var f in flashes) f.intensity = Mathf.MoveTowards(f.intensity, 0f, Time.deltaTime * 60f);
            if (along > 0.7f && Time.time > nextFlash)
            {
                flashes[Random.Range(0, flashes.Count)].intensity = 5f;
                nextFlash = Time.time + Random.Range(0.08f, 0.35f);
            }
        }
    }

    void OnDestroy()
    {
        if (Application.isPlaying && !persist && root != null) Destroy(root.gameObject);
    }

#if UNITY_EDITOR
    [ContextMenu("무대를 씬에 만들기")]
    void BuildInScene()
    {
        if (Application.isPlaying) { Debug.LogWarning("[RunwayStage] Play를 끄고 실행하세요"); return; }
        if (model == null) { Debug.LogError("[RunwayStage] Model(Animator)을 넣어주세요"); return; }
        persist = true;
        Build();
        Undo.RecordObject(this, "Runway info");
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Build Runway Stage");
        EditorUtility.SetDirty(this);
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
        persist = false;
        Debug.Log("[RunwayStage] 무대를 씬에 만들었어요. Ctrl+S로 저장하세요. (" + ROOT_NAME + " 아래에서 옮기거나 지울 수 있어요)");
    }

    [ContextMenu("에셋 무대 맞추기 (FashionRunway)")]
    void FitAssetStage()
    {
        if (Application.isPlaying) { Debug.LogWarning("[RunwayStage] Play를 끄고 실행하세요"); return; }
        if (model == null || assetStage == null) { Debug.LogError("[RunwayStage] Model과 Asset Stage를 넣어주세요"); return; }
        if (viewCamera == null) viewCamera = Camera.main;
        var hp = model.GetBoneTransform(HumanBodyBones.Hips);
        var head = model.GetBoneTransform(HumanBodyBones.Head);
        var lf = model.GetBoneTransform(HumanBodyBones.LeftFoot);
        var rf = model.GetBoneTransform(HumanBodyBones.RightFoot);
        float foot = Mathf.Min(lf.position.y, rf.position.y);
        float height = (head.position.y - foot) * 1.08f;
        float gY = foot - 0.05f * (head.position.y - foot);           // 발바닥 높이
        Vector3 start = hp.position; start.y = gY;
        Vector3 cam = viewCamera.transform.position; cam.y = gY;
        Vector3 dir = (cam - start); dir.y = 0; dir.Normalize();       // 모델이 걸어오는 방향

        Undo.RecordObject(assetStage, "Fit runway asset");
        // 1) 원점·기본 크기로 놓고, 실제 메시에서 런웨이와 백드롭 위치를 잰다 (가져오기 설정과 상관없이 동작)
        assetStage.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        assetStage.localScale = Vector3.one;
        WidenStage();
        Bounds rw, bd;
        if (!PartBounds("Runway", out rw) || !PartBounds("Backdrop", out bd))
        {
            Debug.LogError("[RunwayStage] 에셋에서 'Runway' / 'Backdrop' 재질을 못 찾았어요. RunwayStage.obj가 FashionRunway 아래에 있는지 확인하세요.");
            return;
        }
        bool alongZ = rw.size.z >= rw.size.x;
        float width = (alongZ ? rw.size.x : rw.size.z) / Mathf.Max(stageWiden, 0.01f);   // 넓히기 전 원래 폭 기준으로 크기 결정
        float k = (assetWidthRatio * height) / Mathf.Max(width, 1e-4f);  // 런웨이 폭 = 키 x assetWidthRatio

        // 런웨이 앞쪽 방향 = 백드롭에서 런웨이 중심으로
        Vector3 axis = alongZ ? Vector3.forward : Vector3.right;
        float sgn = Mathf.Sign(Vector3.Dot(rw.center - bd.center, axis));
        Vector3 f = axis * (sgn == 0 ? 1 : sgn);
        // 백드롭 앞면 (런웨이는 백드롭 뒤 무대 안쪽까지 이어져 있어서, 기준은 백드롭 앞면으로)
        float bdFront = Vector3.Dot(bd.center, f) + (alongZ ? bd.extents.z : bd.extents.x);
        Vector3 backEnd = rw.center + f * (bdFront - Vector3.Dot(rw.center, f)); backEnd.y = rw.max.y;
        Vector3 startLocal = backEnd + f * (assetStartRatio * height / k); // 모델이 설 자리 (크기 맞추기 전 단위)

        // 2) 크기·방향·위치 적용
        Quaternion rot = Quaternion.FromToRotation(f, dir);
        assetStage.localScale = Vector3.one * k;
        assetStage.rotation = rot;
        assetStage.position = start - rot * (startLocal * k);
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
        Debug.Log($"[RunwayStage] 에셋 무대를 맞췄어요: 크기 x{k:F2}, 런웨이 폭 {width * stageWiden * k:F2} (키 {height:F2}, 넓히기 x{stageWiden:F1}), 방향 {rot.eulerAngles.y:F0}도, 위치 {assetStage.position}");
    }

    // 관객 크기는 그대로, 무대(런웨이·바닥·벽·조명 줄)만 옆(x)으로 넓히고 관객석은 바깥으로 밀기
    void WidenStage()
    {
        foreach (Transform c in assetStage)
        {
            Undo.RecordObject(c, "Widen stage");
            c.localPosition = Vector3.zero; c.localRotation = Quaternion.identity; c.localScale = Vector3.one;
        }
        Bounds rw0;
        if (!PartBounds("Runway", out rw0)) return;
        float push = (stageWiden - 1f) * rw0.extents.x;            // 런웨이 한쪽이 늘어난 만큼
        foreach (Transform c in assetStage)
        {
            var r = c.GetComponentInChildren<Renderer>();
            if (r == null) continue;
            if (c.name.StartsWith("Crowd"))
            {
                float side = Mathf.Sign(r.bounds.center.x - rw0.center.x);
                c.localPosition = new Vector3(side * push, 0f, 0f);
            }
            else
            {
                c.localScale = new Vector3(stageWiden, 1f, 1f);      // RunwayStage, Lights: 옆으로 늘림
            }
        }
    }

    // assetStage 아래에서 재질 이름에 key가 들어간 부분의 월드 범위
    bool PartBounds(string key, out Bounds b)
    {
        b = new Bounds(); bool any = false;
        foreach (var mf in assetStage.GetComponentsInChildren<MeshFilter>())
        {
            var r = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
            if (r == null || mesh == null) continue;
            var mats = r.sharedMaterials; var v = mesh.vertices;
            for (int i = 0; i < mesh.subMeshCount && i < mats.Length; i++)
            {
                if (mats[i] == null || !mats[i].name.Contains(key)) continue;
                foreach (int t in mesh.GetTriangles(i))
                {
                    Vector3 p = mf.transform.TransformPoint(v[t]);
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
        }
        return any;
    }

    [ContextMenu("씬의 무대 지우기")]
    void RemoveFromScene()
    {
        var old = transform.Find(ROOT_NAME);
        if (old != null) { Undo.DestroyObjectImmediate(old.gameObject); EditorSceneManager.MarkSceneDirty(gameObject.scene); }
        Debug.Log("[RunwayStage] 무대를 지웠어요. 어두워진 벽·조명·카메라 설정은 Ctrl+Z로 되돌릴 수 있어요.");
    }
#endif
}
