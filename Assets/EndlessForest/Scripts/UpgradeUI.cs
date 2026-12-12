using UnityEngine;
using UnityEngine.UI;

// 게임 화면 아래쪽의 하트 / 회복 / 업그레이드 바
// [♥ 3]  [H 회복]  [1 공격력]  [2 치명타]  [3 쿨다운]  [4 체력]  [5 황금 하트]  [6 방어구]   ← 키보드나 클릭으로 사용
// 기존 HUD 스타일(반투명 검은 상자 + 흰 글자)에 맞춰 실행 시 코드로 만듦
public class UpgradeUI : MonoBehaviour
{
    public UIManager ui;
    public HeartUpgrades upgrades;

    static readonly Color BoxColor = new Color(0f, 0f, 0f, 0.35f);
    static readonly Color BoxDisabled = new Color(0f, 0f, 0f, 0.2f);
    static readonly Color KeyColor = new Color(1f, 0.784f, 0.361f);
    static readonly Color HeartColor = new Color(1f, 0.4f, 0.5f);
    static readonly Color NoHeartColor = new Color(1f, 1f, 1f, 0.4f);
    static readonly Color FlashColor = new Color(1f, 0.784f, 0.361f, 0.75f);
    static readonly Color GoldColor = new Color(1f, 0.84f, 0.25f);

    const float BoxHeight = 112f, SlotWidth = 230f, HeartBoxWidth = 160f, Gap = 10f; // 7칸 + 하트 상자가 1920 기준 화면에 들어가도록

    class Slot
    {
        public Image box;
        public Text title, effect, cost;
        public float flash;
    }

    Font font;
    RectTransform bar;
    Text heartCount, toast;
    Slot healSlot, damageSlot, critSlot, cooldownSlot, maxHpSlot, goldenSlot, armorSlot;
    Slot[] slots;                 // OnSpent 번호 순서 (0 = 회복 ... 5 = 황금 하트, 6 = 방어구)
    Image reviveFlash;            // 황금 하트가 깨질 때 화면 전체가 금빛으로 번쩍
    float heartPulse, toastTimer, reviveFlashTimer;
    int lastHearts;

    void Awake()
    {
        if (ui == null) ui = GetComponent<UIManager>();
        if (upgrades == null) upgrades = FindFirstObjectByType<HeartUpgrades>();
        font = ui.resultText.font;
        Build();
    }

    void OnEnable()
    {
        if (upgrades == null) return;
        upgrades.OnChanged += Refresh;
        upgrades.OnMessage += ShowToast;
        upgrades.OnSpent += Flash;
        upgrades.OnGoldenHeartUsed += PlayReviveFlash;
    }

    void OnDisable()
    {
        if (upgrades == null) return;
        upgrades.OnChanged -= Refresh;
        upgrades.OnMessage -= ShowToast;
        upgrades.OnSpent -= Flash;
        upgrades.OnGoldenHeartUsed -= PlayReviveFlash;
    }

    void Start() { Refresh(); }

    // ---------- 갱신 ----------

