using System;
using UnityEngine;

// 플레이어와 몬스터가 함께 쓰는 체력 컴포넌트
public class Health : MonoBehaviour
{
    public float maxHp = 100f;
    public float CurrentHp { get; private set; }
    public bool IsDead { get; private set; }
    public bool Invulnerable { get; set; } // true면 피해를 받지 않음 (대시 무적 등)

    public event Action<float, float> OnChanged; // (현재 체력, 최대 체력)
    public event Action OnDeath;

    Transform model;
    Vector3 modelBaseScale = Vector3.one;
    float hitPunch;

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
        OnChanged?.Invoke(CurrentHp, maxHp);
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || Invulnerable) return;
        CurrentHp = Mathf.Max(0f, CurrentHp - amount);
        hitPunch = 1f;
        OnChanged?.Invoke(CurrentHp, maxHp);
        if (CurrentHp <= 0f)
        {
            IsDead = true;
            OnDeath?.Invoke();
        }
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
        // 맞으면 살짝 커졌다가 돌아오는 연출
        if (model == null || hitPunch <= 0f) return;
        hitPunch = Mathf.Max(0f, hitPunch - Time.deltaTime * 6f);
        model.localScale = modelBaseScale * (1f + 0.25f * hitPunch);
    }
}
