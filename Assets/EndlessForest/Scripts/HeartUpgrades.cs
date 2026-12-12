using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

// 몬스터가 떨어뜨린 하트를 모아서 쓰는 곳
// - H : 하트로 체력 회복
// - 1 : 공격력 업그레이드
// - 2 : 치명타 확률 업그레이드
// - 3 : 공격 쿨다운 감소 (공격 속도) 업그레이드
// - 4 : 최대 체력 업그레이드
// - 5 : 황금 하트 구매 (죽을 만큼 맞으면 한 번 대신 깨지면서 살려 줌)
// - 6 : 방어구 업그레이드 (받는 피해 감소)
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

    [Header("최대 체력 업그레이드 (4)")]
    [Tooltip("레벨마다 늘어나는 최대 체력 (영웅 기본 체력 기준, 0.15 = +15%)")] public float maxHpPerLevel = 0.15f;
    public int maxHpMaxLevel = 10;
    public int maxHpBaseCost = 1;
    public int maxHpCostStep = 1;

    [Header("황금 하트 (5)")]
    [Tooltip("황금 하트 가격")] public int goldenHeartCost = 8;
    [Tooltip("살 때마다 오르는 가격")] public int goldenHeartCostStep = 4;
    [Tooltip("동시에 갖고 있을 수 있는 최대 개수")] public int goldenHeartMaxHold = 1;
    [Tooltip("되살아날 때 채워 주는 체력 (최대 체력 대비, 0.5 = 50%)")] [Range(0.05f, 1f)] public float reviveHealPercent = 0.5f;
    [Tooltip("되살아난 뒤 무적 시간(초)")] public float reviveInvulnTime = 2.5f;
    [Tooltip("되살아날 때 주변 몬스터를 밀쳐내는 반경 (0이면 안 밀침)")] public float reviveKnockbackRadius = 5f;
    public float reviveKnockbackForce = 12f;

    [Header("방어구 업그레이드 (6)")]
    [Tooltip("레벨마다 줄어드는 받는 피해 (0.06 = -6%)")] [Range(0f, 0.5f)] public float armorReductionPerLevel = 0.06f;
    public int armorMaxLevel = 8;
    [Tooltip("받는 피해가 이 배율 밑으로는 내려가지 않음 (0.5 = 원래의 50%)")] [Range(0.1f, 1f)] public float minDamageTakenMultiplier = 0.5f;
    public int armorBaseCost = 2;
    public int armorCostStep = 1;

    public int Hearts { get; private set; }
    public int DamageLevel { get; private set; }
    public int CritLevel { get; private set; }
    public int CooldownLevel { get; private set; }
    public int MaxHpLevel { get; private set; }
    public int GoldenHearts { get; private set; }
    public int GoldenHeartsBought { get; private set; }
    public int ArmorLevel { get; private set; }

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

    public float MaxHpMultiplier => 1f + maxHpPerLevel * MaxHpLevel;
    public int MaxHpCost => maxHpBaseCost + maxHpCostStep * MaxHpLevel;
    public bool MaxHpMaxed => MaxHpLevel >= maxHpMaxLevel;
    public int GoldenHeartPrice => goldenHeartCost + goldenHeartCostStep * GoldenHeartsBought;
    public bool GoldenHeartFull => GoldenHearts >= goldenHeartMaxHold;

    // 받는 피해에 곱하는 값 (1 = 그대로, 0.7 = 30% 감소)
    public float ArmorMultiplier => ArmorMultiplierAt(ArmorLevel);
    public float ArmorMultiplierAt(int level) => Mathf.Max(minDamageTakenMultiplier, 1f - armorReductionPerLevel * level);
    public int ArmorCost => armorBaseCost + armorCostStep * ArmorLevel;
    public bool ArmorMaxed => ArmorLevel >= armorMaxLevel || ArmorMultiplierAt(ArmorLevel + 1) >= ArmorMultiplier;

    public event Action OnChanged;          // 하트 수나 레벨이 바뀜 → UI 갱신
    public event Action<string> OnMessage;  // "하트가 부족해요" 같은 알림
    public event Action<int> OnSpent;       // 0 = 회복, 1 = 공격력, 2 = 치명타, 3 = 쿨다운, 4 = 최대 체력, 5 = 황금 하트, 6 = 방어구 (버튼 반짝임용)
    public event Action OnGoldenHeartUsed;  // 황금 하트가 깨지며 살려 줌 (화면 연출용)

    void Awake() { Instance = this; }

    // 새 판을 시작할 때 GameManager가 부름
    public void ResetRun()
    {
        Hearts = startHearts;
        DamageLevel = 0;
        CritLevel = 0;
        CooldownLevel = 0;
        MaxHpLevel = 0;
        GoldenHearts = 0;
        GoldenHeartsBought = 0;
        ArmorLevel = 0;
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
        if (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame) TryUpgradeMaxHp();
        if (kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame) TryBuyGoldenHeart();
        if (kb.digit6Key.wasPressedThisFrame || kb.numpad6Key.wasPressedThisFrame) TryUpgradeArmor();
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

    public void TryUpgradeMaxHp()
    {
        var player = PlayerController.Instance;
        if (!CanAct() || player == null || player.Health.IsDead || player.Data == null) return;
        if (MaxHpMaxed) { OnMessage?.Invoke("최대 체력이 최대 레벨이에요"); return; }
        if (!Spend(MaxHpCost)) return;
        MaxHpLevel++;
        // 늘어난 최대 체력만큼 현재 체력도 함께 채워 줌
        player.Health.SetMaxHp(player.Data.maxHp * MaxHpMultiplier, true);
        HitEffect.Spawn(player.transform.position, 1.2f, new Color(1f, 0.4f, 0.5f));
        OnChanged?.Invoke();
        OnMessage?.Invoke("최대 체력 Lv." + MaxHpLevel + "  (" + Mathf.CeilToInt(player.Health.maxHp) + ")");
        OnSpent?.Invoke(4);
    }

    public void TryBuyGoldenHeart()
    {
        if (!CanAct()) return;
        if (GoldenHeartFull) { OnMessage?.Invoke("황금 하트는 " + goldenHeartMaxHold + "개까지 가질 수 있어요"); return; }
        if (!Spend(GoldenHeartPrice)) return;
        GoldenHearts++;
        GoldenHeartsBought++;
        OnChanged?.Invoke();
        OnMessage?.Invoke("황금 하트 획득! 쓰러질 때 한 번 살려 줘요");
        OnSpent?.Invoke(5);
    }

    public void TryUpgradeArmor()
    {
        var player = PlayerController.Instance;
        if (!CanAct()) return;
        if (ArmorMaxed) { OnMessage?.Invoke("방어구가 최대 레벨이에요"); return; }
        if (!Spend(ArmorCost)) return;
        ArmorLevel++;
        if (player != null) HitEffect.Spawn(player.transform.position, 1.2f, new Color(0.55f, 0.75f, 1f));
        OnChanged?.Invoke();
        OnMessage?.Invoke("방어구 Lv." + ArmorLevel + "  (받는 피해 -" + Mathf.RoundToInt((1f - ArmorMultiplier) * 100f) + "%)");
        OnSpent?.Invoke(6);
    }

    // 플레이어 체력이 0이 되는 순간 Health가 부름. 황금 하트가 있으면 하나 깨고 살려 줌
    public bool TryRevive(Health health)
    {
        if (GoldenHearts <= 0) return false;
        GoldenHearts--;

        health.Heal(health.maxHp * reviveHealPercent);
        health.GrantInvulnerability(reviveInvulnTime);

        Vector3 pos = health.transform.position;
        Color gold = new Color(1f, 0.84f, 0.25f);
        HitEffect.Spawn(pos, 2.2f, gold);
        HitEffect.Spawn(pos + Vector3.up * 0.8f, 1.4f, Color.white);
        CameraFollow.Shake(0.35f, 0.4f);
        AudioManager.Play(Sfx.Revive, 1f, 0f);

        // 둘러싼 몬스터를 밀쳐내서 바로 다시 맞지 않게 함 (피해는 없음)
        if (reviveKnockbackRadius > 0f)
        {
            foreach (var e in Enemy.All)
            {
                if (e == null || e.IsDead) continue;
                Vector3 to = e.transform.position - pos;
                to.y = 0f;
                if (to.magnitude <= reviveKnockbackRadius) e.Knockback(to, reviveKnockbackForce);
            }
        }

        OnChanged?.Invoke();
        OnMessage?.Invoke("<color=#FFD640>황금 하트가 당신을 구했어요!</color>");
        OnGoldenHeartUsed?.Invoke();
        return true;
    }

    bool CanAct() => GameManager.Instance.State == GameState.Playing;

    bool Spend(int cost)
    {
        if (Hearts < cost) { OnMessage?.Invoke("하트가 부족해요 (필요 " + cost + "개)"); AudioManager.Play(Sfx.Denied, 1f, 0f); return false; }
        Hearts -= cost;
        AudioManager.Play(Sfx.Upgrade, 1f, 0f);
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
