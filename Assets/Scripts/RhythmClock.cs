using UnityEngine;

// ============================================================
// RhythmClock.cs
//   오디오 하드웨어의 정밀 시계(dspTime)를 기준으로
//   "지금이 노래의 몇 초 지점인지"를 계산해주는 시간 소스.
//   (이전에 Phigros 역설계 프로젝트에서 만든 것과 동일한 컴포넌트.
//    DJMAX 방식이든 Phigros 방식이든, "정확한 시간"이 필요하다는
//    점은 똑같기 때문에 그대로 재사용한다)
//
//   왜 Time.time이 아니라 AudioSettings.dspTime을 쓰는가:
//     Time.time은 프레임 간격(deltaTime)을 누적한 값이라
//     프레임이 드랍되면 오차가 누적되어 실제 오디오 재생 위치와
//     서서히 어긋난다. dspTime은 오디오 하드웨어의 절대 시각이라
//     이런 드리프트가 생기지 않는다.
//
//   곡 선택 UI가 생기면서 씬이 시작하자마자 자동으로 재생하지 않고,
//   플레이어가 곡을 고른 시점에 SongLoader가 Play()를 호출해서
//   재생을 시작한다. NoteSpawner는 IsActive(Play가 호출됐는지)를 직접
//   확인해서, 곡을 고르기 전에는 chart가 미리 배선되어 있어도 스폰하지
//   않는다 — chart == null 여부만으로는 "아직 재생 전"을 구분할 수 없기
//   때문이다(씬에 남아있던 이전 채보 참조 때문에 곡 선택 화면에서
//   노트가 미리 스폰되는 버그가 실제로 있었다).
// ============================================================
public class RhythmClock : MonoBehaviour
{
    [Header("오디오")]
    public AudioSource musicSource;

    [Tooltip("PlayScheduled 예약을 위한 준비 시간(초). 0.3~1초 정도를 권장한다.")]
    public float startDelay = 0.5f;

    [Header("레이턴시 보정")]
    [Tooltip("기기별 오디오/출력 지연 보정값(초). 캘리브레이션 결과를 저장해서 쓴다.")]
    public float audioOffset = 0f;

    private double dspSongStartTime;
    private bool started = false;
    private bool paused = false;

    // 재개 카운트다운(되감기 후 3-2-1) 상태. 이 동안 CurrentTime은 되감긴 시각에 얼어있다.
    private bool resumeCountdownActive = false;
    private double resumeStartDsp;
    private float resumeTargetTime;
    private float resumeFromTime;       // 되감기 연출의 시작 시각(= 일시정지한 시각)
    private double resumeAnimStartDsp;  // 되감기 연출이 시작된 dspTime
    private float resumeAnimSeconds;    // 되감기 연출 길이(초). 0이면 연출 없이 즉시 되감는다.

    // 외부(NoteSpawner, Note 등)에서 읽어가는, 보정이 반영된 현재 노래 재생 시각
    public float CurrentTime { get; private set; }

    [Tooltip("SongLoader가 계산해서 채워주는, 노트가 spawnY에서 judgmentY까지 떨어지는 데 걸리는 시간(초). " +
             "리드인 전체(카운트다운+이 시간) 중 뒤쪽 이 시간만큼이 '노트가 실제로 떨어지는 구간'이다. " +
             "CountdownUI가 카운트다운 숫자를 언제 그만 보여줄지 판단하는 데 쓴다.")]
    public float noteLeadTime = 0f;

    public bool HasStarted => started && CurrentTime >= 0f;

    // 기능: 일시정지 중인지 알려준다. InputJudge가 이 값을 보고 일시정지
    //       중에는 입력을 아예 무시한다.
    public bool IsPaused => paused;

    // 기능: 재개 카운트다운 중인지 알려준다. 이 동안에는 시간이 흐르지 않고 입력도 무시된다.
    public bool IsResuming => resumeCountdownActive;

    // 기능: 시간이 멈춰있는 상태(일시정지 중이거나 재개 카운트다운 중)인지 알려준다.
    //       InputJudge가 이 값으로 입력을 막는다.
    public bool IsFrozen => paused || resumeCountdownActive;

    // 기능: 재개 카운트다운이 끝나기까지 남은 시간(초). 카운트다운 중이 아니면 0.
    public float ResumeCountdownRemaining =>
        resumeCountdownActive ? Mathf.Max(0f, (float)(resumeStartDsp - AudioSettings.dspTime)) : 0f;

    // 기능: Play()가 이미 호출되어 곡 재생이 예약/진행 중인지 알려준다.
    // 원리: HasStarted와 다르다 — HasStarted는 "리드인(대기 시간)까지 지나
    //       실제로 노래가 흘러나오기 시작했는지"까지 확인하지만(CurrentTime >= 0),
    //       IsActive는 리드인 중이어도(CurrentTime이 아직 음수여도) true다.
    //       NoteSpawner는 리드인 중에도 이른 노트를 미리 스폰해야 하므로,
    //       "Play()가 호출됐는가"만 보는 이 값을 기준으로 삼아야 한다.
    public bool IsActive => started;

