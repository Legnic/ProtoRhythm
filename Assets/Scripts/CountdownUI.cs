using UnityEngine;
using TMPro;

// ============================================================
// CountdownUI.cs
//   재생 시작 전 리드인(lead-in) 동안, 그리고 일시정지 후 재개할 때의
//   카운트다운을 화면 가운데에 큰 숫자로 보여준다.
//
//   [시작 카운트다운]
//   새로운 타이머를 따로 만들지 않고 RhythmClock.CurrentTime을
//   그대로 읽는다. 다만 리드인 전체(음수 CurrentTime 구간)를 그대로
//   카운트다운으로 보여주면 안 된다 — 리드인은 "카운트다운" 구간과
//   그 뒤에 이어지는 "노트가 실제로 떨어지는"(noteLeadTime) 구간,
//   두 개로 나뉘어 있다(SongLoader.Load 참고). 그래서 CurrentTime에
//   noteLeadTime을 더해 "카운트다운 구간 기준 남은 시간"으로 바꾼 뒤
//   그 값을 뒤집어 올림한다. 이렇게 하면 카운트다운 숫자는 정확히
//   카운트다운 구간 동안만 보이고, 그 구간이 끝나는 순간(=노트가
//   spawnY에서 나타나 떨어지기 시작하는 순간) 정확히 사라진다.
//
//   [재개 카운트다운]
//   RhythmClock.Resume이 되감은 지점에서 정지해 있는 동안은 CurrentTime이
//   얼어있어 위 계산을 쓸 수 없다. 대신 RhythmClock.ResumeCountdownRemaining
//   (재개 카운트다운이 끝나기까지 남은 시간)을 그대로 올림해서 3-2-1로
//   보여준다. 재개 카운트다운이 우선하고, 끝나면 평소 로직으로 돌아간다.
// ============================================================
public class CountdownUI : MonoBehaviour
{
    public RhythmClock clock;
    public TMP_Text countdownText;

    void Update()
    {
        if (clock == null || countdownText == null) return;

        float resumeRemaining = clock.ResumeCountdownRemaining;
        if (clock.IsResuming && resumeRemaining > 0f)
        {
            countdownText.gameObject.SetActive(true);
            countdownText.text = Mathf.CeilToInt(resumeRemaining).ToString();
            return;
        }

        float countdownRemaining = -(clock.CurrentTime + clock.noteLeadTime);

        if (clock.IsActive && countdownRemaining > 0f)
        {
            countdownText.gameObject.SetActive(true);
            countdownText.text = Mathf.CeilToInt(countdownRemaining).ToString();
        }
        else
        {
            countdownText.gameObject.SetActive(false);
        }
    }
}
