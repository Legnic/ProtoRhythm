# ProtoRhythm 작업 노트

리듬게임(VSRG, 세로 스크롤 4키) 매커니즘 이해를 위한 프로토타입. 다른 PC에서 이어서 작업하기 위한 정리 문서.
마지막 갱신: 2026-12-07 (커밋 `368bcb5` 기준)

---

## 1. 환경

| 항목 | 값 |
|---|---|
| Unity | **6000.6.0f1** (URP 17.6.0) |
| 저장소 | GitHub `Legnic/ProtoRhythm`, 브랜치 `main` |
| 화면 | 세로 1080×1920 (Canvas Reference 동일) |
| 입력 | New Input System 1.20.0 (기본 키 D F J K) |
| 주요 패키지 | Addressables 4.0.1, Input System, uGUI, TextMeshPro, Timeline, `com.unity.pipeline`(CLI 연동, 실험판) |
| 로컬 패키지 | `Packages/com.binarycharm.*` (텍스트 컬러 버튼 등, 저장소에 포함) |
| 외부 에셋 | `Assets/JMO Assets` (Cartoon FX, 저장소에 포함) |
| PlayerPrefs | Company `KSM` / Product `ProtoRhythm` (Windows 레지스트리 `HKCU\Software\KSM\...`) |

### 새 PC 세팅 순서
1. Unity Hub에서 **6000.6.0f1** 설치 (다른 버전으로 열면 업그레이드 프롬프트가 뜸 — 버전 맞추기 권장)
2. `git clone https://github.com/Legnic/ProtoRhythm.git`
3. Hub에서 프로젝트 열기 → 첫 임포트에 시간 소요(Library 재생성)
4. **Addressables 빌드**: `Window > Asset Management > Addressables > Groups` → `Build > New Build > Default Build Script`
   (에디터 Play Mode Script가 "Use Existing Build"면 필수. "Use Asset Database"면 생략 가능)
5. `TitleScene`에서 Play
6. 옵션(PlayerPrefs: 키 매핑, 오프셋, 볼륨 등)은 PC별로 저장되므로 새 PC에서는 기본값으로 시작함

> `.gitignore`에 `*.unitypackage`, `Library/`, `UserSettings/`, `*.csproj` 등이 제외되어 있음. `Assets/Editor/AudioPreviewCache/`도 제외(자동 생성).

---

## 2. 씬 흐름

`TitleScene` → `SelectScene`(곡/난이도 선택) → `PlayScene` → `ResultScene`
`TitleScene` → `OptionsScene`(옵션)

- 씬 간 데이터는 정적 클래스 `GameSession`(선택 곡/난이도, 최종 점수 등)으로 전달
- 씬 전환은 `SceneLoader`(비동기 로딩 화면)

---

## 3. 스크립트 구조 (`Assets/Scripts`)

| 분류 | 파일 |
|---|---|
| 시간/재생 | `RhythmClock`(dspTime 기반 곡 시각, 일시정지/재개), `SongLoader`(곡+채보 배선 후 재생), `AudioBootstrap`, `AudioWarmup` |
| 노트 | `NoteSpawner`, `Note`, `NoteRegistry`(레인별 활성 노트), `ObjectPool`, `ChartData`, `ChartSpeedTable`(변속) |
| 판정/점수 | `InputJudge`, `JudgmentWindows`, `ScoreManager`, `TimingFeedback`(FAST/LATE), `ComboDisplayUI`, `JudgmentPopupUI`, `TimingFeedbackPopupUI` |
| 연출 | `LaneKeyBeam`(키 빔), `LaneHitEffect`, `JudgmentHitEffectSpawner`, `KeyHitSound`(bells 효과음), `CountdownUI`, `SongProgressBar`, `FlipbookAnimator` |
| 플레이 흐름 | `GameManager`(배속·거리 계산), `PlaySceneController`(일시정지/다시하기/결과 전환), `LaneManager` |
| 곡 데이터 | `SongData`, `SongLibrary`, `SongBackgroundCache`, `SongPreviewPlayer`, `SongSelectUI` |
| 옵션 | `GameSettings`(PlayerPrefs 래퍼), `OptionsUI`(탭 4개), `VolumeController`(사운드 탭), `CalibrationController`, `KeyMappingController`, `NoteSkinUI`, `ScrollSpeedSlider`, `TimingFeedbackModeController` |
| 공용 | `AddressableAssetSlot<T>`(비동기 로드/해제), `SceneLoader`, `FrameHitchLogger` |
| 기타 UI | `TitleUI`, `ResultUI`, `AmbientLoopPlayer` |

### 에디터 도구 (`Assets/Editor`)
- `Rhythm/Chart Editor` — 채보 편집기 (`ChartEditorWindow`, `ChartTimeGrid`, `AudioPreviewUtility`)
- `Rhythm/Tests/Auto Play All Charts` — 모든 채보 자동 플레이 검증
- `Rhythm/Tests/Key Input And SFX Test` — 키 입력/효과음 테스트

---

## 4. 데이터/에셋

- **곡**: `Assets/Musics/*.asset`(SongData) — ChipTune, FuturisticJoseonVibe, GlitchHop, HappyCore. 목록은 `SongLibrary.asset`
- **채보**: `Assets/ChartData/*.asset` (난이도별)
- **Addressables 그룹**: `SongAudio`(곡 음원), `Default Local Group`(배경 이미지, `KeyHit_Bells` 효과음 등)
  - 새 곡 추가 시 음원/배경을 Addressable로 등록해야 로드됨
- **폰트**: TMP `Jua SDF` (Static 아틀라스) — 새 한글 문구를 추가하면 글리프가 없어 □로 보일 수 있음 → 아틀라스에 해당 글자 추가 필요