    // 기능: 지정된 오디오 클립의 재생을 예약하고, 시간 계산을 시작한다.
    //       SongLoader가 곡을 배선한 직후 호출한다. minLeadIn을 주면
    //       startDelay보다 그 값이 더 크면 그 값을 대신 쓴다.
    // 원리: musicSource.Play()로 즉시 재생하지 않고 PlayScheduled로 "앞으로
    //       (startDelay와 minLeadIn 중 더 큰 값)초 뒤"에 재생하도록 예약한다.
    //       startDelay는 원래 "오디오 하드웨어가 소리를 낼 준비 시간"만을 위한
    //       값(0.3~1초면 충분)이었는데, 그 값만 쓰면 문제가 생긴다 — 노트가
    //       spawnY에서 judgmentY까지 떨어지는 데 걸리는 시간(travelTime)이
    //       startDelay보다 길면, 채보 맨 앞쪽의 이른 노트들은 "리드인 동안
    //       화면 맨 위에서부터 떨어질 시간"을 다 못 받고 이미 절반쯘 떨어진
    //       채로 갑자기 나타나 버린다 — 음악은 정확히 제때 시작되는데(dspTime
    //       기준이라 항상 정확하다) 노트가 나오는 모양이 이상해서 "싱크가
    //       어긋난 것처럼" 보이는 원인이다. minLeadIn으로 SongLoader가
    //       "이 채보의 가장 이른 노트가 온전히 떨어지려면 최소 몇 초가
    //       필요한지"를 계산해서 넘겨주면, 실제 리드인이 그보다 짧아지지
    //       않는다. 다른 곡이 이미 재생 중일 수 있으므로 예약 전에 Stop()으로
    //       먼저 멈춘다.
    public void Play(float minLeadIn = 0f)
    {
        if (musicSource == null || musicSource.clip == null)
        {
            Debug.LogWarning("RhythmClock: musicSource 또는 musicSource.clip이 비어 있습니다.");
            return;
        }

        musicSource.Stop(); // 다른 곡이 재생 중이었을 수도 있으니 먼저 멈춘다.

        double actualDelay = System.Math.Max(startDelay, minLeadIn);
        double scheduledStartDspTime = AudioSettings.dspTime + actualDelay;
        musicSource.PlayScheduled(scheduledStartDspTime);

        dspSongStartTime = scheduledStartDspTime;

        // CurrentTime을 리드인 시작 값으로 즉시 맞춘다. Update()가 다음에 돌 때까지
        // 기다리면 그 사이 이전 곡(다시하기라면 직전 시도)의 시각이 그대로 남아 있어서,
        // 그 프레임에 NoteSpawner가 "이미 지나간" 노트 수십~수백 개를 한꺼번에 스폰해
        // 버린다(다시하기 직후 노트 폭발 버그). Update()가 계산하는 값과 같은 식이다.
        CurrentTime = -(float)actualDelay + audioOffset;

        started = true;
        paused = false;
        resumeCountdownActive = false;
    }

    // 기능: 재생을 일시정지한다 — 오디오도 멈추고, CurrentTime도 그 순간에서
    //       더 흐르지 않게 얼려둔다.
    // 원리: dspTime은 Time.timeScale과 무관하게 항상 흐르는 하드웨어 시계라서,
    //       "일시정지"라고 해서 저절로 멈추지 않는다. 여기서 직접 paused
    //       플래그로 Update()의 CurrentTime 갱신을 막아야 한다.
    //       오디오는 Pause()가 아니라 항상 Stop()한다 — 재개할 때 Resume()이
    //       어차피 재생 위치를 직접 지정해서(되감기) PlayScheduled를 새로 걸기
    //       때문에 이어서 재생할 필요가 없고, Unity의 AudioSource.Pause()/
    //       UnPause()가 "아직 시작 안 한 예약 재생"을 올바르게 다루지 못하는
    //       문제(음악이 노트보다 먼저 나오는 현상)도 함께 피할 수 있다.
    //       재개 카운트다운 중에는 일시정지를 무시한다(되감기 연출과 카운트다운이
    //       끝날 때까지 기다려야 한다).
    public void Pause()
    {
        if (!started || paused || resumeCountdownActive) return;

        if (musicSource != null)
        {
            musicSource.Stop();
        }
        paused = true;
    }

