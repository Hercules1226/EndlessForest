using UnityEngine;

// 멀리서 화살을 쏘는 몬스터 (해골 궁수)
// 사거리 밖에서는 Enemy가 그대로 쫓아가고, 사거리 안에 들어오면 멈춰서 조준 → 발사를 반복함
// 플레이어가 너무 가까이 오면 뒤로 물러나며 거리를 벌림
// 화살 피해량은 EnemyData의 contactDamage를 그대로 씀
[RequireComponent(typeof(Enemy))]
public class RangedEnemy : MonoBehaviour
{
    [Header("거리")]
    [Tooltip("플레이어가 이 거리 안에 있으면 멈춰서 쏨")] public float attackRange = 9f;
    [Tooltip("플레이어가 이 거리보다 가까우면 뒤로 물러남")] public float retreatDistance = 4f;
    [Tooltip("물러나는 속도 (이동 속도에 곱하는 배율)")] public float retreatSpeedMultiplier = 0.8f;

    [Header("발사")]
    public GameObject projectilePrefab;
    public float projectileSpeed = 11f;
    [Tooltip("화살이 날아가는 최대 거리")] public float projectileRange = 14f;
    [Tooltip("발사 간격(초)")] public float fireCooldown = 2.2f;
    [Tooltip("활시위를 당기는 시간(초). 이 동안 멈춰서 플레이어를 노려봄")] public float aimTime = 0.6f;
    [Tooltip("화살이 나가는 높이")] public float muzzleHeight = 0.9f;
    [Tooltip("조준할 때 바닥에 표시되는 경고 색")] public Color aimColor = new Color(1f, 0.4f, 0.2f);

    Enemy enemy;
    CharacterAnimator anim;
    float cooldown;
    float aimTimer;
    bool aiming;

    bool Animated => anim != null && anim.HasAnimator;

    void Awake()
    {
        enemy = GetComponent<Enemy>();
        anim = GetComponent<CharacterAnimator>();
        cooldown = Random.Range(0.6f, 1.2f);   // 여러 마리가 동시에 쏘지 않도록 처음 간격을 흩어 둠
    }

    void Update()
    {
        if (enemy.IsDead || GameManager.Instance.State != GameState.Playing || !enemy.SpawnFinished) return;
        var player = PlayerController.Instance;
        if (player == null) return;

        // 맞아서 밀리거나 경직된 동안에는 조준이 끊기고 Enemy의 넉백 처리에 맡김
        if (enemy.IsStunned)
        {
            aiming = false;
            enemy.HoldMovement = false;
            return;
        }

        Vector3 toPlayer = player.transform.position - transform.position;
        toPlayer.y = 0f;
        float distance = toPlayer.magnitude;
        Vector3 dir = distance > 0.01f ? toPlayer / distance : transform.forward;

        if (!aiming && distance > attackRange)
        {
            // 사거리 밖: Enemy가 쫓아가게 둠
            enemy.HoldMovement = false;
            return;
        }

        // 사거리 안: 직접 움직임을 맡음 (Enemy의 추적·접촉 공격은 멈춤)
        enemy.HoldMovement = true;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 10f * Time.deltaTime);

        bool moving = false;
        if (!aiming && distance < retreatDistance)
        {
            Vector3 p = transform.position - dir * enemy.MoveSpeed * retreatSpeedMultiplier * Time.deltaTime;
            float limit = enemy.arenaHalfSize;
            p.x = Mathf.Clamp(p.x, -limit, limit);
            p.z = Mathf.Clamp(p.z, -limit, limit);
            transform.position = p;
            moving = true;
        }
        if (Animated) anim.SetSpeed(moving ? 1f : 0f);

        if (aiming)
        {
            if ((aimTimer -= Time.deltaTime) <= 0f)
            {
                aiming = false;
                Shoot(dir);
                cooldown = fireCooldown * Random.Range(0.85f, 1.15f);
            }
            return;
        }

        cooldown -= Time.deltaTime;
        if (cooldown <= 0f)
        {
            aiming = true;
            aimTimer = aimTime;
            if (Animated) anim.Attack(1f);
            HitEffect.Spawn(transform.position + dir * 0.8f, 0.5f, aimColor);
        }
    }

    void Shoot(Vector3 dir)
    {
        if (projectilePrefab == null) return;
        float scale = transform.localScale.y;
        Vector3 spawnPos = transform.position + Vector3.up * muzzleHeight * scale + dir * 0.6f * scale;
        AudioManager.Play(Sfx.EnemyShoot, 0.7f, 0.1f);
        GameObject go = Instantiate(projectilePrefab, spawnPos, Quaternion.LookRotation(dir));
        float damage = enemy.Data != null ? enemy.ContactDamage : 10f;
        go.GetComponent<EnemyProjectile>().Launch(dir, projectileRange, damage, projectileSpeed,
            new DamageInfo(enemy.DisplayName, DamageKind.Arrow, enemy.IsBoss));
    }
}
