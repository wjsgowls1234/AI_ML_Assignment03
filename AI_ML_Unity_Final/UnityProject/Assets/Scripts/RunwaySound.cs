using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 패션쇼 소리
/// - 배경 음악 / 관객 웅성거림: 애니메이션 재생 중 반복
/// - 카메라 셔터: RunwayStage의 플래시가 터질 때 (셔터 소리를 넣었을 때만)
/// 붙이는 곳: 아무 오브젝트 (예: World). 기존 스크립트는 건드리지 않는다.
/// </summary>
public class RunwaySound : MonoBehaviour
{
    [Header("연결")]
    public BlazeDataExtraction player;          // World의 BlazeDataExtraction (비워두면 자동으로 찾음)

    [Header("소리 파일")]
    public AudioClip music;
    public AudioClip crowdLoop;                 // 관객 웅성거림 (반복)
    public AudioClip shutter;                   // 카메라 셔터 (선택)

    [Header("볼륨")]
    [Range(0, 1)] public float musicVolume = 0.35f;
    [Range(0, 1)] public float crowdVolume = 0.15f;
    [Range(0, 1)] public float shutterVolume = 0.6f;

    AudioSource sfx, musicSrc, crowdSrc;
    readonly List<Light> flashes = new List<Light>();
    readonly Dictionary<Light, float> prevFlash = new Dictionary<Light, float>();

    void Start()
    {
        if (player == null) player = FindObjectOfType<BlazeDataExtraction>();
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        musicSrc = MakeLoop(music, musicVolume);
        crowdSrc = MakeLoop(crowdLoop, crowdVolume);

        foreach (var l in FindObjectsOfType<Light>())
            if (l.name == "Flash") { flashes.Add(l); prevFlash[l] = 0f; }
    }

    AudioSource MakeLoop(AudioClip clip, float vol)
    {
        if (clip == null) return null;
        var s = gameObject.AddComponent<AudioSource>();
        s.clip = clip; s.loop = true; s.volume = vol; s.playOnAwake = false;
        return s;
    }

    void FixedUpdate()
    {
        if (player == null) return;
        bool playing = player.b_play;
        SetLoop(musicSrc, playing, musicVolume);
        SetLoop(crowdSrc, playing, crowdVolume);
    }

    void SetLoop(AudioSource s, bool on, float vol)
    {
        if (s == null) return;
        s.volume = vol;
        if (on && !s.isPlaying) s.Play();
        else if (!on && s.isPlaying) s.Pause();
    }

    void Update()
    {
        // 플래시가 터지는 순간(밝기가 확 올라갈 때) 셔터 소리
        if (shutter == null) return;
        foreach (var l in flashes)
        {
            if (l == null) continue;
            float prev = prevFlash[l];
            if (l.intensity > 3f && prev <= 3f) sfx.PlayOneShot(shutter, shutterVolume);
            prevFlash[l] = l.intensity;
        }
    }
}
