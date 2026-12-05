using System;
using UnityEngine;

// 플레이어와 몬스터가 함께 쓰는 체력 컴포넌트
public class Health : MonoBehaviour
{
    public float maxHp = 100f;
    public float CurrentHp { get; private set; }
    public bool IsDead { get; private set; }
    public bool Invulnerable { get; set; } // true면 피해를 받지 않음 (대시 무적 등)
    public bool IsInvulnerable => Invulnerable || invulnTimer > 0f;

    // 체력이 0이 되는 순간 불림. true를 돌려주면 죽지 않음 (황금 하트 등)
    // 살려 줄 때는 이 안에서 Heal 등으로 체력을 채워 줘야 함
    public Func<bool> DeathSaver;

    public event Action<float, float> OnChanged; // (현재 체력, 최대 체력)
    public event Action OnDeath;

    Transform model;
    Vector3 modelBaseScale = Vector3.one;
    float hitPunch;
    float invulnTimer;

    void Awake()
    {
        CurrentHp = maxHp;
        model = transform.Find("Model");
        if (model != null) modelBaseScale = model.localScale;
    }

    public void Init(float hp)
    {
        maxHp = hp;
        CurrentHp = hp;
        IsDead = false;
        invulnTimer = 0f;
        OnChanged?.Invoke(CurrentHp, maxHp);
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || IsInvulnerable) return;
        CurrentHp = Mathf.Max(0f, CurrentHp - amount);
        hitPunch = 1f;
        OnChanged?.Invoke(CurrentHp, maxHp);
        if (CurrentHp <= 0f)
        {
            if (DeathSaver != null && DeathSaver()) return; // 구원받음
            IsDead = true;
            OnDeath?.Invoke();
        }
    }

    // 잠깐 동안 피해를 받지 않음 (대시 무적과 따로 계산되어 서로 덮어쓰지 않음)
    public void GrantInvulnerability(float seconds)
    {
        invulnTimer = Mathf.Max(invulnTimer, seconds);
    }

    // 최대 체력 변경. healGained가 true면 늘어난 만큼 현재 체력도 채움
    public void SetMaxHp(float newMax, bool healGained = true)
    {
        float gained = newMax - maxHp;
        maxHp = Mathf.Max(1f, newMax);
        if (healGained && gained > 0f && !IsDead) CurrentHp += gained;
        CurrentHp = Mathf.Min(CurrentHp, maxHp);
        OnChanged?.Invoke(CurrentHp, maxHp);
    }

    // 체력 회복 (최대 체력을 넘지 않음)
    public void Heal(float amount)
    {
        if (IsDead) return;
        CurrentHp = Mathf.Min(maxHp, CurrentHp + amount);
        OnChanged?.Invoke(CurrentHp, maxHp);
    }

    void Update()
    {
        if (invulnTimer > 0f) invulnTimer -= Time.deltaTime;

        // 맞으면 살짝 커졌다가 돌아오는 연출
        if (model == null || hitPunch <= 0f) return;
        hitPunch = Mathf.Max(0f, hitPunch - Time.deltaTime * 6f);
        model.localScale = modelBaseScale * (1f + 0.25f * hitPunch);
    }
}
