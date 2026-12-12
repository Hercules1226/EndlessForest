using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// 숨겨진 재미 요소 모음. GameManager가 자동으로 붙여 줌 (씬 수정 불필요)
//   1) 게임 중 ↑↑↓↓←→←→ B A 입력 → 비밀 커맨드 배너 + 무지개 폭죽 (판마다 한 번, 능력치 변화 없음)
//   2) 캐릭터 선택 화면 제목을 7번 클릭 → 제목이 잠깐 바뀜, 14번 → 힌트, 21번 → 비밀 플랫포머 코스 (SecretCourse)
//   2-1) 캐릭터 선택 화면 아래 조작법 글자를 7번 클릭 → 비밀 큐브 러너 (SecretDash)
//   3) 특별한 날(새해, 만우절, 할로윈, 크리스마스)에 게임을 시작하면 인사 배너
//   ※ 사망 화면의 숫자·상황 이스터에그는 DeathMessages.Quip 참고
public class EasterEggs : MonoBehaviour
{
    static readonly Key[] Konami =
    {
        Key.UpArrow, Key.UpArrow, Key.DownArrow, Key.DownArrow,
        Key.LeftArrow, Key.RightArrow, Key.LeftArrow, Key.RightArrow,
        Key.B, Key.A,
    };

    static readonly string[] TitleJokes =
    {
        "숲속 엔드리스 서바이벌\n<size=40>(진짜로 끝이 없어요)</size>",
        "숲속 엔드리스 서바이벌\n<size=40>제목 그만 눌러요, 간지러워요</size>",
        "숲속 엔드리스 서바이벌\n<size=40>제작진: 다람쥐 3마리</size>",
    };

    GameManager gm;
    int konamiIndex;
    bool konamiUsedThisRun;

    Text selectTitle;
    string selectTitleOriginal;
    int titleClicks;
    float titleClickTimer;

    SecretCourse secretCourse;
    SecretDash secretDash;
    int controlsClicks;
    float controlsClickTimer;

    void Awake()
    {
        gm = GetComponent<GameManager>();
        secretCourse = GetComponent<SecretCourse>();
        if (secretCourse == null) secretCourse = gameObject.AddComponent<SecretCourse>();
        secretDash = GetComponent<SecretDash>();
        if (secretDash == null) secretDash = gameObject.AddComponent<SecretDash>();
    }

    void Start()
    {
        HookSelectTitle();
        HookControls();
    }

    // GameManager.StartGame에서 호출
    public void OnRunStarted()
    {
        konamiIndex = 0;
        konamiUsedThisRun = false;
        StopAllCoroutines();
        if (selectTitle != null) selectTitle.text = selectTitleOriginal;
        titleClicks = 0;

        string greeting = HolidayGreeting(DateTime.Now);
        if (greeting != null) StartCoroutine(ShowLater(greeting, 3f, 3f));
    }

    void Update()
    {
        if (titleClickTimer > 0f && (titleClickTimer -= Time.unscaledDeltaTime) <= 0f) titleClicks = 0;
        if (controlsClickTimer > 0f && (controlsClickTimer -= Time.unscaledDeltaTime) <= 0f) controlsClicks = 0;
        CheckKonami();
    }

    // ---------- 1) 코나미 커맨드 ----------
    void CheckKonami()
    {
        var kb = Keyboard.current;
        if (kb == null || !kb.anyKey.wasPressedThisFrame) return;
        if (gm == null || gm.State != GameState.Playing || konamiUsedThisRun) { konamiIndex = 0; return; }

        if (kb[Konami[konamiIndex]].wasPressedThisFrame)
        {
            konamiIndex++;
            if (konamiIndex < Konami.Length) return;
            konamiIndex = 0;
            konamiUsedThisRun = true;
            StartCoroutine(KonamiCelebration());
        }
        else
        {
            // 틀렸으면 처음부터 (방금 누른 키가 첫 키면 1칸 진행한 것으로 봄)
            konamiIndex = kb[Konami[0]].wasPressedThisFrame ? 1 : 0;
        }
    }

