using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 명예의 전당(랭킹) 화면
// - 게임 오버: 결과 카드 오른쪽에 TOP 10 + 이름 입력/등록
// - 캐릭터 선택: 우측 상단 [랭킹 보기] 버튼으로 TOP 10 열람
// UI는 기존 화면 스타일에 맞춰 실행 시 코드로 만든다 (씬에 따로 배치할 필요 없음)
public class LeaderboardUI : MonoBehaviour
{
    public UIManager ui;
    public FirebaseLeaderboard leaderboard;
    [Tooltip("이름 최대 글자 수")] public int nameMaxLength = 10;

    static readonly Color CardColor = new Color(1f, 0.973f, 0.91f);
    static readonly Color TitleColor = new Color(0.227f, 0.2f, 0.149f);
    static readonly Color SubColor = new Color(0.478f, 0.439f, 0.361f);
    static readonly Color GoldColor = new Color(1f, 0.784f, 0.361f);
    static readonly Color GreenColor = new Color(0.788f, 0.91f, 0.706f);
    static readonly Color MyRowColor = new Color(1f, 0.784f, 0.361f, 0.35f);
    static readonly Color[] MedalColors =
    {
        new Color(0.85f, 0.62f, 0.05f), new Color(0.55f, 0.57f, 0.6f), new Color(0.72f, 0.45f, 0.2f)
    };

    const int RowCount = 10;
    const float CardWidth = 720f, CardHeight = 860f, RowHeight = 48f, RowsTop = -170f;
    static readonly float[] ColX = { 20f, 100f, 390f, 490f, 590f };
    static readonly float[] ColW = { 70f, 280f, 100f, 100f, 110f };

    Font font;
    GameObject root, backdrop, submitGroup, closeButton;
    RectTransform card;
    Text statusText, messageText, submitLabel;
    InputField nameInput;
    Button submitButton;
    readonly List<Row> rows = new List<Row>();

    LeaderboardEntry pending;  // 이번 판 기록 (등록 대기)
    bool submitted;
    int requestId;             // 화면이 바뀐 뒤 늦게 온 응답은 무시하기 위한 번호

    class Row { public GameObject go; public Image bg; public Text[] cells; }

    void Awake()
    {
        if (ui == null) ui = GetComponent<UIManager>();
        if (leaderboard == null) leaderboard = FindFirstObjectByType<FirebaseLeaderboard>();
        font = ui.resultText.font;

        // 게임 오버 결과 카드를 왼쪽으로 옮겨 오른쪽에 랭킹 카드 자리를 만든다
        var resultCard = ui.gameOverPanel.transform.Find("Card") as RectTransform;
        if (resultCard != null) resultCard.anchoredPosition = new Vector2(-430f, resultCard.anchoredPosition.y);

        Build();
        BuildOpenButton();
        Hide();
    }

    // ---------- 외부에서 호출 ----------

    public void ShowResult(string heroName, int wave, int kills, float seconds)
    {
        pending = new LeaderboardEntry
        {
            name = FirebaseLeaderboard.SavedName,
            hero = heroName,
            wave = wave,
            kills = kills,
            time = Mathf.Round(seconds * 10f) / 10f,
            score = LeaderboardEntry.MakeScore(wave, kills),
        };
        submitted = false;

        Open(resultMode: true);
        nameInput.text = pending.name;

        // 커스텀 레벨은 난이도가 제각각이라 기본 모드 랭킹에 넣지 않음 (랭킹은 보여 줌)
        if (WaveManager.Instance != null && WaveManager.Instance.CustomLevel != null)
        {
            submitted = true;
            SetSubmitState(interactable: false, label: "등록 불가");
            SetMessage("커스텀 레벨 기록은 랭킹에 등록되지 않아요", SubColor);
            Refresh();
            return;
        }

        SetSubmitState(interactable: true, label: "등록");
        SetMessage(string.IsNullOrEmpty(pending.name) ? "이름을 입력하고 기록을 등록하세요" : "", SubColor);
        Refresh();

        // 전에 쓰던 이름이 있으면 바로 자동 등록
        if (!string.IsNullOrEmpty(pending.name)) Submit();
    }

