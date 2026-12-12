using UnityEngine;

// 몬스터가 쏘는 투사체: 곧게 날아가다가 플레이어에게 맞거나 최대 거리에 닿으면 사라짐
// 플레이어가 대시 무적 중이면 맞지 않고 그대로 통과함 (대시로 피할 수 있게)
public class EnemyProjectile : MonoBehaviour
{
    [Tooltip("플레이어에게 맞았다고 판정하는 거리")] public float hitRadius = 0.35f;
    [Tooltip("플레이어 몸 반지름")] public float playerRadius = 0.4f;
    [Tooltip("맞았을 때 이펙트 색")] public Color hitColor = new Color(1f, 0.35f, 0.25f);

    Vector3 direction;
    float remaining, damage, speed;
    bool launched;
    DamageInfo source;

    public void Launch(Vector3 direction, float maxDistance, float damage, float speed, DamageInfo source = default)
    {
        this.source = source;
        direction.y = 0f;
        this.direction = direction.normalized;
        remaining = maxDistance;
        this.damage = damage;
        this.speed = speed;
        transform.rotation = Quaternion.LookRotation(this.direction);
        launched = true;
    }

    void Update()
    {
        if (!launched) return;

        float step = speed * Time.deltaTime;
        transform.position += direction * step;
        remaining -= step;

        var player = PlayerController.Instance;
        if (player != null && !player.Health.IsDead && !player.Health.IsInvulnerable)
        {
            Vector3 d = player.transform.position - transform.position;
            d.y = 0f;
            if (d.magnitude <= hitRadius + playerRadius)
            {
                player.Health.TakeDamage(damage, source);
                HitEffect.Spawn(transform.position, 0.6f, hitColor);
                Destroy(gameObject);
                return;
            }
        }

        if (remaining <= 0f) Destroy(gameObject);
    }
}
