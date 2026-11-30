# Assignment 03 - 3D Motion Data Post-Processing

인공지능과 머신러닝 / 전혜진

런웨이 워킹 튜토리얼 영상(t1_pants_walk_turn, 약 47초)에서 MediaPipe로 3D 관절을 뽑고, 생긴 문제들을 후처리로 고쳐 봤습니다.
카메라 한 대로 찍은 영상이라 앞뒤 거리가 잘 안 맞아서, 발이 바닥에 박히거나 미끄러지고, 무릎이 뒤로 꺾이고, 턴할 때 몸이 한 번에 뒤집히는 문제가 있었습니다.

## 코드

`AI_ML_Python_Final/final_project/scripts` 에서 순서대로 실행합니다.

- `p1_1_create_raw_keypoints.py` : 관절 추출 (제공 코드에 화면 2D 좌표 저장 추가)
- `p1_2_post_processing.py` : 발을 바닥에 맞추기 (제공 코드, t4 영상은 제외)
- `p1_3_root_motion.py` : 몸 이동 추가 (직접 작성)
- `p1_4_body_fix.py` : 몸 보정, 걸음 다시 만들기, 그래프, Unity용 CSV (직접 작성)
- `p2` ~ `p4` 는 기말용 템플릿이라 그대로 두었습니다.

p1_4 결과로 `data/processed` 에 CSV 4개가 나옵니다.
0 = 추출 그대로, 1 = 앞으로 걷기만 추가, 2 = 최종 후처리, 3 = 덜 고친 비교용(lite)

## p1_4에서 고친 것

- 런웨이는 일직선이라고 보고 옆으로 흔들린 만큼 빼기
- 한 프레임에 확 뒤집히는 턴은 0.85초 동안 천천히 돌도록 바꾸기
- 뼈 길이 고정, 뒤로 꺾인 무릎과 몸통을 뚫은 손 바로잡기
- 화면 속 두 발 위치로 발 앞뒤 간격 다시 계산하기
- 디딘 발을 바닥에 고정하고 무릎 위치를 다시 계산(IK)해서 미끄러짐 없애기

결과: 디딘 발 미끄러짐 0.81 → 0.05 m/s, 무릎 꺾임 137 → 0 프레임, 손 뚫림 245 → 0 프레임, 턴 한 프레임 회전 161° → 15°

## Unity

`AI_ML_Unity_Final/UnityProject/Assets/Scripts` 에 직접 만든 스크립트만 올렸습니다. (프로젝트 전체는 용량이 커서 제외)
MultiViewCameras(4방향 카메라), HandBodyFix(손이 몸에 안 들어가게), ClothAutoSetup / ClothSettle(옷 시뮬레이션), StageLightsSetup, RunwaySound, RunwayStage

`videos` 폴더에 최종 결과(2번) 녹화가 있습니다. 옷 입힌 버전과 안 입힌 버전입니다.

교수님 원본 코드는 zip으로 따로 올렸습니다.

## 출처

- 영상: Laura Issela, How To Walk The Runway Like A Model (YouTube)
- 무대: Fashion Show Runway (RenderHub)
- 음악, 효과음, 전광판 영상: Mixkit

원본 영상과 무대·음악 파일은 라이선스 때문에 올리지 않았습니다.