    IEnumerator KonamiCelebration()
    {
        gm.ui.ShowBanner("<color=#FFD640>↑↑↓↓←→←→BA</color>\n비밀 커맨드 발견! ...근데 숲에는 치트가 안 통해요", 3f);
        // 플레이어 주변에 무지개색 폭죽
        for (int i = 0; i < 14; i++)
        {
            var player = PlayerController.Instance;
            if (player == null || gm.State == GameState.GameOver) yield break;
            float angle = i * 0.9f;
            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (1.2f + i * 0.15f);
            Color c = Color.HSVToRGB(i / 14f, 0.7f, 1f);
            HitEffect.Spawn(player.transform.position + offset, 0.8f, c);
            yield return new WaitForSeconds(0.08f);
        }
    }

    // ---------- 2) 제목 7번 / 14번 / 21번 클릭 ----------
    void HookSelectTitle()
    {
        if (gm == null || gm.ui == null || gm.ui.selectPanel == null) return;
        Transform t = gm.ui.selectPanel.transform.Find("Title");
        if (t == null || !t.TryGetComponent(out selectTitle)) return;
        selectTitleOriginal = selectTitle.text;
        selectTitle.raycastTarget = true;

        var trigger = t.gameObject.AddComponent<EventTrigger>();
        var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        entry.callback.AddListener(_ => OnTitleClicked());
        trigger.triggers.Add(entry);
    }

    void OnTitleClicked()
    {
        titleClicks++;
        titleClickTimer = 1.5f;   // 1.5초 안에 이어서 눌러야 함
        if (titleClicks == 7)
        {
            StopAllCoroutines();
            StartCoroutine(TitleJoke(TitleJokes[UnityEngine.Random.Range(0, TitleJokes.Length)]));
        }
        else if (titleClicks == 14)
        {
            StopAllCoroutines();
            StartCoroutine(TitleJoke("숲속 엔드리스 서바이벌\n<size=40>...계속 누르면 뭔가 열릴지도?</size>"));
        }
        else if (titleClicks >= 21)
        {
            titleClicks = 0;
            StopAllCoroutines();
            selectTitle.text = selectTitleOriginal;
            if (!secretDash.IsActive) secretCourse.Enter();
        }
    }

    // ---------- 2-1) 조작법 글자 7번 클릭 → 비밀 큐브 러너 ----------
    void HookControls()
    {
        if (gm == null || gm.ui == null || gm.ui.selectPanel == null) return;
        Transform t = gm.ui.selectPanel.transform.Find("Controls");
        if (t == null || !t.TryGetComponent(out Text controls)) return;
        controls.raycastTarget = true;

        var trigger = t.gameObject.AddComponent<EventTrigger>();
        var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        entry.callback.AddListener(_ => OnControlsClicked());
        trigger.triggers.Add(entry);
    }

    void OnControlsClicked()
    {
        controlsClicks++;
        controlsClickTimer = 1.5f;   // 1.5초 안에 이어서 눌러야 함
        if (controlsClicks < 7) return;
        controlsClicks = 0;
        if (!secretCourse.IsActive) secretDash.Enter();
    }

    IEnumerator TitleJoke(string joke)
    {
        selectTitle.text = joke;
        yield return new WaitForSecondsRealtime(2.5f);
        selectTitle.text = selectTitleOriginal;
    }

    // ---------- 3) 특별한 날 인사 ----------
    static string HolidayGreeting(DateTime d)
    {
        if (d.Month == 1 && d.Day == 1) return "새해 복 많이 받으세요! 올해도 숲은 끝이 없어요";
        if (d.Month == 4 && d.Day == 1) return "오늘은 몬스터가 전부 착해요! ...라는 건 거짓말";
        if (d.Month == 10 && d.Day == 31) return "<color=#FF9A3C>해피 할로윈!</color> 해골들이 오늘따라 신났네요";
        if (d.Month == 12 && (d.Day == 24 || d.Day == 25)) return "<color=#FF6A50>메리</color> <color=#7FD67F>크리스마스!</color> 산타도 이 숲은 피해 간대요";
        return null;
    }

    IEnumerator ShowLater(string text, float delay, float duration)
    {
        yield return new WaitForSeconds(delay);
        if (gm.State == GameState.Playing) gm.ui.ShowBanner(text, duration);
    }
}
