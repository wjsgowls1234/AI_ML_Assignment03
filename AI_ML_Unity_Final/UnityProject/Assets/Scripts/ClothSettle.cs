using UnityEngine;

// 재생을 시작할 때 드레스(Cloth)가 튕겨나가는 것을 막는다.
// 원인: reset & play 순간 캐릭터가 기본 자세에서 첫 프레임 자세·위치로 순간이동 → Cloth가 엄청 빠른 움직임으로 받아들임.
// 동작: 재생이 (다시) 시작되는 순간 Cloth의 이동 기록을 지우고(ClearTransformMotion),
//       처음 settleTime초 동안만 흔들림(월드 속도·가속 반영)을 줄였다가 원래 값으로 서서히 되돌린다.
// 붙이는 곳: Cloth 컴포넌트가 있는 오브젝트 (Mia_Unity_Cloth). 걸을 때의 흔들림은 원래 값 그대로.
[DefaultExecutionOrder(1100)]
[RequireComponent(typeof(Cloth))]
public class ClothSettle : MonoBehaviour
{
    public BlazeDataExtraction player;          // 비워두면 자동으로 찾음
    [Tooltip("시작 후 흔들림을 줄여 두는 시간 (초)")]
    [Range(0.1f, 3f)] public float settleTime = 1.0f;
    [Tooltip("시작 직후 몇 프레임 동안 이동 기록을 계속 지울지")]
    [Range(1, 10)] public int clearFrames = 4;
    [Tooltip("시작 직후 감쇠 (클수록 덜 흔들림)")]
    [Range(0f, 1f)] public float startDamping = 0.9f;

    Cloth cloth;
    float baseVel, baseAcc, baseDamp;
    float timer = -1f;
    int clearLeft;
    int lastFrame = int.MaxValue;
    bool lastPlay;

    void Start()
    {
        cloth = GetComponent<Cloth>();
        if (player == null) player = FindObjectOfType<BlazeDataExtraction>();
        baseVel = cloth.worldVelocityScale;
        baseAcc = cloth.worldAccelerationScale;
        baseDamp = cloth.damping;
    }

    void Begin()
    {
        timer = 0f;
        clearLeft = clearFrames;
        cloth.worldVelocityScale = 0f;
        cloth.worldAccelerationScale = 0f;
        cloth.damping = Mathf.Max(baseDamp, startDamping);
        cloth.ClearTransformMotion();
    }

    void LateUpdate()
    {
        if (player != null)
        {
            bool play = player.b_play;
            int f = player.Frame;
            if ((play && !lastPlay) || f < lastFrame - 2) Begin();   // 재생 시작 또는 처음으로 되감기
            lastPlay = play;
            lastFrame = f;
        }
        if (timer < 0f) return;

        if (clearLeft > 0) { cloth.ClearTransformMotion(); clearLeft--; }   // 첫 프레임 순간이동까지 확실히 지움

        timer += Time.deltaTime;
        float k = Mathf.Clamp01(timer / settleTime);
        k = k * k * (3f - 2f * k);                                   // 부드럽게 원래 값으로
        cloth.worldVelocityScale = Mathf.Lerp(0f, baseVel, k);
        cloth.worldAccelerationScale = Mathf.Lerp(0f, baseAcc, k);
        cloth.damping = Mathf.Lerp(Mathf.Max(baseDamp, startDamping), baseDamp, k);
        if (k >= 1f) timer = -1f;
    }

    void OnDisable()
    {
        if (cloth == null) return;
        cloth.worldVelocityScale = baseVel;
        cloth.worldAccelerationScale = baseAcc;
        cloth.damping = baseDamp;
    }
}
