using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// 레벨 에디터
// - 캐릭터 선택 화면 왼쪽 위 [레벨 에디터] 버튼으로 열기
// - 난이도(쉬움/보통/어려움/지옥)를 고르고, 웨이브를 추가/복제/삭제하고, 웨이브마다 어떤 몬스터가 몇 마리 나올지 정함
// - [Firebase에 저장] / [불러오기]로 /levels/{레벨 이름}에 저장·조회
// - [이 레벨로 플레이]를 누르면 다음 판부터 그 레벨로 진행 (선택 화면의 [기본으로]로 되돌림)
// UI는 실행 시 코드로 만든다 (씬에 따로 배치할 필요 없음)
public class LevelEditorUI : MonoBehaviour
{
    public UIManager ui;

    const float CardWidth = 1200f, CardHeight = 940f;
    const float RowsTop = -410f, RowsArea = 340f;
    const int ListPageSize = 8;

    class EnemyRow { public EnemyData data; public InputField input; }

    Font font;
    GameObject root, listPanel, resetLevelButton;
    RectTransform card;
    InputField nameInput;
    Text waveText, difficultyText, statusText, currentLevelText, listStatus, listPageText;
    Button prevWave, nextWave, deleteWave, addWave, duplicateWave, saveButton, listPrev, listNext;
    readonly List<EnemyRow> enemyRows = new List<EnemyRow>();
    readonly List<Button> listButtons = new List<Button>();
    readonly List<Button> difficultyButtons = new List<Button>();

    LevelData editing;
    int waveIndex;
    List<string> levelNames;
    int listPage;
    int requestId;   // 화면이 바뀐 뒤 늦게 온 응답은 무시하기 위한 번호

    WaveManager Waves => WaveManager.Instance;

    void Start()
    {
        if (ui == null) ui = GetComponent<UIManager>();
        font = ui.resultText.font;
        Build();
        BuildSelectScreenControls();
        Waves.OnLevelChanged += _ => UpdateCurrentLevelLabel();
        UpdateCurrentLevelLabel();
        root.SetActive(false);
    }

    void Update()
    {
        if (root == null || !root.activeSelf) return;
        var kb = Keyboard.current;
        if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;
        if (listPanel.activeSelf) CloseList();
        else Close();
    }

    // ---------- 열기 / 닫기 ----------

    public void Open()
    {
        requestId++;
        // 지금 플레이 중인 커스텀 레벨이 있으면 그걸, 아니면 마지막으로 편집하던 것을 이어서
        if (Waves.CustomLevel != null) editing = Waves.CustomLevel.Clone();
        else if (editing == null) editing = MakeNewLevel();
        waveIndex = Mathf.Clamp(waveIndex, 0, editing.waves.Count - 1);

        root.SetActive(true);
        root.transform.SetAsLastSibling();
        listPanel.SetActive(false);
        SetBusy(false);
        SetStatus("웨이브마다 나올 몬스터 수를 정하세요. 0마리인 몬스터는 나오지 않아요", UiKit.SubColor);
        RefreshAll();
    }

    public void Close()
    {
        requestId++;
        root.SetActive(false);
    }

    LevelData MakeNewLevel()
    {
        var level = new LevelData { name = "" };
        var first = new WaveDef();
        if (Waves.enemyTypes.Count > 0) first.SetCount(Waves.enemyTypes[0].name, Waves.baseCount);
        level.waves.Add(first);
        return level;
    }

    // ---------- 편집 ----------

    WaveDef CurrentWave => editing.waves[waveIndex];

    void GoWave(int delta)
    {
        waveIndex = Mathf.Clamp(waveIndex + delta, 0, editing.waves.Count - 1);
        RefreshAll();
    }

    void AddWave()
    {
        if (editing.waves.Count >= LevelData.MaxWaves) { SetStatus("웨이브는 최대 " + LevelData.MaxWaves + "개까지예요", UiKit.ErrorText); return; }
        editing.waves.Insert(waveIndex + 1, new WaveDef());
        waveIndex++;
        RefreshAll();
    }

    void DuplicateWave()
    {
        if (editing.waves.Count >= LevelData.MaxWaves) { SetStatus("웨이브는 최대 " + LevelData.MaxWaves + "개까지예요", UiKit.ErrorText); return; }
        var copy = JsonUtility.FromJson<WaveDef>(JsonUtility.ToJson(CurrentWave));
        editing.waves.Insert(waveIndex + 1, copy);
        waveIndex++;
        RefreshAll();
    }

