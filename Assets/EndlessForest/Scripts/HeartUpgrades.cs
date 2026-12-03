using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

// 몬스터가 떨어뜨린 하트를 모아서 쓰는 곳
// - H : 하트로 체력 회복
// - 1 : 공격력 업그레이드
// - 2 : 치명타 확률 업그레이드
// - 3 : 공격 쿨다운 감소 (공격 속도) 업그레이드
// 하트와 업그레이드는 한 판이 끝나면 초기화됨
public class HeartUpgrades : MonoBehaviour
{
    public static HeartUpgrades Instance { get; private set; }

    [Header("하트")]
    [Tooltip("게임을 시작할 때 갖고 있는 하트")] public int startHearts = 0;

    [Header("회복 (H)")]
    [Tooltip("최대 체력의 몇 %를 회복할지 (0.3 = 30%)")] [Range(0f, 1f)] public float healPercent = 0.3f;
    public int healCost = 1;

    [Header("공격력 업그레이드 (1)")]
    [Tooltip("레벨마다 늘어나는 공격력 (0.15 = +15%)")] public float damagePerLevel = 0.15f;
    public int damageMaxLevel = 20;
    [Tooltip("첫 업그레이드 비용")] public int damageBaseCost = 1;
    [Tooltip("레벨이 오를 때마다 늘어나는 비용")] public int damageCostStep = 1;

    [Header("치명타 업그레이드 (2)")]
    [Tooltip("업그레이드 전 기본 치명타 확률 (0.05 = 5%)")] [Range(0f, 1f)] public float baseCritChance = 0.05f;
    [Tooltip("레벨마다 늘어나는 치명타 확률")] [Range(0f, 1f)] public float critChancePerLevel = 0.05f;
    public int critMaxLevel = 9;
    [Tooltip("치명타일 때 데미지 배율")] public float critMultiplier = 2f;
    public int critBaseCost = 1;
    public int critCostStep = 1;

    [Header("쿨다운 업그레이드 (3)")]
    [Tooltip("레벨마다 줄어드는 공격 쿨다운 (0.07 = -7%)")] [Range(0f, 0.5f)] public float cooldownReductionPerLevel = 0.07f;
    public int cooldownMaxLevel = 7;
    [Tooltip("쿨다운이 이 배율 밑으로는 내려가지 않음 (0.4 = 원래의 40%)")] [Range(0.1f, 1f)] public float minCooldownMultiplier = 0.4f;
    public int cooldownBaseCost = 2;
    public int cooldownCostStep = 1;

    public int Hearts { get; private set; }
    public int DamageLevel { get; private set; }
    public int CritLevel { get; private set; }
    public int CooldownLevel { get; private set; }

    public float DamageMultiplier => 1f + damagePerLevel * DamageLevel;
    public float CritChance => Mathf.Clamp01(baseCritChance + critChancePerLevel * CritLevel);
    public int DamageCost => damageBaseCost + damageCostStep * DamageLevel;
    public int CritCost => critBaseCost + critCostStep * CritLevel;
    public bool DamageMaxed => DamageLevel >= damageMaxLevel;
    public bool CritMaxed => CritLevel >= critMaxLevel;
    // 공격 쿨다운에 곱하는 값 (1 = 그대로, 0.5 = 절반) → 공격 동작도 그만큼 빨라짐
    public float CooldownMultiplier => CooldownMultiplierAt(CooldownLevel);
    public float CooldownMultiplierAt(int level) => Mathf.Max(minCooldownMultiplier, 1f - cooldownReductionPerLevel * level);
    public int CooldownCost => cooldownBaseCost + cooldownCostStep * CooldownLevel;
    public bool CooldownMaxed => CooldownLevel >= cooldownMaxLevel || CooldownMultiplierAt(CooldownLevel + 1) >= CooldownMultiplier;

    public event Action OnChanged;          // 하트 수나 레벨이 바뀜 → UI 갱신
    public event Action<string> OnMessage;  // "하트가 부족해요" 같은 알림
    public event Action<int> OnSpent;       // 0 = 회복, 1 = 공격력, 2 = 치명타, 3 = 쿨다운 (버튼 반짝임용)

    void Awake() { Instance = this; }

    // 새 판을 시작할 때 GameManager가 부름
    public void ResetRun()
    {
        Hearts = startHearts;
        DamageLevel = 0;
        CritLevel = 0;
        CooldownLevel = 0;
        OnChanged?.Invoke();
    }

    public void AddHeart(int amount = 1)
    {
        Hearts += amount;
        OnChanged?.Invoke();
    }

    void Update()
    {
        if (GameManager.Instance.State != GameState.Playing) return;
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.hKey.wasPressedThisFrame) TryHeal();
        if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) TryUpgradeDamage();
        if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) TryUpgradeCrit();
        if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) TryUpgradeCooldown();
    }

    // ---------- 하트 쓰기 ----------

    public void TryHeal()
    {
        var player = PlayerController.Instance;
        if (!CanAct() || player == null || player.Health.IsDead) return;
        if (player.Health.CurrentHp >= player.Health.maxHp) { OnMessage?.Invoke("체력이 이미 가득 찼어요"); return; }
        if (!Spend(healCost)) return;

        player.Health.Heal(player.Health.maxHp * healPercent);
        HitEffect.Spawn(player.transform.position, 1.2f, new Color(0.45f, 0.95f, 0.5f));
        OnSpent?.Invoke(0);
    }

    public void TryUpgradeDamage()
    {
        if (!CanAct()) return;
        if (DamageMaxed) { OnMessage?.Invoke("공격력이 최대 레벨이에요"); return; }
        if (!Spend(DamageCost)) return;
        DamageLevel++;
        OnChanged?.Invoke();
        OnMessage?.Invoke("공격력 Lv." + DamageLevel + "  (+" + Mathf.RoundToInt(damagePerLevel * DamageLevel * 100f) + "%)");
        OnSpent?.Invoke(1);
    }

    public void TryUpgradeCrit()
    {
        if (!CanAct()) return;
        if (CritMaxed) { OnMessage?.Invoke("치명타가 최대 레벨이에요"); return; }
        if (!Spend(CritCost)) return;
        CritLevel++;
        OnChanged?.Invoke();
        OnMessage?.Invoke("치명타 Lv." + CritLevel + "  (확률 " + Mathf.RoundToInt(CritChance * 100f) + "%)");
        OnSpent?.Invoke(2);
    }

    public void TryUpgradeCooldown()
    {
        if (!CanAct()) return;
        if (CooldownMaxed) { OnMessage?.Invoke("쿨다운이 최대 레벨이에요"); return; }
        if (!Spend(CooldownCost)) return;
        CooldownLevel++;
        OnChanged?.Invoke();
        OnMessage?.Invoke("쿨다운 Lv." + CooldownLevel + "  (-" + Mathf.RoundToInt((1f - CooldownMultiplier) * 100f) + "%)");
        OnSpent?.Invoke(3);
    }

    bool CanAct() => GameManager.Instance.State == GameState.Playing;

    bool Spend(int cost)
    {
        if (Hearts < cost) { OnMessage?.Invoke("하트가 부족해요 (필요 " + cost + "개)"); return false; }
        Hearts -= cost;
        OnChanged?.Invoke();
        return true;
    }

    // ---------- 데미지 계산 ----------

    // 플레이어 공격의 기본 데미지에 공격력 업그레이드와 치명타를 적용
    public float RollDamage(float baseDamage, out bool critical)
    {
        critical = Random.value < CritChance;
        float damage = baseDamage * DamageMultiplier;
        return critical ? damage * critMultiplier : damage;
    }
}
