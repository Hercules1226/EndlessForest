using UnityEngine;
using UnityEngine.UI;

// 캐릭터 선택 화면, 게임 화면(HUD), 게임 오버 화면을 전환
public class UIManager : MonoBehaviour
{
    [Header("캐릭터 선택")]
    public GameObject selectPanel;
    public Button[] heroButtons;

    [Header("게임 화면")]
    public GameObject hudPanel;
    public Text heroNameText;
    public RectTransform hpFill;
    public Text hpText;
    public Text waveText;
    public Text killText;
    public Text timeText;
    public Text bannerText;

    [Header("게임 오버")]
    public GameObject gameOverPanel;
    public Text resultText;
    public Button retryButton;
    public Button selectButton;

    [Header("랭킹")]
    public LeaderboardUI leaderboard;

    float bannerTimer;

    // 보스 체력바 (화면 위쪽, 코드로 만듦)
    RectTransform bossBar;
    RectTransform bossFill;
    Text bossNameText;
    Health bossHealth;

    void Awake()
    {
        for (int i = 0; i < heroButtons.Length; i++)
        {
            int index = i;
            heroButtons[i].onClick.AddListener(() => GameManager.Instance.SelectHero(index));
        }
        retryButton.onClick.AddListener(() => GameManager.Instance.Retry());
        selectButton.onClick.AddListener(() => GameManager.Instance.BackToSelect());
    }

    public void ShowCharacterSelect(HeroData[] heroes)
    {
        AudioManager.Music(MusicTrack.Menu);
        selectPanel.SetActive(true);
        HideBossBar();
        hudPanel.SetActive(false);
        gameOverPanel.SetActive(false);
        if (leaderboard != null) leaderboard.Hide();
        for (int i = 0; i < heroButtons.Length; i++)
        {
            bool has = i < heroes.Length;
            heroButtons[i].gameObject.SetActive(has);
            if (!has) continue;
            heroButtons[i].transform.Find("Name").GetComponent<Text>().text = heroes[i].displayName;
            heroButtons[i].transform.Find("Desc").GetComponent<Text>().text = heroes[i].description;
            heroButtons[i].transform.Find("Swatch").GetComponent<Image>().color = heroes[i].themeColor;
        }
    }

    public void ShowHud(HeroData hero)
    {
        selectPanel.SetActive(false);
        gameOverPanel.SetActive(false);
        hudPanel.SetActive(true);
        if (leaderboard != null) leaderboard.Hide();
        heroNameText.text = hero.displayName;
        bannerText.gameObject.SetActive(false);
        HideBossBar();
    }

    public void UpdateHp(float current, float max)
    {
        float ratio = max > 0f ? current / max : 0f;
        hpFill.anchorMax = new Vector2(ratio, 1f);
        hpText.text = Mathf.CeilToInt(current) + " / " + Mathf.CeilToInt(max);
    }

    public void UpdateKills(int kills) { killText.text = "처치 " + kills; }

    public void UpdateTime(float seconds) { timeText.text = FormatTime(seconds); }

    public void ShowWaveStarted(int wave)
    {
        waveText.text = "웨이브 " + wave;
        bool boss = WaveManager.Instance != null && WaveManager.Instance.IsBossWave(wave);
        if (boss) ShowBanner("<color=#FF6A50>보스 웨이브 " + wave + "!</color>\n강력한 적이 다가옵니다", 2.5f);
        else ShowBanner("웨이브 " + wave, 1.5f);
    }

    // ---------- 보스 체력바 ----------
    public void ShowBossBar(Enemy boss)
    {
        if (boss == null) return;
        if (bossBar == null) BuildBossBar();
        HideBossBar();
        bossHealth = boss.Health;
        bossHealth.OnChanged += OnBossHpChanged;
        bossHealth.OnDeath += HideBossBar;
        bossNameText.text = boss.Data != null ? boss.Data.displayName : "보스";
        OnBossHpChanged(bossHealth.CurrentHp, bossHealth.maxHp);
        bossBar.gameObject.SetActive(true);
    }

    void HideBossBar()
    {
        if (bossHealth != null)
        {
            bossHealth.OnChanged -= OnBossHpChanged;
            bossHealth.OnDeath -= HideBossBar;
            bossHealth = null;
        }
        if (bossBar != null) bossBar.gameObject.SetActive(false);
    }