    void DeleteWave()
    {
        if (editing.waves.Count <= 1) { SetStatus("웨이브가 최소 1개는 있어야 해요", UiKit.ErrorText); return; }
        editing.waves.RemoveAt(waveIndex);
        waveIndex = Mathf.Min(waveIndex, editing.waves.Count - 1);
        RefreshAll();
    }

    void ChangeCount(EnemyData data, int delta) => SetCount(data, CurrentWave.CountOf(data.name) + delta);

    void SetCount(EnemyData data, int count)
    {
        CurrentWave.SetCount(data.name, Mathf.Clamp(count, 0, LevelData.MaxPerType));
        RefreshAll();
    }

    void SetDifficulty(int d)
    {
        editing.difficulty = LevelDifficulty.Clamp(d);
        RefreshAll();
    }

    void NewLevel()
    {
        editing = MakeNewLevel();
        waveIndex = 0;
        SetStatus("새 레벨을 만들었어요", UiKit.SubColor);
        RefreshAll();
    }

    void ReadName() => editing.name = LevelStore.ToKey(nameInput.text);

    // ---------- 저장 / 플레이 ----------

    void Save()
    {
        ReadName();
        string problem = editing.Validate();
        if (problem != null) { SetStatus(problem, UiKit.ErrorText); return; }
        if (!LevelStore.IsConfigured) { SetStatus("Firebase 주소가 설정되지 않았어요 (FirebaseLeaderboard > Database Url)", UiKit.ErrorText); return; }

        int id = ++requestId;
        SetBusy(true);
        SetStatus("Firebase에 저장하는 중...", UiKit.SubColor);
        LevelData toSave = editing.Clone();
        StartCoroutine(LevelStore.Save(toSave, error =>
        {
            if (id != requestId) return;
            SetBusy(false);
            if (error != null) { SetStatus(error, UiKit.ErrorText); return; }
            editing.authorId = toSave.authorId;
            editing.updatedAt = toSave.updatedAt;
            // 지금 고른 레벨을 저장했으면 플레이할 레벨에도 반영
            if (Waves.CustomLevel != null && Waves.CustomLevel.name == editing.name) Waves.SetCustomLevel(editing);
            SetStatus("'" + UiKit.Clean(editing.name, LevelData.MaxNameLength) + "' 저장 완료! (" + LevelDifficulty.NameOf(editing.difficulty) + " · 웨이브 " + editing.waves.Count + "개)", UiKit.OkText);
        }));
    }

    void PlayThis()
    {
        ReadName();
        if (string.IsNullOrWhiteSpace(editing.name)) editing.name = "이름 없는 레벨";
        string problem = editing.Validate();
        if (problem != null) { SetStatus(problem, UiKit.ErrorText); RefreshAll(); return; }
        Waves.SetCustomLevel(editing);
        Close();
    }

    // ---------- 불러오기 목록 ----------

    void OpenList()
    {
        if (!LevelStore.IsConfigured) { SetStatus("Firebase 주소가 설정되지 않았어요 (FirebaseLeaderboard > Database Url)", UiKit.ErrorText); return; }
        ReadName();
        listPanel.SetActive(true);
        listPanel.transform.SetAsLastSibling();
        levelNames = null;
        listPage = 0;
        RefreshList("레벨 목록을 불러오는 중...");

        int id = ++requestId;
        StartCoroutine(LevelStore.List((names, error) =>
        {
            if (id != requestId) return;
            if (error != null) { RefreshList(error); return; }
            levelNames = names;
            RefreshList(names.Count == 0 ? "아직 저장된 레벨이 없어요" : null);
        }));
    }

    void CloseList()
    {
        requestId++;
        listPanel.SetActive(false);
        SetBusy(false);
    }

