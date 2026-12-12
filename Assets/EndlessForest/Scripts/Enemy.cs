using System.Collections.Generic;
using UnityEngine;

// 플레이어를 쫓아가 닿으면 피해를 주는 몬스터
[RequireComponent(typeof(Health))]
public class Enemy : MonoBehaviour
{
    // 살아 있는 몬스터 목록 (쓰러지는 중인 몬스터는 빠짐)
    public static readonly List<Enemy> All = new List<Enemy>();

    [Tooltip("애니메이션이 없을 때 통통 튀며 이동할지")] public bool hops;
    [Tooltip("플레이어가 이 거리 안에 있으면 공격")] public float contactRange = 1.1f;
    [Tooltip("몸 높이 (칼이 이보다 높이 지나가면 안 맞음)")] public float bodyHeight = 1.2f;
    [Tooltip("등장 연출 동안 움직이지 않는 시간(초)")] public float spawnDuration = 0f;
    [Tooltip("쓰러지는 연출 후 사라지기까지 시간(초)")] public float deathDuration = 0f;
    [Tooltip("쓰러진 뒤 서서히 투명해지며 사라지는 시간(초)")] public float fadeDuration = 0.8f;

    [Header("넉백")]
    [Tooltip("밀려나는 속도가 줄어드는 빠르기. 클수록 짧게 밀림")] public float knockbackDamping = 8f;
    [Tooltip("이 속도보다 빠르게 밀려나는 동안은 '밀리는 중'으로 봄")] public float stunSpeed = 1.5f;
    public float arenaHalfSize = 24f;

    public EnemyData Data { get; private set; }
    public Health Health { get; private set; }
    public float BodyRadius => contactRange * 0.45f;
    public bool IsBoss { get; private set; }
    public bool IsDead => dead;
    // true면 추적·접촉 공격을 멈춤 (보스가 돌진·내려찍기 같은 패턴을 직접 움직일 때)
    public bool HoldMovement { get; set; }

    public bool SpawnFinished => spawnTimer <= 0f;
    // 넉백으로 밀리는 중이거나 경직 중인지 (원거리 몬스터가 조준을 끊을 때 씀)
    public bool IsStunned => knockVelocity.magnitude > stunSpeed || stunTimer > 0f;
    public float MoveSpeed => moveSpeed;
    // 레벨 난이도까지 반영한 공격력 (접촉·화살·보스 패턴 모두 이 값을 기준으로 함)
    public float ContactDamage => contactDamage;
    public string DisplayName => Data != null ? Data.displayName : (IsBoss ? "보스" : "몬스터");

    float moveSpeed;
    float contactDamage;
    float attackTimer;
    float spawnTimer;
    float hopSeed;
    bool dead;
    Vector3 knockVelocity;
    float stunTimer;   // 넉백이 끝난 뒤 남은 경직 시간
    Transform model;
    CharacterAnimator anim;

    bool Animated => anim != null && anim.HasAnimator;

    void Awake()
    {
        Health = GetComponent<Health>();
        anim = GetComponent<CharacterAnimator>();
        model = transform.Find("Model");
        hopSeed = Random.value * 10f;
    }

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public void Setup(EnemyData data, float hpMultiplier, float speedMultiplier, float damageMultiplier = 1f)
    {
        Data = data;
        moveSpeed = data.moveSpeed * speedMultiplier;
        contactDamage = data.contactDamage * damageMultiplier;
        spawnTimer = spawnDuration;
        attackTimer = 0.5f;
        Health.Init(data.maxHp * hpMultiplier);
        Health.OnDeath += Die;
        Health.OnChanged += (current, max) => { if (!dead && current < max && Animated) anim.Hit(); };
    }

    // 보스로 만들기: 몸 크기와 공격·피격 범위를 함께 키움
    public void MakeBoss(float scale)
    {
        IsBoss = true;
        transform.localScale *= scale;
        contactRange *= scale;
        bodyHeight *= scale;
    }

    // 공격에 맞았을 때: 피해 + 넉백. 모든 플레이어 공격은 이 함수를 통해 들어옴
    public void TakeHit(float damage, Vector3 direction, float force)
    {
        if (dead) return;
        Knockback(direction, force);

        // 하트 업그레이드: 공격력 배율 + 치명타 (맞는 몬스터마다 따로 굴림)
        bool critical = false;
        if (HeartUpgrades.Instance != null) damage = HeartUpgrades.Instance.RollDamage(damage, out critical);
        if (critical)
        {
            knockVelocity *= 1.5f;
            HitEffect.Spawn(transform.position, 0.9f, new Color(1f, 0.75f, 0.2f));
            DamagePopup.Spawn(transform.position + Vector3.up * (bodyHeight + 0.6f), damage, true);
        }
        AudioManager.Play(critical ? Sfx.Crit : Sfx.Hit);
        Health.TakeDamage(damage);
    }

