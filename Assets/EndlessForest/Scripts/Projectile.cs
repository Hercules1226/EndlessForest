using System.Collections.Generic;
using UnityEngine;

// 정해진 방향으로 곧게 날아가다가 적에게 맞거나 최대 거리에 닿으면 사라지는 투사체
public class Projectile : MonoBehaviour
{
    [Tooltip("적에게 맞았다고 판정하는 거리")] public float hitRadius = 0.5f;

    Vector3 direction;
    float remaining, damage, speed, aoeRadius, knockback;
    Color effectColor;
    bool launched;

    public void Launch(Vector3 direction, float maxDistance, float damage, float speed, float aoeRadius, float knockback, Color effectColor)
    {
        this.direction = direction.normalized;
        remaining = maxDistance;
        this.damage = damage;
        this.speed = speed;
        this.aoeRadius = aoeRadius;
        this.knockback = knockback;
        this.effectColor = effectColor;
        transform.rotation = Quaternion.LookRotation(this.direction);
        launched = true;
    }

    void Update()
    {
        if (!launched) return;

        float step = speed * Time.deltaTime;
        transform.position += direction * step;
        remaining -= step;

        Enemy hit = FindHitEnemy();
        if (hit != null) { Impact(hit); return; }

        if (remaining <= 0f)
        {
            if (aoeRadius > 0f) Impact(null);
            else Destroy(gameObject);
        }
    }

    Enemy FindHitEnemy()
    {
        foreach (var e in Enemy.All)
        {
            Vector3 d = e.transform.position - transform.position;
            d.y = 0f;
            if (d.magnitude <= hitRadius + e.BodyRadius) return e;
        }
        return null;
    }

    void Impact(Enemy direct)
    {
        Vector3 p = transform.position;
        p.y = 0f;
        if (aoeRadius > 0f)
        {
            // 마법: 폭발 중심에서 바깥쪽으로 밀어냄
            foreach (var e in new List<Enemy>(Enemy.All))
            {
                Vector3 d = e.transform.position - p;
                d.y = 0f;
                if (d.magnitude <= aoeRadius) e.TakeHit(damage, d, knockback);
            }
            HitEffect.Spawn(p, aoeRadius, effectColor);
        }
        else if (direct != null)
        {
            // 화살: 날아가던 방향으로 밀어냄
            direct.TakeHit(damage, direction, knockback);
        }
        Destroy(gameObject);
    }
}