    void RefreshList(string message)
    {
        listStatus.gameObject.SetActive(message != null);
        listStatus.text = message ?? "";

        int count = levelNames?.Count ?? 0;
        int pages = Mathf.Max(1, Mathf.CeilToInt(count / (float)ListPageSize));
        listPage = Mathf.Clamp(listPage, 0, pages - 1);
        for (int i = 0; i < listButtons.Count; i++)
        {
            int index = listPage * ListPageSize + i;
            bool has = message == null && index < count;
            listButtons[i].gameObject.SetActive(has);
            if (has) UiKit.LabelOf(listButtons[i]).text = UiKit.Clean(levelNames[index], LevelData.MaxNameLength);
        }
        listPageText.text = count > 0 ? (listPage + 1) + " / " + pages : "";
        listPrev.interactable = listPage > 0;
        listNext.interactable = listPage < pages - 1;
    }

    void LoadAt(int slot)
    {
        int index = listPage * ListPageSize + slot;
        if (levelNames == null || index >= levelNames.Count) return;
        string key = levelNames[index];

        int id = ++requestId;
        foreach (var b in listButtons) b.interactable = false;
        RefreshList("'" + UiKit.Clean(key, LevelData.MaxNameLength) + "' 불러오는 중...");
        StartCoroutine(LevelStore.Load(key, (level, error) =>
        {
            if (id != requestId) return;
            foreach (var b in listButtons) b.interactable = true;
            if (error != null) { RefreshList(error); return; }

            editing = level;
            waveIndex = 0;
            listPanel.SetActive(false);

            int unknown = 0;
            foreach (var w in level.waves) foreach (var s in w.spawns) if (Waves.FindEnemy(s.enemy) == null) unknown++;
            string msg = "'" + UiKit.Clean(level.name, LevelData.MaxNameLength) + "'을(를) 불러왔어요";
            if (!string.IsNullOrEmpty(level.authorId) && level.authorId != FirebaseLeaderboard.PlayerId)
                msg += " · 다른 사람이 만든 레벨이라 저장하려면 이름을 바꾸세요";
            if (unknown > 0) msg += " · 이 게임에 없는 몬스터 " + unknown + "종은 나오지 않아요";
            SetStatus(msg, UiKit.OkText);
            RefreshAll();
        }));
    }

    // ---------- 화면 갱신 ----------

    void RefreshAll()
    {
        nameInput.text = editing.name ?? "";
        WaveDef wave = CurrentWave;
        waveText.text = "웨이브 " + (waveIndex + 1) + " / " + editing.waves.Count + "   <size=24><color=#7A705C>총 " + wave.Total + "마리</color></size>";
        prevWave.interactable = waveIndex > 0;
        nextWave.interactable = waveIndex < editing.waves.Count - 1;
        deleteWave.interactable = editing.waves.Count > 1;
        addWave.interactable = duplicateWave.interactable = editing.waves.Count < LevelData.MaxWaves;
        foreach (var row in enemyRows) row.input.text = wave.CountOf(row.data.name).ToString();

        int diff = LevelDifficulty.Clamp(editing.difficulty);
        for (int i = 0; i < difficultyButtons.Count; i++)
        {
            bool selected = i == diff;
            difficultyButtons[i].image.color = selected ? UiKit.GoldColor : UiKit.NeutralColor;
            UiKit.LabelOf(difficultyButtons[i]).fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
        }
        difficultyText.text = LevelDifficulty.Describe(diff);
    }

    void SetStatus(string text, Color color)
    {
        statusText.text = text;
        statusText.color = color;
    }

    void SetBusy(bool busy)
    {
        saveButton.interactable = !busy;
        UiKit.LabelOf(saveButton).text = busy ? "저장 중..." : "Firebase에 저장";
    }

    void UpdateCurrentLevelLabel()
    {
        if (currentLevelText == null) return;
        LevelData level = Waves.CustomLevel;
        currentLevelText.text = level == null
            ? "레벨: <color=#FFC85C>기본 (무한 모드)</color>"
            : "레벨: <color=#FFC85C>" + UiKit.Clean(level.name, LevelData.MaxNameLength) + "</color>  <size=20>(" + LevelDifficulty.NameOf(level.difficulty) + " · 웨이브 " + level.waves.Count + "개)</size>";
        resetLevelButton.SetActive(level != null);
    }

    // ---------- UI 만들기 ----------

    static Vector2 Top => new Vector2(0.5f, 1f);
    static Vector2 Bottom => new Vector2(0.5f, 0f);

