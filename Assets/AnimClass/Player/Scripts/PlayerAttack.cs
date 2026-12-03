using UnityEngine;

/// <summary>
/// 플레이어 공격 판정 스크립트
///
/// [동작 방식]
///   1. 펀치 애니메이션에 넣어 둔 "애니메이션 이벤트"가
///      주먹이 가장 멀리 뻗는 순간(약 0.36초)에 OnPunchHit()을 호출한다.
///   2. 그 순간 오른손 위치에 보이지 않는 구(공격 범위)를 만들고,
///      그 안에 들어온 좀비에게 데미지를 준다.
///
/// [포인트]
///   - 공격 버튼을 누른 순간이 아니라 "주먹이 닿는 순간"에 판정해야 자연스럽다.
///   - 애니메이션 이벤트는 Animator와 같은 오브젝트(Player)에 있는 스크립트의 함수만 부를 수 있다.
/// </summary>
[RequireComponent(typeof(Animator))]
public class PlayerAttack : MonoBehaviour
{
    [Header("공격")]
    [Tooltip("한 번 맞힐 때 주는 데미지")]
    public int damage = 1;

    [Tooltip("공격 범위(구)의 반지름 (m)")]
    public float hitRadius = 0.6f;

    [Tooltip("맞으면 뒤로 밀려나는 거리 (m)")]
    public float knockbackDistance = 0.4f;

    Animator animator;
    Transform rightHand;   // 공격 범위의 중심이 되는 오른손 뼈

    void Start()
    {
        animator = GetComponent<Animator>();

        // Humanoid 아바타 덕분에 뼈 이름을 몰라도 "오른손"을 바로 찾을 수 있다.
        rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
    }

    /// <summary>
    /// 펀치 애니메이션 이벤트가 호출하는 함수.
    /// 이름이 이벤트에 적힌 "OnPunchHit"과 똑같아야 한다.
    /// </summary>
    public void OnPunchHit()
    {
        Vector3 hitCenter = GetHitCenter();

        // OverlapSphere: 구 안에 들어온 모든 Collider를 찾아 준다.
        Collider[] hits = Physics.OverlapSphere(hitCenter, hitRadius);

        foreach (Collider hit in hits)
        {
            // 맞은 오브젝트(또는 그 부모)에 ZombieHealth가 있는지 확인
            ZombieHealth zombie = hit.GetComponentInParent<ZombieHealth>();
            if (zombie != null)
            {
                zombie.TakeDamage(damage, transform.position, knockbackDistance);
            }
        }
    }

    Vector3 GetHitCenter()
    {
        if (rightHand != null) return rightHand.position;

        // 혹시 손을 못 찾으면 캐릭터 앞쪽 가슴 높이를 사용
        return transform.position + transform.forward * 0.8f + Vector3.up * 1.2f;
    }

    // Scene 창에서 Player를 선택하면 공격 범위를 빨간 구로 보여 준다. (게임 화면에는 안 보임)
    void OnDrawGizmosSelected()
    {
        Animator a = GetComponent<Animator>();
        Transform hand = a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.RightHand) : null;
        Vector3 center = hand != null ? hand.position : transform.position + transform.forward * 0.8f + Vector3.up * 1.2f;

        Gizmos.color = new Color(1f, 0f, 0f, 0.4f);
        Gizmos.DrawWireSphere(center, hitRadius);
    }
}
