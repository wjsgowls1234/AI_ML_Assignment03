# Assignment 03 — 3D Motion Data Post-Processing

카메라 한 대로 찍은 런웨이 워킹 영상(t1_pants_walk_turn, 47.1초)에서 3D 관절을 뽑고, 앞뒤 거리를 잘못 잡아서 생기는 문제를 보정한 과제입니다.
인공지능과 머신러닝 · 전혜진

## 폴더 구조

```
AI_ML_Python_Final/final_project/
  scripts/        p1_1 ~ p1_4 (이번 과제), p2 ~ p4 (기말용 템플릿, 수정 안 함)
  data/raw_keypoints/   p1_1 결과 (t1_pants_walk_turn.npz)
  data/processed/       p1_2 ~ p1_4 결과 (npy, 그래프 png, Unity용 CSV 0~3)
  utils/, environment.yml
AI_ML_Unity_Final/UnityProject/
  Assets/Scripts/       Unity 스크립트
  Assets/Character/Mia/ 아바타 + CLO 드레스
```

## 실행 순서

`final_project` 폴더에서 실행합니다. (환경: `environment.yml`, Python 3.10, mediapipe 0.10.21)

| 순서 | 파일 | 하는 일 | 결과 |
|---|---|---|---|
| 1 | `scripts/p1_1_create_raw_keypoints.py` | 영상에서 MediaPipe 33개 관절 추출 (+ 화면 2D 좌표 저장) | `data/raw_keypoints/*.npz` |
| 2 | `scripts/p1_2_post_processing.py` | 프레임마다 가장 낮은 발을 바닥(0)에 맞춤 | `*_raw.npy`, `*_target.npy` |
| 3 | `scripts/p1_3_root_motion.py` | 화면 속 몸통 크기·골반 위치로 몸 이동(앞으로 걷기) 추가 | `*_root.npy`, `*_root.png` |
| 4 | `scripts/p1_4_body_fix.py` | 몸 보정 + 걸음 다시 만들기 + 평가 그래프 + Unity CSV | `*_fixed.npy`, `*_fixed.png`, CSV 0~3 |

Unity CSV (`data/processed`)

| 번호 | 파일 | 내용 |
|---|---|---|
| 0 | `t1_pants_walk_turn_0_raw.csv` | 추출 그대로 |
| 1 | `t1_pants_walk_turn_1_root.csv` | 앞으로 걷기만 추가 (p1_3) |
| 2 | `t1_pants_walk_turn_2_fixed.csv` | **최종 후처리** |
| 3 | `t1_pants_walk_turn_3_lite.csv` | 원래 동작을 최대한 두고 최소한만 고친 비교용 |

## 파일 구분

| 구분 | 파일 |
|---|---|
| 제공 (수정 없음) | `p1_2_post_processing.py`의 후처리 함수, `p2`~`p4`, `utils/`, Unity 기본 스크립트(BlazeDataExtraction, CSV Loader 등) |
| 제공 + 수정 | `p1_1_create_raw_keypoints.py` (화면 2D 좌표 추가 저장), `p1_2_post_processing.py` (t4 제외) |
| 추가 | `p1_3_root_motion.py`, `p1_4_body_fix.py` / Unity: `MultiViewCameras.cs`, `HandBodyFix.cs`, `ClothAutoSetup.cs`, `ClothSettle.cs`, `StageLightsSetup.cs`, `RunwaySound.cs`, `RunwayStage.cs` |

교수님 원본 코드는 별도 zip으로 함께 올렸습니다.

## p1_4에서 고친 것

| 문제 | 이렇게 보고 | 이렇게 고침 |
|---|---|---|
| 걷는 길·턴 | 런웨이는 일직선, 한 프레임에 크게 도는 건 오류 | 옆 흔들림 제거, 뒤집힌 턴은 0.85초에 걸쳐 같은 방향으로 돌림 |
| 몸의 규칙 | 뼈 길이는 그대로, 무릎은 앞으로만, 손은 몸 밖 | 뼈 길이 고정, 꺾인 무릎·뚫은 손 바로잡기 |
| 다리 앞뒤 | 먼 발일수록 화면에서 위쪽에 보임 | 화면 속 발 위치로 두 발 앞뒤 간격 다시 계산 |
| 미끄러짐 | 디딘 발은 바닥에 붙어 있어야 함 | 발 고정 후 무릎 위치 계산(2-bone IK), 튀는 구간은 천천히 |

## 결과 (요약)

| 문제 | 보정 전 | 최종 (2번) |
|---|---|---|
| 발이 바닥 아래 | 평균 84 cm | 0 |
| 뼈 길이 흔들림 | 1.92 cm | 0.16 cm |
| 무릎 뒤로 꺾임 | 137 프레임 | 0 |
| 손이 몸통 뚫음 | 245 프레임 | 0 |
| 디딘 발 미끄러짐 | 0.81 m/s | 0.05 m/s |
| 턴 한 프레임 회전 | 161° | 15° |

## Unity 실행

1. Unity 2022.3으로 `AI_ML_Unity_Final/UnityProject` 열기 → BlazePose 씬
2. CSV Loader에 `final_project/data/processed` 폴더 지정 → 인덱스 2(최종) 선택 → Play
3. 카메라: 숫자 키 0 원래 / 1 앞 / 2 뒤 / 3 옆 / 4 대각선 / 5 4분할

## 올리지 않은 것과 출처

아래는 라이선스·저작권 때문에 저장소에 넣지 않았습니다. 실행하려면 직접 받아 같은 위치에 넣어 주세요.

- 원본 영상: Laura Issela, "How To Walk The Runway Like A Model" (YouTube `bSCY9E4ezmE`) → `data/raw_videos/`
- 무대: "Fashion Show Runway" (RenderHub, Extended Use License) → `Assets/FashionRunway/`
- 음악·효과음·전광판 영상: Mixkit (Mixkit License) → `Assets/Sounds/`, `Assets/Video/`