    void Build()
    {
        root = UiKit.Group("LevelEditorOverlay", transform).gameObject;
        UiKit.Stretch((RectTransform)root.transform);
        UiKit.Stretch(UiKit.Image("Backdrop", root.transform, new Color(0f, 0f, 0f, 0.6f)).rectTransform);

        card = UiKit.Image("Card", root.transform, UiKit.CardColor).rectTransform;
        card.sizeDelta = new Vector2(CardWidth, CardHeight);

        Text title = UiKit.Text("Title", card, font, "레벨 에디터", 52, UiKit.TitleColor, TextAnchor.MiddleCenter);
        UiKit.Place(title.rectTransform, Top, new Vector2(0f, -55f), new Vector2(CardWidth - 40f, 70f));

        // 이름 + 새 레벨 + 불러오기
        Text nameLabel = UiKit.Text("NameLabel", card, font, "이름", 30, UiKit.SubColor, TextAnchor.MiddleLeft);
        UiKit.Place(nameLabel.rectTransform, Top, new Vector2(-500f, -140f), new Vector2(120f, 64f));
        nameInput = UiKit.Input("NameInput", card, font, "레벨 이름 (최대 " + LevelData.MaxNameLength + "자)", 30, LevelData.MaxNameLength);
        UiKit.Place((RectTransform)nameInput.transform, Top, new Vector2(-170f, -140f), new Vector2(520f, 64f));
        nameInput.onEndEdit.AddListener(_ => ReadName());
        Button newButton = UiKit.Button("NewButton", card, font, "새 레벨", UiKit.NeutralColor, NewLevel, 28);
        UiKit.Place((RectTransform)newButton.transform, Top, new Vector2(250f, -140f), new Vector2(180f, 64f));
        Button loadButton = UiKit.Button("LoadButton", card, font, "불러오기", UiKit.GreenColor, OpenList, 28);
        UiKit.Place((RectTransform)loadButton.transform, Top, new Vector2(450f, -140f), new Vector2(180f, 64f));

        // 난이도
        Text diffLabel = UiKit.Text("DifficultyLabel", card, font, "난이도", 30, UiKit.SubColor, TextAnchor.MiddleLeft);
        UiKit.Place(diffLabel.rectTransform, Top, new Vector2(-500f, -225f), new Vector2(120f, 64f));
        for (int i = 0; i < LevelDifficulty.Count; i++)
        {
            int d = i;
            Button b = UiKit.Button("Difficulty" + i, card, font, LevelDifficulty.NameOf(i), UiKit.NeutralColor, () => SetDifficulty(d), 26);
            UiKit.Place((RectTransform)b.transform, Top, new Vector2(-340f + i * 140f, -225f), new Vector2(130f, 60f));
            difficultyButtons.Add(b);
        }
        difficultyText = UiKit.Text("DifficultyInfo", card, font, "", 24, UiKit.SubColor, TextAnchor.MiddleCenter);
        UiKit.Place(difficultyText.rectTransform, Top, new Vector2(380f, -225f), new Vector2(380f, 60f));

        // 웨이브 이동/추가/복제/삭제
        prevWave = UiKit.Button("PrevWave", card, font, "이전", UiKit.NeutralColor, () => GoWave(-1), 28);
        UiKit.Place((RectTransform)prevWave.transform, Top, new Vector2(-510f, -310f), new Vector2(120f, 64f));
        waveText = UiKit.Text("WaveText", card, font, "", 34, UiKit.TitleColor, TextAnchor.MiddleCenter);
        UiKit.Place(waveText.rectTransform, Top, new Vector2(-270f, -310f), new Vector2(340f, 64f));
        waveText.fontStyle = FontStyle.Bold;
        nextWave = UiKit.Button("NextWave", card, font, "다음", UiKit.NeutralColor, () => GoWave(1), 28);
        UiKit.Place((RectTransform)nextWave.transform, Top, new Vector2(-30f, -310f), new Vector2(120f, 64f));
        addWave = UiKit.Button("AddWave", card, font, "+ 웨이브", UiKit.GreenColor, AddWave, 26);
        UiKit.Place((RectTransform)addWave.transform, Top, new Vector2(170f, -310f), new Vector2(170f, 64f));
        duplicateWave = UiKit.Button("DuplicateWave", card, font, "복제", UiKit.GreenColor, DuplicateWave, 26);
        UiKit.Place((RectTransform)duplicateWave.transform, Top, new Vector2(345f, -310f), new Vector2(150f, 64f));
        deleteWave = UiKit.Button("DeleteWave", card, font, "삭제", UiKit.RedColor, DeleteWave, 26);
        UiKit.Place((RectTransform)deleteWave.transform, Top, new Vector2(510f, -310f), new Vector2(150f, 64f));

        // 몬스터별 수
        Text h1 = UiKit.Text("HeaderEnemy", card, font, "몬스터", 24, UiKit.SubColor, TextAnchor.MiddleLeft);
        UiKit.Place(h1.rectTransform, Top, new Vector2(-330f, -380f), new Vector2(460f, 30f));
        Text h2 = UiKit.Text("HeaderCount", card, font, "나올 수", 24, UiKit.SubColor, TextAnchor.MiddleCenter);
        UiKit.Place(h2.rectTransform, Top, new Vector2(330f, -380f), new Vector2(200f, 30f));

        List<EnemyData> types = Waves.enemyTypes;
        float rowH = types.Count > 0 ? Mathf.Min(90f, RowsArea / types.Count) : 90f;
        for (int i = 0; i < types.Count; i++)
        {
            if (types[i] == null) continue;
            EnemyData data = types[i];
            float y = RowsTop - i * rowH - rowH / 2f;
            Image bg = UiKit.Image("Row_" + data.name, card, new Color(0f, 0f, 0f, i % 2 == 0 ? 0.05f : 0.02f));
            UiKit.Place(bg.rectTransform, Top, new Vector2(0f, y), new Vector2(CardWidth - 40f, rowH - 6f));

            string stats = "체력 " + data.maxHp + " · 속도 " + data.moveSpeed + " · 공격 " + data.contactDamage;
            Text label = UiKit.Text("Name", bg.transform, font,
                UiKit.Clean(data.displayName, 20) + "   <size=22><color=#7A705C>" + stats + "</color></size>",
                30, UiKit.TitleColor, TextAnchor.MiddleLeft);
            UiKit.Place(label.rectTransform, new Vector2(0f, 0.5f), new Vector2(260f, 0f), new Vector2(500f, rowH));

            float bh = Mathf.Min(60f, rowH - 14f);
            MakeStep(bg.transform, "-5", 120f, bh, () => ChangeCount(data, -5));
            MakeStep(bg.transform, "-1", 210f, bh, () => ChangeCount(data, -1));
            InputField input = UiKit.Input("Count", bg.transform, font, "0", 30, 3, InputField.ContentType.IntegerNumber, TextAnchor.MiddleCenter);
            UiKit.Place((RectTransform)input.transform, new Vector2(0.5f, 0.5f), new Vector2(330f, 0f), new Vector2(120f, bh));
            input.onEndEdit.AddListener(text => SetCount(data, int.TryParse(text, out int n) ? n : 0));
            MakeStep(bg.transform, "+1", 450f, bh, () => ChangeCount(data, 1));
            MakeStep(bg.transform, "+5", 540f, bh, () => ChangeCount(data, 5));
            enemyRows.Add(new EnemyRow { data = data, input = input });
        }

        statusText = UiKit.Text("Status", card, font, "", 26, UiKit.SubColor, TextAnchor.MiddleCenter);
        UiKit.Place(statusText.rectTransform, Top, new Vector2(0f, -790f), new Vector2(CardWidth - 60f, 70f));
        statusText.horizontalOverflow = HorizontalWrapMode.Wrap;

        // 아래 버튼
        saveButton = UiKit.Button("SaveButton", card, font, "Firebase에 저장", UiKit.GoldColor, Save);
        UiKit.Place((RectTransform)saveButton.transform, Bottom, new Vector2(-340f, 65f), new Vector2(340f, 84f));
        Button play = UiKit.Button("PlayButton", card, font, "이 레벨로 플레이", UiKit.GreenColor, PlayThis);
        UiKit.Place((RectTransform)play.transform, Bottom, new Vector2(20f, 65f), new Vector2(340f, 84f));
        Button close = UiKit.Button("CloseButton", card, font, "닫기", UiKit.NeutralColor, Close);
        UiKit.Place((RectTransform)close.transform, Bottom, new Vector2(370f, 65f), new Vector2(300f, 84f));

        BuildListPanel();
    }

