using UnityEngine;

// 앞·뒤·옆·대각선 4방향에서 모델을 동시에 보는 카메라 (Play 중)
// 사용법: 빈 오브젝트에 붙이고 Model에 Mia 넣기 → Play
//   Inspector의 View 칸 또는 키보드 숫자로 화면 바꾸기
//   0 = 원래 Main Camera, 1 = 앞, 2 = 뒤, 3 = 옆, 4 = 대각선, 5 = 4분할로 한꺼번에
// 방향 기준은 Main Camera(관객석) 쪽이 '앞'. 모델이 돌아도 카메라는 돌지 않고 위치만 따라감.
public class MultiViewCameras : MonoBehaviour
{
    public enum View { Main = 0, Front = 1, Back = 2, Side = 3, Diagonal = 4, Grid = 5 }

    public Animator model;                   // Mia
    public Camera mainCamera;                // 비워두면 Main Camera
    public View view = View.Grid;

    [Header("카메라 위치 (모델 키의 배수)")]
    [Range(1f, 6f)] public float distance = 2.2f;
    [Range(0f, 1.5f)] public float height = 0.6f;      // 카메라 높이
    [Range(0f, 1.2f)] public float lookHeight = 0.55f;  // 바라보는 높이 (0 = 발, 1 = 머리)
    [Range(20f, 70f)] public float fieldOfView = 35f;
    [Tooltip("따라가는 부드러움 (클수록 빨리 따라감)")]
    public float follow = 6f;

    readonly Camera[] cams = new Camera[4];
    readonly string[] names = { "Cam_Front", "Cam_Back", "Cam_Side", "Cam_Diagonal" };
    readonly float[] yaw = { 0f, 180f, 90f, 45f };     // '앞' 기준으로 돌아간 각도
    Transform hips;
    float H = 1.7f, footOffset;
    Vector3 center, fwd;
    View shown = (View)(-1);

    void Start()
    {
        if (mainCamera == null) mainCamera = Camera.main;
        if (model == null) { Debug.LogError("[MultiViewCameras] Model에 Mia(Animator)를 넣어주세요"); enabled = false; return; }
        hips = model.GetBoneTransform(HumanBodyBones.Hips);
        var head = model.GetBoneTransform(HumanBodyBones.Head);
        var lf = model.GetBoneTransform(HumanBodyBones.LeftFoot);
        var rf = model.GetBoneTransform(HumanBodyBones.RightFoot);
        if (hips == null || head == null || lf == null || rf == null) { Debug.LogError("[MultiViewCameras] Mia의 Humanoid 뼈를 찾지 못했어요"); enabled = false; return; }
        float ground = Mathf.Min(lf.position.y, rf.position.y);
        H = Mathf.Max(head.position.y - ground, 0.1f) * 1.08f;
        footOffset = hips.position.y - ground;

        // '앞' = 모델에서 관객석(Main Camera) 쪽 방향 (수평)
        fwd = mainCamera != null ? mainCamera.transform.position - hips.position : Vector3.back;
        fwd.y = 0;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.back;

        for (int i = 0; i < 4; i++)
        {
            var g = new GameObject(names[i]);
            g.transform.SetParent(transform, false);
            var c = g.AddComponent<Camera>();
            if (mainCamera != null) c.CopyFrom(mainCamera);   // 배경색·클리핑 등 Main Camera와 같게
            c.depth = (mainCamera != null ? mainCamera.depth : 0) + 1 + i;
            c.enabled = false;
            cams[i] = c;
        }
        center = Target();
        Place(1f);
    }

    Vector3 Target()
    {
        Vector3 p = hips.position;
        p.y = p.y - footOffset + lookHeight * H;              // 발 높이 기준으로 바라보는 높이
        return p;
    }

    void Place(float t)
    {
        center = Vector3.Lerp(center, Target(), t);
        for (int i = 0; i < 4; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, yaw[i], 0f) * fwd;
            var tr = cams[i].transform;
            tr.position = center + dir * (distance * H) + Vector3.up * ((height - lookHeight) * H);
            tr.LookAt(center);
            cams[i].fieldOfView = fieldOfView;
        }
    }

    void ReadKeys()
    {
#if ENABLE_INPUT_SYSTEM
        // 새 Input System (Player Settings의 Active Input Handling이 Input System 또는 Both)
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            if (kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame) view = View.Main;
            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) view = View.Front;
            if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) view = View.Back;
            if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) view = View.Side;
            if (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame) view = View.Diagonal;
            if (kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame) view = View.Grid;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        // 예전 Input Manager
        if (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Keypad0)) view = View.Main;
        if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) view = View.Front;
        if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) view = View.Back;
        if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) view = View.Side;
        if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) view = View.Diagonal;
        if (Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.Keypad5)) view = View.Grid;
#endif
    }

    void Apply()
    {
        if (shown == view) return;
        shown = view;
        if (mainCamera != null) mainCamera.enabled = view == View.Main;
        for (int i = 0; i < 4; i++)
        {
            bool on = view == View.Grid || (int)view == i + 1;
            cams[i].enabled = on;
            if (view == View.Grid)
                cams[i].rect = new Rect((i % 2) * 0.5f, (i < 2) ? 0.5f : 0f, 0.5f, 0.5f);   // 위: 앞·뒤, 아래: 옆·대각선
            else
                cams[i].rect = new Rect(0f, 0f, 1f, 1f);
        }
    }

    void LateUpdate()
    {
        if (cams[0] == null) return;                         // 시작할 때 뼈를 못 찾아 카메라를 못 만든 경우
        ReadKeys();
        Apply();
        Place(1f - Mathf.Exp(-follow * Time.deltaTime));
    }

    void OnGUI()
    {
        if (view != View.Grid) { GUI.Label(new Rect(10, 10, 300, 20), "[" + view + "]  0 원래 / 1 앞 / 2 뒤 / 3 옆 / 4 대각선 / 5 4분할"); return; }
        float w = Screen.width * 0.5f, h = Screen.height * 0.5f;
        GUI.Label(new Rect(10, 10, 200, 20), "앞");
        GUI.Label(new Rect(w + 10, 10, 200, 20), "뒤");
        GUI.Label(new Rect(10, h + 10, 200, 20), "옆");
        GUI.Label(new Rect(w + 10, h + 10, 200, 20), "대각선");
    }

    void OnDisable()
    {
        if (mainCamera != null) mainCamera.enabled = true;
        foreach (var c in cams) if (c != null) c.enabled = false;
        shown = (View)(-1);
    }
}