    // 기능: 일시정지를 풀고, DJMAX처럼 곡을 rewindSeconds만큼 되감은 지점에서
    //       countdownSeconds 동안 카운트다운(그동안 시간은 얼어있다)한 뒤
    //       그 지점부터 다시 재생한다.
    // 원리: 되감을 목표 시각(target) = 멈춘 시각 - rewindSeconds (0 아래로는
    //       내려가지 않는다 — 곡이 시작하기 전 구간(리드인)에서 멈췄다면 되감지
    //       않는다). Note.cs는 매 프레임 CurrentTime으로 위치를 다시 계산하므로
    //       CurrentTime만 뒤로 돌려도 화면의 노트들이 저절로 위로 되돌아간다;
    //       이미 판정되어 사라진 노트는 되살아나지 않고, 아직 살아있는 노트는
    //       위로 올라갔다가 다시 내려온다.
    //       카운트다운이 끝나는 순간(startDsp)에 clock이 target에서 정확히 다시
    //       흐르기 시작하도록 dspSongStartTime을 역산하고, 오디오도 같은 순간에
    //       target 위치에서 시작하도록 time을 지정한 PlayScheduled로 예약한다
    //       (target이 곡 시작 전이면 시작 시각만 그만큼 뒤로 미룬다).
    public void Resume(float rewindSeconds = 0f, float countdownSeconds = 0f, float rewindAnimSeconds = 0f)
    {
        if (!started || !paused) return;

        float frozen = CurrentTime;
        float rewind = Mathf.Clamp(rewindSeconds, 0f, Mathf.Max(0f, frozen));

        float target = frozen - rewind;

        // 시작 카운트다운(리드인의 앞부분) 도중에 멈췄다면 재개 카운트다운을 따로 하지 않는다 —
        // 시작 카운트다운이 멈춘 숫자에서 그대로 이어지므로, 여기서 또 세면 3-2-1이 두 번 나온다.
        // 이 구간은 musicPos가 음수라 오디오는 아래에서 미래 시각으로 예약되므로 준비 시간도 필요 없다.
        bool inStartCountdown = frozen + noteLeadTime < 0f;
        double startDsp = AudioSettings.dspTime + (inStartCountdown ? 0.0 : System.Math.Max(countdownSeconds, 0.1f));

        // 곡 안에서의 재생 위치(초) = CurrentTime에서 audioOffset을 뺀 값.
        double musicPos = target - audioOffset;
        dspSongStartTime = startDsp - musicPos;

        if (musicSource != null && musicSource.clip != null)
        {
            musicSource.Stop();
            if (musicPos >= musicSource.clip.length)
            {
                // 이미 끝난 위치 — 재생할 소리가 없다.
            }
            else if (musicPos >= 0)
            {
                musicSource.time = (float)musicPos;
                musicSource.PlayScheduled(startDsp);
            }
            else
            {
                musicSource.time = 0f;
                musicSource.PlayScheduled(dspSongStartTime);
            }
        }

        resumeFromTime = frozen;
        resumeTargetTime = target;
        resumeStartDsp = startDsp;
        resumeAnimStartDsp = AudioSettings.dspTime;
        resumeAnimSeconds = Mathf.Min(rewindAnimSeconds, countdownSeconds);
        resumeCountdownActive = !inStartCountdown;
        CurrentTime = frozen; // 연출이 있으면 멈춘 시각에서 출발해 target으로 되돌아간다.
        paused = false;
    }

    // 기능: 되감기 연출 중의 CurrentTime을 돌려준다 — 멈춘 시각에서 되감긴 시각(target)까지
    //       smoothstep(천천히 출발해 빨라졌다가 부드럽게 멈춤)으로 보간한다.
    // 원리: 노트 위치는 매 프레임 CurrentTime으로 다시 계산되므로, 시각을 뒤로
    //       부드럽게 흘려보내기만 해도 화면의 노트들이 위로 쓸려 올라가는 것처럼
    //       보인다. 이 구간에는 음악이 재생되지 않고(카운트다운 끝에서 시작),
    //       시각이 줄어들기만 하므로 노트가 잘못 Miss 처리되는 일도 없다.
    private float RewindAnimatedTime()
    {
        if (resumeAnimSeconds <= 0f) return resumeTargetTime;
        float p = Mathf.Clamp01((float)((AudioSettings.dspTime - resumeAnimStartDsp) / resumeAnimSeconds));
        float eased = p * p * (3f - 2f * p);
        return Mathf.Lerp(resumeFromTime, resumeTargetTime, eased);
    }

    // 기능: 매 프레임 CurrentTime(현재 곡 재생 위치, 초)을 갱신한다.
    // 원리: 현재 dspTime에서 곡이 시작하기로 예약된 dspTime을 빼면 "곡이 시작한
    //       뒤로 몇 초가 지났는지"가 그대로 나온다. Play()가 아직 호출되지
    //       않았다면(started == false) 아무 것도 하지 않아 CurrentTime이
    //       기본값(0)에 머무르고, NoteSpawner 등도 조용히 대기 상태를 유지한다.
    //       일시정지 중(paused)이나 재개 카운트다운 중에는 CurrentTime을 그
    //       자리에 얼려둔다 — 카운트다운이 끝나는 프레임부터 정상 계산으로 넘어간다.
    void Update()
    {
        if (!started || paused) return;

        if (resumeCountdownActive)
        {
            if (AudioSettings.dspTime < resumeStartDsp)
            {
                CurrentTime = RewindAnimatedTime();
                return;
            }
            resumeCountdownActive = false;
        }

        double elapsed = AudioSettings.dspTime - dspSongStartTime;
        CurrentTime = (float)elapsed + audioOffset;
    }
}