    void MakeStep(Transform parent, string label, float x, float h, UnityEngine.Events.UnityAction onClick)
    {
        Button b = UiKit.Button("Step" + label, parent, font, label, UiKit.NeutralColor, onClick, 26);
        UiKit.Place((RectTransform)b.transform, new Vector2(0.5f, 0.5f), new Vector2(x, 0f), new Vector2(80f, h));
    }

    // 카드 전체를 덮는 '저장된 레벨' 목록
    void BuildListPanel()
    {
        Image panel = UiKit.Image("LoadList", card, UiKit.CardColor);
        UiKit.Stretch(panel.rectTransform);
        listPanel = panel.gameObject;

        Text title = UiKit.Text("Title", panel.transform, font, "저장된 레벨 불러오기", 48, UiKit.TitleColor, TextAnchor.MiddleCenter);
        UiKit.Place(title.rectTransform, Top, new Vector2(0f, -55f), new Vector2(CardWidth - 40f, 70f));

        for (int i = 0; i < ListPageSize; i++)
        {
            int slot = i;
            Button b = UiKit.Button("Level" + i, panel.transform, font, "", UiKit.NeutralColor, () => LoadAt(slot), 30);
            UiKit.Place((RectTransform)b.transform, Top, new Vector2(0f, -150f - i * 76f), new Vector2(720f, 64f));
            listButtons.Add(b);
        }

        listStatus = UiKit.Text("Status", panel.transform, font, "", 30, UiKit.SubColor, TextAnchor.MiddleCenter);
        UiKit.Place(listStatus.rectTransform, Top, new Vector2(0f, -400f), new Vector2(CardWidth - 80f, 120f));
        listStatus.horizontalOverflow = HorizontalWrapMode.Wrap;

        listPrev = UiKit.Button("PrevPage", panel.transform, font, "이전", UiKit.NeutralColor, () => { listPage--; RefreshList(null); }, 28);
        UiKit.Place((RectTransform)listPrev.transform, Bottom, new Vector2(-200f, 170f), new Vector2(140f, 64f));
        listPageText = UiKit.Text("Page", panel.transform, font, "", 30, UiKit.SubColor, TextAnchor.MiddleCenter);
        UiKit.Place(listPageText.rectTransform, Bottom, new Vector2(0f, 170f), new Vector2(200f, 64f));
        listNext = UiKit.Button("NextPage", panel.transform, font, "다음", UiKit.NeutralColor, () => { listPage++; RefreshList(null); }, 28);
        UiKit.Place((RectTransform)listNext.transform, Bottom, new Vector2(200f, 170f), new Vector2(140f, 64f));

        Button cancel = UiKit.Button("Cancel", panel.transform, font, "취소", UiKit.NeutralColor, CloseList);
        UiKit.Place((RectTransform)cancel.transform, Bottom, new Vector2(0f, 65f), new Vector2(300f, 84f));
        listPanel.SetActive(false);
    }