    void OnBossHpChanged(float current, float max)
    {
        float ratio = max > 0f ? current / max : 0f;
        bossFill.anchorMax = new Vector2(ratio, 1f);
    }

    void BuildBossBar()
    {
        Font font = bannerText.font;
        bossBar = UiKit.Group("BossBar", hudPanel.transform);
        UiKit.Place(bossBar, new Vector2(0.5f, 1f), new Vector2(0f, -175f), new Vector2(720f, 34f));

        Image back = UiKit.Image("Back", bossBar, new Color(0.12f, 0.08f, 0.08f, 0.85f));
        UiKit.Stretch(back.rectTransform);
        back.raycastTarget = false;

        Image fill = UiKit.Image("Fill", bossBar, new Color(0.85f, 0.2f, 0.2f));
        fill.raycastTarget = false;
        bossFill = fill.rectTransform;
        bossFill.anchorMin = Vector2.zero;
        bossFill.anchorMax = Vector2.one;
        bossFill.pivot = new Vector2(0f, 0.5f);
        bossFill.offsetMin = new Vector2(4f, 4f);
        bossFill.offsetMax = new Vector2(-4f, -4f);

        bossNameText = UiKit.Text("Name", bossBar, font, "보스", 30, UiKit.GoldColor, TextAnchor.LowerCenter);
        var nameRt = bossNameText.rectTransform;
        nameRt.anchorMin = new Vector2(0f, 1f);
        nameRt.anchorMax = new Vector2(1f, 1f);
        nameRt.pivot = new Vector2(0.5f, 0f);
        nameRt.anchoredPosition = new Vector2(0f, 4f);
        nameRt.sizeDelta = new Vector2(0f, 40f);
        var outline = bossNameText.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);

        bossBar.gameObject.SetActive(false);
    }

    public void ShowWaveCleared(int wave, float breakTime)
    {
        ShowBanner("웨이브 " + wave + " 클리어!  " + breakTime.ToString("0") + "초 후 다음 웨이브", breakTime);
    }

    public void ShowGameOver(int wave, int kills, float seconds, string deathCause = "", string quip = "")
    {
        gameOverPanel.SetActive(true);
        HideBossBar();
        if (deathCauseText == null) BuildDeathCauseText();
        deathCauseText.text = deathCause;
        deathCauseText.gameObject.SetActive(!string.IsNullOrEmpty(deathCause));

        resultText.text = "웨이브 " + wave + "까지 버텼어요\n처치 " + kills + "마리   생존 " + FormatTime(seconds);
        if (!string.IsNullOrEmpty(quip)) resultText.text += "\n<size=26><color=#7A705C><i>" + quip + "</i></color></size>";
        if (leaderboard != null) leaderboard.ShowResult(heroNameText.text, wave, kills, seconds);
    }

    // 게임 오버 카드의 제목("쓰러졌습니다")과 결과 사이에 사망 원인을 띄우는 글자 (코드로 만듦)
    Text deathCauseText;

    void BuildDeathCauseText()
    {
        Transform parent = resultText.transform.parent;
        deathCauseText = UiKit.Text("DeathCause", parent, resultText.font, "", 30, UiKit.ErrorText, TextAnchor.MiddleCenter);
        deathCauseText.horizontalOverflow = HorizontalWrapMode.Wrap;
        deathCauseText.resizeTextForBestFit = true;
        deathCauseText.resizeTextMinSize = 20;
        deathCauseText.resizeTextMaxSize = 30;
        // 결과 글자 바로 위에 배치
        var r = resultText.rectTransform;
        UiKit.Place(deathCauseText.rectTransform, r.anchorMin,
            r.anchoredPosition + new Vector2(0f, r.sizeDelta.y / 2f + 28f), new Vector2(r.sizeDelta.x, 52f));
    }

    static string FormatTime(float seconds)
    {
        int s = Mathf.FloorToInt(seconds);
        return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
    }

    public void ShowBanner(string text, float duration)
    {
        bannerText.text = text;
        bannerText.gameObject.SetActive(true);
        bannerTimer = duration;
    }

    void Update()
    {
        if (bannerTimer <= 0f) return;
        bannerTimer -= Time.deltaTime;
        if (bannerTimer <= 0f) bannerText.gameObject.SetActive(false);
    }
}