### PlayerPrefs 키 (`GameSettings`)
`AudioOffset`, `LaneKey_0~3`, `MasterVolume`, `SfxEnabled`, `SfxVolume`, `ScrollSpeed`, `NoteSkin`, `TimingFeedbackDeadZone`, `TimingFeedbackDisplayMode`

### 판정 범위 (`JudgmentWindows`)
Perfect ±80ms / Great ±120ms / Good ±160ms / Miss ±160ms 밖

---

## 5. 핵심 설계 메모

- **시간은 `AudioSettings.dspTime` 기준** (`Time.time` 아님). 일시정지도 `Time.timeScale`이 아니라 `RhythmClock.Pause()/Resume()`
- **노트 위치는 매 프레임 `CurrentTime`으로 재계산** (`judgmentY + GetDistance(t, hitTime)`) → 시각만 되돌리면 노트가 저절로 위로 되감김
- **리드인** = 카운트다운(최소 3초) + 노트 낙하 시간(`noteLeadTime`). `CurrentTime`이 음수인 구간
- **배속**: `EffectiveSpeed = 기본 8 × ScrollSpeed(배속)`
- **월드 좌표**: 카메라 Orthographic 7, y=1 (보이는 y −6~8, x ±3.94), 노트 생성 y=6, 판정선 y=−4, 레인 x = −3, −1, 1, 3
  - 1080×1920 기준 **1유닛 ≈ 137 px**
- **일시정지 재개(DJMAX 방식)**: 1.5초 되감기(0.6초 상승 연출) + 3-2-1 카운트다운. 카운트다운 중 Esc/입력 차단. 시작 카운트다운 중 멈췄다면 재개 카운트다운 생략
- **코드 규칙**
  - 새 기능은 **오브젝트 풀링 + 비동기 로딩**을 기본으로 (`ObjectPool`, `AddressableAssetSlot`, `SceneLoader`, `SongBackgroundCache` 패턴 재사용) — 프레임 드랍 방지
  - 주석은 한국어, 함수마다 `// 기능:` / `// 원리:` 형식
  - 버튼 이벤트는 인스펙터가 아니라 코드(`onClick.AddListener`)로 연결

---

## 6. 개발 이력

| 날짜 | 내용 |
|---|---|
| 2026-09-11 | 프로젝트 시작, Chart Editor, 첫 채보 |
| 09-14 | 곡 선택, 변속 기능, 스포너 버그 수정 |
| 09-16~17 | 씬 분리, 일시정지, 판정 출력, 미리듣기, 이미지 |
| 09-18 | 최적화(풀링/비동기), 로딩 화면, 볼륨 조절, 세부 판정, 콤보 |
| 09-21~23 | 텍스트 컬러, 타이틀 애니메이션, 비주얼 개선 |
| 10-13 | 진행도 표시, 둥근 노트(노트 스킨) |
| 10-26 | 키 매핑 사라짐 버그 수정 |
| 11-26 | FuturisticJoseonVibe 곡 추가(Normal/Hard), 테스트 곡/음원 제거 |
| 11-27 | 옵션 키 매핑 표시 수정, bells 키 효과음, 옵션 **사운드 탭**(효과음 on/off·볼륨·미리듣기) |
| 11-28 | 0.5배속 버그, 채보 멜로디 중심 재작성, Chart Editor 템포 맵, **배속 조절**, 자동 플레이 테스트, **키 빔** |
| 11-30 | **일시정지 재개 되감기+카운트다운**, 다시하기 노트 폭발 버그 수정 |
| 12-01 | 시작 카운트다운 중 일시정지 시 3-2-1 중복 수정, FJV2 채보 수정 |

---

## 7. 다음 작업 / 메모

- **기어(판정선 주변 프레임, DJMAX 스타일)** 제작 예정
  - 현재 레인 전체 폭 8유닛(≈1097 px)이 화면 폭(1080 px)보다 넓어 프레임 공간이 없음 → 레인 간격 축소 필요 (예: 1.5 → 레인 폭 206 px, 전체 823 px, 양옆 ≈128 px 여유)
  - 이미지 PPU 137로 통일하면 1 px = 화면 1 px
  - 조각 구성: 하단 키 패널(판정선~화면 아래, 높이 274 px) + 좌우 레일 + 레인 바닥, 9-slice 권장
  - 정렬 순서: 배경 −100 < 기어 −50 < 레인 구분선 −1 < 판정선/노트 0
  - 노트 폭(현재 1유닛)도 레인 폭에 맞춰 조정 필요
- 저장소에 안 올린 로컬 파일: `TitleThumbnail.png`(타이틀 썸네일, 노션 디자인 항목에 사용)
- 노션 프로젝트 페이지: "리듬게임 매커니즘 이해를 위한 프로토 타입 제작 프로젝트"

---

## 8. Claude Code로 작업할 때 (선택)

- Unity 에디터를 CLI로 제어: `unity status` → `unity command eval '<C# 코드>'`, `unity command recompile` / `recompile_status`, `editor_play` / `editor_stop` (`com.unity.pipeline` 패키지 필요)
- eval 팁: 타입은 전체 이름(`UnityEngine.GameObject`), float 리터럴에 `f`, 마지막에 `return 값`
- 에디터 창이 포커스를 잃으면 Play Mode가 멈출 수 있음 → 테스트 시 `Application.runInBackground = true`
- 테스트 중 사용자의 PlayerPrefs를 덮어쓰지 말 것(바꿨다면 원래 값 복원)
- 이 문서를 첫 메시지에 "PROJECT_NOTES.md 읽고 시작"이라고 하면 맥락을 이어받을 수 있음