    // 캐릭터 선택 화면 왼쪽 위: [레벨 에디터] 버튼 + 지금 고른 레벨 표시 + [기본으로]
    void BuildSelectScreenControls()
    {
        Transform panel = ui.selectPanel.transform;
        Button open = UiKit.Button("LevelEditorButton", panel, font, "레벨 에디터", UiKit.GreenColor, Open);
        UiKit.Place((RectTransform)open.transform, new Vector2(0f, 1f), new Vector2(180f, -70f), new Vector2(280f, 80f));

        Image box = UiKit.Image("CurrentLevel", panel, new Color(0f, 0f, 0f, 0.35f));
        UiKit.Place(box.rectTransform, new Vector2(0f, 1f), new Vector2(250f, -150f), new Vector2(420f, 56f));
        currentLevelText = UiKit.Text("Text", box.transform, font, "", 26, Color.white, TextAnchor.MiddleLeft);
        UiKit.Stretch(currentLevelText.rectTransform);
        currentLevelText.rectTransform.offsetMin = new Vector2(16f, 0f);
        var outline = currentLevelText.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.5f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        Button reset = UiKit.Button("ResetLevelButton", panel, font, "기본으로", UiKit.NeutralColor, () => Waves.SetCustomLevel(null), 24);
        UiKit.Place((RectTransform)reset.transform, new Vector2(0f, 1f), new Vector2(535f, -150f), new Vector2(130f, 56f));
        resetLevelButton = reset.gameObject;
    }
}
