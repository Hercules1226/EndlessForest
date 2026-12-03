using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 일시정지 메뉴
// - 게임 중 Esc / P 키 또는 HUD 오른쪽 위 [일시정지] 버튼으로 열고 닫음
// - 계속하기 / 다시 시작 / 캐릭터 선택
// UI는 실행 시 코드로 만든다 (씬에 따로 배치할 필요 없음)
public class PauseMenuUI : MonoBehaviour
{
    public UIManager ui;

    Font font;
    GameObject root;
    Text levelText;

    void Awake()
    {
        if (ui == null) ui = GetComponent<UIManager>();
        font = ui.resultText.font;
        Build();
        BuildHudButton();
        root.SetActive(false);
    }

    void Start()
    {
        GameManager.Instance.OnPauseChanged += OnPauseChanged;
    }

    void OnDestroy()
    {
        if (GameManager.Instance != null) GameManager.Instance.OnPauseChanged -= OnPauseChanged;
    }

    void OnPauseChanged(bool paused)
    {
        root.SetActive(paused);
        // 눌렀던 버튼이 선택된 채로 남으면 Space/Enter로 다시 눌리므로 선택 해제
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        if (!paused) return;
        root.transform.SetAsLastSibling();

        var wm = WaveManager.Instance;
        string level = wm != null && wm.CustomLevel != null ? "레벨: " + UiKit.Clean(wm.CustomLevel.name, 20) : "기본 모드";
        levelText.text = level + "   ·   웨이브 " + (wm != null ? wm.Wave : 0) + "   ·   처치 " + GameManager.Instance.Kills;
    }

    void Build()
    {
        root = UiKit.Group("PauseOverlay", transform).gameObject;
        UiKit.Stretch((RectTransform)root.transform);

        Image backdrop = UiKit.Image("Backdrop", root.transform, new Color(0f, 0f, 0f, 0.6f));
        UiKit.Stretch(backdrop.rectTransform);   // 뒤의 HUD 버튼이 눌리지 않도록 막아 줌

        RectTransform card = UiKit.Image("Card", root.transform, UiKit.CardColor).rectTransform;
        card.sizeDelta = new Vector2(620f, 620f);

        Text title = UiKit.Text("Title", card, font, "일시정지", 60, UiKit.TitleColor, TextAnchor.MiddleCenter);
        UiKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(560f, 80f));

        levelText = UiKit.Text("Info", card, font, "", 26, UiKit.SubColor, TextAnchor.MiddleCenter);
        UiKit.Place(levelText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -130f), new Vector2(560f, 36f));

        Button resume = UiKit.Button("ResumeButton", card, font, "계속하기", UiKit.GoldColor, () => GameManager.Instance.Resume(), 36);
        UiKit.Place((RectTransform)resume.transform, new Vector2(0.5f, 1f), new Vector2(0f, -240f), new Vector2(400f, 90f));

        Button retry = UiKit.Button("RetryButton", card, font, "다시 시작", UiKit.GreenColor, () => GameManager.Instance.Retry());
        UiKit.Place((RectTransform)retry.transform, new Vector2(0.5f, 1f), new Vector2(0f, -350f), new Vector2(400f, 80f));

        Button select = UiKit.Button("SelectButton", card, font, "캐릭터 선택으로", UiKit.NeutralColor, () => GameManager.Instance.BackToSelect());
        UiKit.Place((RectTransform)select.transform, new Vector2(0.5f, 1f), new Vector2(0f, -450f), new Vector2(400f, 80f));

        Text hint = UiKit.Text("Hint", card, font, "Esc / P 키로 계속하기", 24, UiKit.SubColor, TextAnchor.MiddleCenter);
        UiKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 45f), new Vector2(560f, 30f));
    }

    // HUD 오른쪽 위 (처치·시간 표시 아래)
    void BuildHudButton()
    {
        Button b = UiKit.Button("PauseButton", ui.hudPanel.transform, font, "일시정지  <size=20><color=#FFC85C>[Esc]</color></size>",
                                new Color(0f, 0f, 0f, 0.35f), () => GameManager.Instance.Pause(), 28);
        Text label = UiKit.LabelOf(b);
        label.color = Color.white;
        var outline = label.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.5f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        UiKit.Place((RectTransform)b.transform, new Vector2(1f, 1f), new Vector2(-150f, -185f), new Vector2(220f, 60f));
    }
}