    // 피해 없이 밀쳐내고 잠깐 경직시키기 (황금 하트 부활 충격파 등)
    public void Knockback(Vector3 direction, float force)
    {
        if (dead) return;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) direction = -transform.forward;
        float resist = Data != null ? Data.knockbackResistance : 0f;
        knockVelocity = direction.normalized * force * (1f - resist);
        stunTimer = Data != null ? Data.hitStunTime : 0.3f;
        attackTimer = Mathf.Max(attackTimer, stunTimer + 0.2f); // 경직이 풀리자마자 바로 때리지 않도록
    }

    void Update()
    {
        // 넉백은 쓰러지는 중에도 적용 (맞고 날아가며 쓰러지도록)
        bool knocked = UpdateKnockback();
        // 경직 시간은 '밀려나는 게 끝난 뒤'부터 줄어듦 → 밀림 → 잠깐 멈춤 → 다시 추적
        if (!knocked && stunTimer > 0f) stunTimer -= Time.deltaTime;
        bool stunned = knocked || stunTimer > 0f;
        if (dead) return;

        var player = PlayerController.Instance;
        if (player == null || GameManager.Instance.State != GameState.Playing)
        {
            if (Animated) anim.SetSpeed(0f);
            return;
        }

        if (spawnTimer > 0f)
        {
            spawnTimer -= Time.deltaTime;
            return;
        }
        if (HoldMovement) return;

        Vector3 toPlayer = player.transform.position - transform.position;
        toPlayer.y = 0f;
        float distance = toPlayer.magnitude;
        Vector3 dir = distance > 0.01f ? toPlayer / distance : Vector3.zero;

        // 몬스터끼리 겹치지 않도록 서로 밀어내기
        Vector3 separation = Vector3.zero;
        foreach (var other in All)
        {
            if (other == this) continue;
            Vector3 away = transform.position - other.transform.position;
            away.y = 0f;
            float d = away.magnitude;
            float r = Mathf.Max(1f, BodyRadius + other.BodyRadius);   // 큰 보스와도 겹치지 않게
            if (d > 0.001f && d < r) separation += away / d * (1f - d / r) * (other.IsBoss && !IsBoss ? 2f : IsBoss ? 0.2f : 1f);
        }

        float speedFactor = 1f;
        if (hops && !Animated)
        {
            float wave = Mathf.Sin((Time.time + hopSeed) * 8f);
            speedFactor = Mathf.Clamp01(wave + 0.6f);
            if (model != null) model.localPosition = new Vector3(0f, Mathf.Max(0f, wave) * 0.3f, 0f);
        }

        // 경직 중에는 쫓아가지 않음
        bool chasing = !stunned && distance > contactRange * 0.8f;
        Vector3 velocity = separation * 3f;
        if (chasing) velocity += dir * moveSpeed * speedFactor;
        transform.position += velocity * Time.deltaTime;
        if (dir != Vector3.zero && !stunned)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 10f * Time.deltaTime);
        if (Animated) anim.SetSpeed(chasing ? 1f : 0f);

        attackTimer -= Time.deltaTime;
        if (!stunned && distance < contactRange && attackTimer <= 0f)
        {
            if (Animated) anim.Attack(1.2f);
            player.Health.TakeDamage(contactDamage, new DamageInfo(DisplayName, DamageKind.Contact, IsBoss));
            attackTimer = 1f;
        }
    }

    // 밀려나는 속도를 위치에 더하고 점점 줄임. 아직 밀리는 중인지 돌려줌
    bool UpdateKnockback()
    {
        if (knockVelocity.sqrMagnitude < 0.0025f) { knockVelocity = Vector3.zero; return false; }
        Vector3 p = transform.position + knockVelocity * Time.deltaTime;
        p.x = Mathf.Clamp(p.x, -arenaHalfSize, arenaHalfSize);
        p.z = Mathf.Clamp(p.z, -arenaHalfSize, arenaHalfSize);
        transform.position = p;
        knockVelocity *= Mathf.Exp(-knockbackDamping * Time.deltaTime);
        return knockVelocity.magnitude > stunSpeed;
    }

    void Die()
    {
        dead = true;
        All.Remove(this);
        GameManager.Instance.AddKill();
        GameManager.Instance.TryDropHeal(transform.position, Data != null ? Data.healDropChance : 0f);
        HitEffect.Spawn(transform.position, 1.1f, Color.white);
        if (!IsBoss) AudioManager.Play(Sfx.EnemyDie);
        if (Animated) anim.Die();
        // 쓰러지는 애니메이션이 끝나면 서서히 투명해진 뒤 삭제
        FadeOut.Begin(gameObject, Animated ? deathDuration : 0f, fadeDuration);
    }
}