    public void ShowBrowse()
    {
        pending = null;
        Open(resultMode: false);
        Refresh();
    }

    public void Hide()
    {
        requestId++;
        root.SetActive(false);
    }

    // ---------- 동작 ----------

    void Open(bool resultMode)
    {
        requestId++;
        root.SetActive(true);
        root.transform.SetAsLastSibling();
        backdrop.SetActive(!resultMode);
        submitGroup.SetActive(resultMode);
        closeButton.SetActive(!resultMode);
        messageText.gameObject.SetActive(resultMode);
        card.anchoredPosition = resultMode ? new Vector2(430f, 0f) : Vector2.zero;
    }

    void Refresh()
    {
        int id = requestId;
        foreach (var r in rows) r.go.SetActive(false);
        statusText.gameObject.SetActive(true);

        if (leaderboard == null || !leaderboard.IsConfigured)
        {
            statusText.text = "Firebase 주소가 설정되지 않았어요\n(FirebaseLeaderboard > Database Url)";
            return;
        }
        statusText.text = "랭킹을 불러오는 중...";
        leaderboard.FetchTop((list, error) =>
        {
            if (id != requestId) return;
            if (error != null) { statusText.text = error; return; }
            FillRows(list);
        });
    }

    void FillRows(List<LeaderboardEntry> list)
    {
        statusText.gameObject.SetActive(list.Count == 0);
        statusText.text = "아직 등록된 기록이 없어요.\n첫 번째 주인공이 되어 보세요!";
        string me = FirebaseLeaderboard.PlayerId;

        for (int i = 0; i < rows.Count; i++)
        {
            Row row = rows[i];
            bool has = i < list.Count;
            row.go.SetActive(has);
            if (!has) continue;

            LeaderboardEntry e = list[i];
            row.bg.color = e.playerId == me ? MyRowColor : new Color(0f, 0f, 0f, i % 2 == 0 ? 0.04f : 0f);
            row.cells[0].text = (i + 1).ToString();
            row.cells[0].color = i < MedalColors.Length ? MedalColors[i] : TitleColor;
            string name = CleanName(e.name);   // 다른 사람이 보낸 이름에 태그가 섞여 있어도 안전하게
            string hero = CleanName(e.hero);
            row.cells[1].text = hero.Length == 0 ? name : name + " <size=20><color=#7A705C>" + hero + "</color></size>";
            row.cells[2].text = e.wave.ToString();
            row.cells[3].text = e.kills.ToString();
            row.cells[4].text = FormatTime(e.time);
        }
    }

    void Submit()
    {
        if (pending == null || submitted) return;

        string name = CleanName(nameInput.text);
        if (name.Length == 0) { SetMessage("이름을 입력해 주세요", new Color(0.8f, 0.25f, 0.2f)); return; }
        if (leaderboard == null || !leaderboard.IsConfigured) { SetMessage("Firebase 주소가 설정되지 않았어요", new Color(0.8f, 0.25f, 0.2f)); return; }

        FirebaseLeaderboard.SavedName = name;
        nameInput.text = name;
        pending.name = name;
        SetSubmitState(interactable: false, label: "등록 중...");
        SetMessage("기록을 보내는 중...", SubColor);

        int id = requestId;
        leaderboard.Submit(pending, (result, previous, error) =>
        {
            if (id != requestId) return;
            switch (result)
            {
                case FirebaseLeaderboard.SubmitResult.NewBest:
                    submitted = true;
                    SetSubmitState(interactable: false, label: "등록 완료");
                    SetMessage(previous == null ? "첫 기록이 등록되었어요!" : "개인 최고기록 갱신! (이전: 웨이브 " + previous.wave + ")", new Color(0.2f, 0.55f, 0.2f));
                    Refresh();
                    break;
                case FirebaseLeaderboard.SubmitResult.NotBetter:
                    submitted = true;
                    SetSubmitState(interactable: false, label: "등록 안 됨");
                    SetMessage("개인 최고기록(웨이브 " + previous.wave + ", 처치 " + previous.kills + ")을 넘지 못했어요", SubColor);
                    break;
                default:
                    SetSubmitState(interactable: true, label: "다시 시도");
                    SetMessage(error, new Color(0.8f, 0.25f, 0.2f));
                    break;
            }
        });
    }

