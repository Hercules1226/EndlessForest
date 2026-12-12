using UnityEngine;

// 10웨이브마다 나오는 보스의 특수 패턴
// 평소에는 Enemy가 그대로 쫓아가며 때리고, 일정 시간마다 아래 패턴 중 하나를 씀
//   돌진: 잠깐 멈춰 노려본 뒤 플레이어 쪽으로 빠르게 달려듦
//   내려찍기: 제자리에서 힘을 모은 뒤 주변을 넓게 내려침
// 체력이 절반 아래로 떨어지면 분노: 패턴을 더 자주 쓰고 부하 몬스터를 불러냄
[RequireComponent(typeof(Enemy))]
public class Boss : MonoBehaviour
{
    [Header("패턴 주기")]
    public float skillCooldown = 4.5f;
    [Tooltip("분노 상태일 때 패턴 주기 배율")] public float enragedCooldownMultiplier = 0.6f;

    [Header("돌진")]
    public float chargeWindup = 0.8f;
    public float chargeSpeed = 14f;
    public float chargeDuration = 0.55f;
    public float chargeDamageMultiplier = 1.5f;

    [Header("내려찍기")]
    public float slamWindup = 1.0f;
    public float slamRadius = 4.5f;
    public float slamDamageMultiplier = 1.8f;

    [Header("분노")]
    [Range(0f, 1f)] public float enrageAt = 0.5f;
    public int summonCount = 4;

    [Header("처치 보상")]
    public int heartDrops = 5;

    enum State { Chase, ChargeWindup, Charging, SlamWindup }

    Enemy enemy;
    CharacterAnimator anim;
    State state = State.Chase;
    float stateTimer;
    float cooldown = 3f;
    bool enraged;
    bool chargeHit;
    Vector3 chargeDir;
    float baseDamage;
    float pulseTimer;

    public float ArenaHalfSize { get; set; } = 23f;

    public void Setup(float contactDamage)
    {
        baseDamage = contactDamage;
    }

    void Awake()
    {
        enemy = GetComponent<Enemy>();
        anim = GetComponent<CharacterAnimator>();
    }

    void Start()
    {
        enemy.Health.OnChanged += OnHpChanged;
        enemy.Health.OnDeath += OnDeath;
    }

    void OnHpChanged(float current, float max)
    {
        if (enraged || max <= 0f || current / max > enrageAt || enemy.IsDead) return;
        enraged = true;
        HitEffect.Spawn(transform.position, 3f, new Color(1f, 0.3f, 0.2f));
        if (WaveManager.Instance != null) WaveManager.Instance.SpawnMinions(summonCount, transform.position);
    }

    void OnDeath()
    {
        enemy.HoldMovement = false;
        HitEffect.Spawn(transform.position, 5f, new Color(1f, 0.85f, 0.3f));
        AudioManager.Play(Sfx.BossDie, 1f, 0f);
        AudioManager.Music(MusicTrack.Battle);
        // 보스 보상: 하트를 주변에 여러 개 떨어뜨림
        for (int i = 0; i < heartDrops; i++)
        {
            Vector2 c = Random.insideUnitCircle * 2f;
            GameManager.Instance.TryDropHeal(transform.position + new Vector3(c.x, 0f, c.y), 1f);
        }
    }

    void Update()
    {
        if (enemy.IsDead || GameManager.Instance.State != GameState.Playing || !enemy.SpawnFinished) return;
        var player = PlayerController.Instance;
        if (player == null) return;

        Vector3 toPlayer = player.transform.position - transform.position;
        toPlayer.y = 0f;

        switch (state)
        {
            case State.Chase:
                cooldown -= Time.deltaTime;
                if (cooldown <= 0f) StartSkill(toPlayer);
                break;

            case State.ChargeWindup:
                // 노려보는 동안 플레이어 쪽으로 몸을 돌리고, 바닥에 경고 파동 표시
                if (toPlayer.sqrMagnitude > 0.01f)
                {
                    chargeDir = toPlayer.normalized;
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(chargeDir), 12f * Time.deltaTime);
                }
                Pulse(transform.position + chargeDir * 2f, 1.2f, new Color(1f, 0.5f, 0.2f));
                if ((stateTimer -= Time.deltaTime) <= 0f)
                {
                    state = State.Charging;
                    stateTimer = chargeDuration;
                    chargeHit = false;
                    AudioManager.Play(Sfx.BossCharge);
                    if (anim != null && anim.HasAnimator) anim.SetSpeed(1f);
                }
                break;

            case State.Charging:
                Vector3 p = transform.position + chargeDir * chargeSpeed * Time.deltaTime;
                p.x = Mathf.Clamp(p.x, -ArenaHalfSize, ArenaHalfSize);
                p.z = Mathf.Clamp(p.z, -ArenaHalfSize, ArenaHalfSize);
                transform.position = p;
                if (!chargeHit && toPlayer.magnitude < enemy.contactRange)
                {
                    chargeHit = true;
                    if (anim != null && anim.HasAnimator) anim.Attack(1.2f);
                    player.Health.TakeDamage(baseDamage * chargeDamageMultiplier,
                        new DamageInfo(enemy.DisplayName, DamageKind.BossCharge, true));
                }
                if ((stateTimer -= Time.deltaTime) <= 0f) EndSkill();
                break;

            case State.SlamWindup:
                Pulse(transform.position, slamRadius, new Color(1f, 0.25f, 0.2f));
                if ((stateTimer -= Time.deltaTime) <= 0f)
                {
                    if (anim != null && anim.HasAnimator) anim.Attack(1.5f);
                    HitEffect.Spawn(transform.position, slamRadius, new Color(1f, 0.9f, 0.6f));
                    AudioManager.Play(Sfx.BossSlam);
                    if (toPlayer.magnitude <= slamRadius)
                        player.Health.TakeDamage(baseDamage * slamDamageMultiplier,
                            new DamageInfo(enemy.DisplayName, DamageKind.BossSlam, true));
                    EndSkill();
                }
                break;
        }
    }

    void StartSkill(Vector3 toPlayer)
    {
        enemy.HoldMovement = true;
        if (anim != null && anim.HasAnimator) anim.SetSpeed(0f);
        pulseTimer = 0f;
        // 멀리 있으면 돌진, 가까우면 내려찍기를 더 자주 씀
        bool far = toPlayer.magnitude > slamRadius * 1.2f;
        if (Random.value < (far ? 0.75f : 0.25f))
        {
            state = State.ChargeWindup;
            stateTimer = chargeWindup * (enraged ? 0.75f : 1f);
            chargeDir = toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : transform.forward;
        }
        else
        {
            state = State.SlamWindup;
            stateTimer = slamWindup * (enraged ? 0.8f : 1f);
        }
    }

    void EndSkill()
    {
        state = State.Chase;
        enemy.HoldMovement = false;
        cooldown = skillCooldown * (enraged ? enragedCooldownMultiplier : 1f) * Random.Range(0.8f, 1.2f);
    }

    // 패턴을 준비하는 동안 짧은 간격으로 경고 파동을 띄움
    void Pulse(Vector3 pos, float radius, Color color)
    {
        if ((pulseTimer -= Time.deltaTime) > 0f) return;
        pulseTimer = 0.25f;
        HitEffect.Spawn(pos, radius, color);
    }
}