    void Refresh()
    {
        if (upgrades == null) return;
        int hearts = upgrades.Hearts;
        if (hearts > lastHearts) heartPulse = 1f;
        lastHearts = hearts;
        heartCount.text = "♥ " + hearts;

        healSlot.title.text = Key("H") + " 회복";
        healSlot.effect.text = "체력 +" + Pct(upgrades.healPercent);
        SetCost(healSlot, upgrades.healCost, false);

        damageSlot.title.text = Key("1") + " 공격력 Lv." + upgrades.DamageLevel;
        damageSlot.effect.text = upgrades.DamageMaxed
            ? "+" + Pct(upgrades.DamageMultiplier - 1f) + " (최대)"
            : "+" + Pct(upgrades.DamageMultiplier - 1f) + " → +" + Pct(upgrades.DamageMultiplier - 1f + upgrades.damagePerLevel);
        SetCost(damageSlot, upgrades.DamageCost, upgrades.DamageMaxed);

        float next = Mathf.Clamp01(upgrades.CritChance + upgrades.critChancePerLevel);
        critSlot.title.text = Key("2") + " 치명타 Lv." + upgrades.CritLevel;
        critSlot.effect.text = upgrades.CritMaxed
            ? Pct(upgrades.CritChance) + " ×" + upgrades.critMultiplier + " (최대)"
            : Pct(upgrades.CritChance) + " → " + Pct(next) + "  ×" + upgrades.critMultiplier;
        SetCost(critSlot, upgrades.CritCost, upgrades.CritMaxed);

        float cdNow = 1f - upgrades.CooldownMultiplier;
        float cdNext = 1f - upgrades.CooldownMultiplierAt(upgrades.CooldownLevel + 1);
        cooldownSlot.title.text = Key("3") + " 쿨다운 Lv." + upgrades.CooldownLevel;
        cooldownSlot.effect.text = upgrades.CooldownMaxed
            ? "-" + Pct(cdNow) + " (최대)"
            : "-" + Pct(cdNow) + " → -" + Pct(cdNext);
        SetCost(cooldownSlot, upgrades.CooldownCost, upgrades.CooldownMaxed);

        float hpNow = upgrades.MaxHpMultiplier - 1f;
        maxHpSlot.title.text = Key("4") + " 체력 Lv." + upgrades.MaxHpLevel;
        maxHpSlot.effect.text = upgrades.MaxHpMaxed
            ? "+" + Pct(hpNow) + " (최대)"
            : "+" + Pct(hpNow) + " → +" + Pct(hpNow + upgrades.maxHpPerLevel);
        SetCost(maxHpSlot, upgrades.MaxHpCost, upgrades.MaxHpMaxed);

        goldenSlot.title.text = Key("5") + " <color=#FFD640>황금 하트</color>";
        goldenSlot.effect.text = "보유 " + upgrades.GoldenHearts + "/" + upgrades.goldenHeartMaxHold
            + (upgrades.GoldenHearts > 0 ? "  <color=#FFD640>♥</color>" : "");
        SetCost(goldenSlot, upgrades.GoldenHeartPrice, upgrades.GoldenHeartFull, "보유중");

        float armorNow = 1f - upgrades.ArmorMultiplier;
        float armorNext = 1f - upgrades.ArmorMultiplierAt(upgrades.ArmorLevel + 1);
        armorSlot.title.text = Key("6") + " 방어구 Lv." + upgrades.ArmorLevel;
        armorSlot.effect.text = upgrades.ArmorMaxed
            ? "피해 -" + Pct(armorNow) + " (최대)"
            : "피해 -" + Pct(armorNow) + " → -" + Pct(armorNext);
        SetCost(armorSlot, upgrades.ArmorCost, upgrades.ArmorMaxed);
    }

    void SetCost(Slot slot, int cost, bool maxed, string maxLabel = "MAX")
    {
        bool affordable = !maxed && upgrades.Hearts >= cost;
        slot.cost.text = maxed ? maxLabel : "♥ " + cost;
        slot.cost.color = maxed ? KeyColor : affordable ? HeartColor : NoHeartColor;
        slot.box.color = affordable || maxed ? BoxColor : BoxDisabled;
        slot.title.color = slot.effect.color = new Color(1f, 1f, 1f, affordable || maxed ? 1f : 0.55f);
    }

    static string Key(string k) => "<color=#FFC85C>[" + k + "]</color>";
    static string Pct(float v) => Mathf.RoundToInt(v * 100f) + "%";

    void ShowToast(string message)
    {
        toast.text = message;
        toastTimer = 1.6f;
    }

    void Flash(int index)
    {
        if (index >= 0 && index < slots.Length) slots[index].flash = 1f;
    }

    void PlayReviveFlash()
    {
        reviveFlashTimer = 1f;
        goldenSlot.flash = 1f;
    }

    void Update()
    {
        // 하트를 얻으면 숫자가 톡 커졌다 돌아옴
        heartPulse = Mathf.Max(0f, heartPulse - Time.deltaTime * 4f);
        heartCount.rectTransform.localScale = Vector3.one * (1f + 0.35f * heartPulse);

        foreach (var s in slots)
        {
            if (s.flash <= 0f) continue;
            s.flash = Mathf.Max(0f, s.flash - Time.deltaTime * 3f);
            if (s.flash <= 0f) Refresh();
            else s.box.color = Color.Lerp(BoxColor, FlashColor, s.flash);
        }

        if (toastTimer > 0f)
        {
            toastTimer -= Time.deltaTime;
            Color c = toast.color;
            c.a = Mathf.Clamp01(toastTimer / 0.4f);
            toast.color = c;
        }

        if (reviveFlashTimer > 0f)
        {
            reviveFlashTimer = Mathf.Max(0f, reviveFlashTimer - Time.deltaTime * 1.5f);
            Color c = GoldColor;
            c.a = 0.55f * reviveFlashTimer * reviveFlashTimer;
            reviveFlash.color = c;
        }
    }

    // ---------- UI 만들기 ----------