    string CleanName(string raw)
    {
        string s = (raw ?? "").Trim().Replace("<", "").Replace(">", "");
        return s.Length > nameMaxLength ? s.Substring(0, nameMaxLength) : s;
    }

    void SetSubmitState(bool interactable, string label)
    {
        submitButton.interactable = interactable;
        nameInput.interactable = interactable;
        submitLabel.text = label;
    }

    void SetMessage(string text, Color color)
    {
        messageText.text = text;
        messageText.color = color;
    }

    static string FormatTime(float seconds)
    {
        int s = Mathf.FloorToInt(seconds);
        return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
    }

    // ---------- UI 만들기 ----------

    void Build()
    {
        root = new GameObject("LeaderboardOverlay", typeof(RectTransform));
        RectTransform rootRt = (RectTransform)root.transform;
        rootRt.SetParent(transform, false);
        Stretch(rootRt);

        backdrop = MakeImage("Backdrop", rootRt, new Color(0f, 0f, 0f, 0.6f)).gameObject;
        Stretch((RectTransform)backdrop.transform);

        card = MakeImage("Card", rootRt, CardColor).rectTransform;
        card.sizeDelta = new Vector2(CardWidth, CardHeight);

        Text title = MakeText("Title", card, "명예의 전당", 56, TitleColor, TextAnchor.MiddleCenter);
        Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -55f), new Vector2(CardWidth - 40f, 80f));

        Text sub = MakeText("Subtitle", card, "웨이브 → 처치 수 순 · TOP " + RowCount, 24, SubColor, TextAnchor.MiddleCenter);
        Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -100f), new Vector2(CardWidth - 40f, 30f));

        string[] headers = { "순위", "이름", "웨이브", "처치", "시간" };
        for (int c = 0; c < headers.Length; c++)
        {
            Text h = MakeText("Header" + c, card, headers[c], 24, SubColor, c == 1 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
            Place(h.rectTransform, new Vector2(0f, 1f), new Vector2(ColX[c] + ColW[c] / 2f, -140f), new Vector2(ColW[c], 36f));
        }

        const float rowInset = 15f; // 줄 배경을 카드 양옆에서 띄운 거리
        for (int i = 0; i < RowCount; i++)
        {
            float centerY = RowsTop - i * RowHeight - RowHeight / 2f;
            var row = new Row { cells = new Text[ColX.Length] };
            row.bg = MakeImage("Row" + (i + 1), card, Color.clear);
            row.go = row.bg.gameObject;
            Place(row.bg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, centerY), new Vector2(CardWidth - rowInset * 2f, RowHeight - 4f));
            for (int c = 0; c < ColX.Length; c++)
            {
                Text t = MakeText("Cell" + c, row.bg.transform, "", c == 0 ? 30 : 28, TitleColor, c == 1 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
                Place(t.rectTransform, new Vector2(0f, 0.5f), new Vector2(ColX[c] - rowInset + ColW[c] / 2f, 0f), new Vector2(ColW[c], RowHeight));
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                if (c == 0) t.fontStyle = FontStyle.Bold;
                row.cells[c] = t;
            }
            rows.Add(row);
        }

        statusText = MakeText("Status", card, "", 28, SubColor, TextAnchor.MiddleCenter);
        Place(statusText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, RowsTop - RowHeight * RowCount / 2f), new Vector2(CardWidth - 60f, 200f));

        // 이름 입력 + 등록 (게임 오버 때만)
        submitGroup = new GameObject("SubmitGroup", typeof(RectTransform));
        RectTransform groupRt = (RectTransform)submitGroup.transform;
        groupRt.SetParent(card, false);
        Place(groupRt, new Vector2(0.5f, 0f), new Vector2(0f, 125f), new Vector2(CardWidth - 60f, 72f));

        nameInput = MakeInput(groupRt);
        Place((RectTransform)nameInput.transform, new Vector2(0f, 0.5f), new Vector2(210f, 0f), new Vector2(420f, 72f));
        nameInput.onEndEdit.AddListener(_ => { if (Input_SubmitPressed()) Submit(); });

        submitButton = MakeButton("SubmitButton", groupRt, "등록", GoldColor, out submitLabel);
        Place((RectTransform)submitButton.transform, new Vector2(1f, 0.5f), new Vector2(-110f, 0f), new Vector2(220f, 72f));
        submitButton.onClick.AddListener(Submit);

        messageText = MakeText("Message", card, "", 26, SubColor, TextAnchor.MiddleCenter);
        Place(messageText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 50f), new Vector2(CardWidth - 40f, 50f));

        // 닫기 (캐릭터 선택 화면에서 열었을 때만)
        Button close = MakeButton("CloseButton", card, "닫기", GreenColor, out _);
        Place((RectTransform)close.transform, new Vector2(0.5f, 0f), new Vector2(0f, 90f), new Vector2(320f, 86f));
        close.onClick.AddListener(Hide);
        closeButton = close.gameObject;
    }

    void BuildOpenButton()
    {
        Button open = MakeButton("RankingButton", (RectTransform)ui.selectPanel.transform, "랭킹 보기", GoldColor, out _);
        Place((RectTransform)open.transform, new Vector2(1f, 1f), new Vector2(-180f, -70f), new Vector2(280f, 80f));
        open.onClick.AddListener(ShowBrowse);
    }

    // Enter로 입력을 끝냈을 때만 등록 (다른 곳 클릭해서 포커스가 빠진 경우는 제외)
    static bool Input_SubmitPressed()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        return kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    Image MakeImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    Text MakeText(string name, Transform parent, string text, int size, Color color, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.supportRichText = true;
        t.raycastTarget = false;
        return t;
    }

    Button MakeButton(string name, Transform parent, string label, Color color, out Text labelText)
    {
        Image img = MakeImage(name, parent, color);
        var button = img.gameObject.AddComponent<Button>();
        button.targetGraphic = img;
        labelText = MakeText("Label", img.transform, label, 32, new Color(0.227f, 0.165f, 0.071f), TextAnchor.MiddleCenter);
        Stretch(labelText.rectTransform);
        return button;
    }

    InputField MakeInput(Transform parent)
    {
        Image bg = MakeImage("NameInput", parent, Color.white);
        var outline = bg.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.478f, 0.439f, 0.361f, 0.6f);
        outline.effectDistance = new Vector2(2f, -2f);

        Text placeholder = MakeText("Placeholder", bg.transform, "이름 (최대 " + nameMaxLength + "자)", 30, new Color(0.6f, 0.57f, 0.5f), TextAnchor.MiddleLeft);
        placeholder.fontStyle = FontStyle.Italic;
        Text text = MakeText("Text", bg.transform, "", 30, TitleColor, TextAnchor.MiddleLeft);
        text.supportRichText = false;
        foreach (var t in new[] { placeholder, text })
        {
            Stretch(t.rectTransform);
            t.rectTransform.offsetMin = new Vector2(18f, 0f);
            t.rectTransform.offsetMax = new Vector2(-18f, 0f);
        }

        var input = bg.gameObject.AddComponent<InputField>();
        input.targetGraphic = bg;
        input.textComponent = text;
        input.placeholder = placeholder;
        input.characterLimit = nameMaxLength;
        input.lineType = InputField.LineType.SingleLine;
        return input;
    }
}
