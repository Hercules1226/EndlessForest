using System.Collections.Generic;
using UnityEngine;

// 칼 모델에 붙어서, 휘두르는 동안 칼날이 실제로 지나간 자리에 닿은 몬스터를 때림
public class MeleeWeapon : MonoBehaviour
{
    [Tooltip("칼날이 시작되는 지점(손잡이 쪽)")] public Transform bladeBase;
    [Tooltip("칼끝")] public Transform bladeTip;
    [Tooltip("칼날 두께. 클수록 판정이 넉넉해짐")] public float bladeRadius = 0.3f;
    [Tooltip("휘두를 때 보이는 칼 궤적 이펙트")] public TrailRenderer slashTrail;
    [Tooltip("씬 뷰에 칼날 판정 범위 표시")] public bool drawGizmos = true;

    readonly HashSet<Enemy> hitThisSwing = new HashSet<Enemy>(); // 한 번 휘두를 때 같은 적은 한 번만
    Transform owner;
    float activeTimer, damage, knockback;
    Vector3 prevBase, prevTip;

    public bool IsSwinging => activeTimer > 0f;

    // 궤적 색을 지정해서 휘두르기 (콤보 단계마다 색을 다르게)
    public void Swing(Transform owner, float damage, float knockback, float duration, Color trailTint)
    {
        if (slashTrail != null)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(trailTint, 1f) },
                      new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            slashTrail.colorGradient = g;
        }
        Swing(owner, damage, knockback, duration);
    }

    // 판정 시작: duration초 동안 칼날 판정이 켜짐
    public void Swing(Transform owner, float damage, float knockback, float duration)
    {
        this.owner = owner;
        this.damage = damage;
        this.knockback = knockback;
        activeTimer = duration;
        hitThisSwing.Clear();
        prevBase = bladeBase.position;
        prevTip = bladeTip.position;
        if (slashTrail != null) { slashTrail.Clear(); slashTrail.emitting = true; }
    }

    // 애니메이션이 적용된 '뒤'의 칼 위치를 써야 하므로 LateUpdate에서 검사
    void LateUpdate()
    {
        if (activeTimer <= 0f) return;
        activeTimer -= Time.deltaTime;

        Vector3 b = bladeBase.position;
        Vector3 t = bladeTip.position;
        foreach (var e in new List<Enemy>(Enemy.All))
        {
            if (hitThisSwing.Contains(e)) continue;
            if (!SweptBladeTouches(e, b, t)) continue;
            hitThisSwing.Add(e);
            Vector3 push = e.transform.position - owner.position; // 전사 → 몬스터 방향으로 밀어냄
            e.TakeHit(damage, push, knockback);
        }
        prevBase = b;
        prevTip = t;

        if (activeTimer <= 0f && slashTrail != null) slashTrail.emitting = false;
    }

    // 지난 프레임 칼 위치 → 이번 프레임 칼 위치 사이를 잘게 나눠 검사
    // (칼이 빨리 움직여 한 프레임에 적을 건너뛰어도 놓치지 않도록)
    bool SweptBladeTouches(Enemy e, Vector3 b, Vector3 t)
    {
        const int steps = 4;   // 시간 방향으로 나누는 수
        const int points = 5;  // 칼날 길이 방향으로 나누는 수
        Vector3 c = e.transform.position;
        float reach = e.BodyRadius + bladeRadius;
        float top = c.y + e.bodyHeight + bladeRadius;

        for (int s = 0; s <= steps; s++)
        {
            float k = (float)s / steps;
            Vector3 sb = Vector3.Lerp(prevBase, b, k);
            Vector3 st = Vector3.Lerp(prevTip, t, k);
            for (int i = 0; i < points; i++)
            {
                Vector3 p = Vector3.Lerp(sb, st, (float)i / (points - 1));
                if (p.y > top) continue;          // 몬스터 머리 위로 지나간 칼은 무시
                Vector3 d = p - c;
                d.y = 0f;
                if (d.sqrMagnitude <= reach * reach) return true;
            }
        }
        return false;
    }

    void OnDrawGizmos()
    {
        if (!drawGizmos || bladeBase == null || bladeTip == null) return;
        Gizmos.color = IsSwinging ? Color.red : Color.yellow;
        Gizmos.DrawLine(bladeBase.position, bladeTip.position);
        Gizmos.DrawWireSphere(bladeBase.position, bladeRadius);
        Gizmos.DrawWireSphere(bladeTip.position, bladeRadius);
    }
}