    void Build()
    {
        float totalWidth = HeartBoxWidth + SlotWidth * 7f + Gap * 7f;

        // 황금 하트 부활 연출용 화면 덮개 (평소엔 투명, 클릭을 막지 않음)
        reviveFlash = MakeImage("ReviveFlash", ui.hudPanel.transform, new Color(GoldColor.r, GoldColor.g, GoldColor.b, 0f));
        reviveFlash.raycastTarget = false;
        var flashRt = reviveFlash.rectTransform;
        flashRt.anchorMin = Vector2.zero;
        flashRt.anchorMax = Vector2.one;
        flashRt.offsetMin = flashRt.offsetMax = Vector2.zero;

        bar = new GameObject("UpgradeBar", typeof(RectTransform)).GetComponent<RectTransform>();
        bar.SetParent(ui.hudPanel.transform, false);
        bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 0f);
        bar.pivot = new Vector2(0.5f, 0f);
        bar.anchoredPosition = new Vector2(0f, 28f);
        bar.sizeDelta = new Vector2(totalWidth, BoxHeight);

        // 하트 개수
        Image heartBox = MakeImage("Hearts", bar, BoxColor);
        PlaceLeft(heartBox.rectTransform, 0f, HeartBoxWidth);
        heartCount = MakeText("Count", heartBox.transform, "♥ 0", 52, HeartColor, TextAnchor.MiddleCenter);
        Place(heartCount.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 12f), new Vector2(HeartBoxWidth, 64f));
        Text heartLabel = MakeText("Label", heartBox.transform, "하트", 24, new Color(1f, 1f, 1f, 0.75f), TextAnchor.MiddleCenter);
        Place(heartLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(HeartBoxWidth, 30f));

        float x = HeartBoxWidth + Gap;
        healSlot = MakeSlot("Heal", x, () => upgrades.TryHeal()); x += SlotWidth + Gap;
        damageSlot = MakeSlot("Damage", x, () => upgrades.TryUpgradeDamage()); x += SlotWidth + Gap;
        critSlot = MakeSlot("Crit", x, () => upgrades.TryUpgradeCrit()); x += SlotWidth + Gap;
        cooldownSlot = MakeSlot("Cooldown", x, () => upgrades.TryUpgradeCooldown()); x += SlotWidth + Gap;
        maxHpSlot = MakeSlot("MaxHp", x, () => upgrades.TryUpgradeMaxHp()); x += SlotWidth + Gap;
        goldenSlot = MakeSlot("GoldenHeart", x, () => upgrades.TryBuyGoldenHeart()); x += SlotWidth + Gap;
        armorSlot = MakeSlot("Armor", x, () => upgrades.TryUpgradeArmor());
        slots = new[] { healSlot, damageSlot, critSlot, cooldownSlot, maxHpSlot, goldenSlot, armorSlot };

        // 알림 (바 위쪽)
        toast = MakeText("Toast", bar, "", 30, Color.white, TextAnchor.MiddleCenter);
        Place(toast.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 34f), new Vector2(totalWidth, 44f));
        toast.color = new Color(1f, 1f, 1f, 0f);
    }

    Slot MakeSlot(string name, float x, UnityEngine.Events.UnityAction onClick)
    {
        var s = new Slot();
        s.box = MakeImage(name, bar, BoxColor);
        PlaceLeft(s.box.rectTransform, x, SlotWidth);

        var button = s.box.gameObject.AddComponent<Button>();
        button.targetGraphic = s.box;
        button.transition = Selectable.Transition.None;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(onClick);

        s.title = MakeText("Title", s.box.transform, "", 26, Color.white, TextAnchor.MiddleLeft);
        Place(s.title.rectTransform, new Vector2(0f, 1f), new Vector2(SlotWidth / 2f, -24f), new Vector2(SlotWidth - 32f, 40f));
        s.effect = MakeText("Effect", s.box.transform, "", 24, Color.white, TextAnchor.MiddleLeft);
        Place(s.effect.rectTransform, new Vector2(0f, 0f), new Vector2(SlotWidth / 2f - 30f, 26f), new Vector2(SlotWidth - 92f, 34f));
        s.cost = MakeText("Cost", s.box.transform, "", 28, HeartColor, TextAnchor.MiddleRight);
        Place(s.cost.rectTransform, new Vector2(1f, 0f), new Vector2(-56f, 26f), new Vector2(90f, 34f));
        return s;
    }

    static void PlaceLeft(RectTransform rt, float x, float width)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = new Vector2(x, 0f);
        rt.sizeDelta = new Vector2(width, BoxHeight);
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
        var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.supportRichText = true;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        var outline = go.GetComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.5f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        return t;
    }
}
