using System.Collections;
using UnityEngine;

/// <summary>
/// 플레이어 체력 · 피격 · 사망 · 부활 스크립트
///
/// [흐름]
///   좀비에게 맞음 → (구르는 중이거나 무적 시간이면 무시)
///                 → HP 감소 → (HP 남음) 움찔 + 밀려남 + 잠깐 무적
///                            → (HP 0)   쓰러짐 → 3초 뒤 처음 자리에서 부활, 좀비들도 처음 상태로
///
/// [무적 시간이 필요한 이유]
///   좀비 여러 마리에게 둘러싸이면 맞자마자 또 맞아서 아무것도 못 하고 쓰러진다.
///   맞은 직후 잠깐 무적을 주면 빠져나갈 기회가 생긴다.
/// </summary>
[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(AnimPlayerController))]
public class PlayerHealth : MonoBehaviour
{
    [Header("체력")]
    [Tooltip("최대 체력")]
    public int maxHP = 10;

    [Header("피격")]
    [Tooltip("맞은 뒤 다시 맞지 않는 시간 (초)")]
    public float invincibleDuration = 1f;

    [Tooltip("맞고 조작할 수 없는 시간 (초). 맞는 애니메이션이 회복 자세로 넘어가는 시점과 맞춘 값")]
    public float stunDuration = 0.5f;

    [Tooltip("밀려나는 거리 (m)")]
    public float knockbackDistance = 0.5f;

    [Tooltip("밀려나는 시간 (초). 맞는 애니메이션에서 몸이 숙여지는 구간과 맞춘 값")]
    public float knockbackDuration = 0.25f;

    [Header("부활")]
    [Tooltip("쓰러진 뒤 부활할 때까지의 시간 (초)")]
    public float respawnDelay = 3f;

    [Header("HP 바")]
    public PlayerHealthBar healthBar;

    // 애니메이터 파라미터와 상태 이름 (Ch44_Animator와 같아야 함)
    const string HitParam = "Hit";
    const string DieParam = "Die";
    const string LocomotionState = "Locomotion";

    int currentHP;
    bool isDead;
    float invincibleTimer;

    Vector3 spawnPosition;
    Quaternion spawnRotation;

    Animator animator;
    AnimPlayerController controller;
    CharacterController characterController;

    /// <summary>다른 스크립트(좀비 AI)가 플레이어가 쓰러졌는지 확인할 때 사용</summary>
    public bool IsDead { get { return isDead; } }

    void Start()
    {
        animator = GetComponent<Animator>();
        controller = GetComponent<AnimPlayerController>();
        characterController = GetComponent<CharacterController>();

        spawnPosition = transform.position;
        spawnRotation = transform.rotation;

        currentHP = maxHP;
        UpdateHealthBar();
    }

    void Update()
    {
        if (invincibleTimer > 0f) invincibleTimer -= Time.deltaTime;
    }

    /// <summary>
    /// 좀비의 공격이 닿았을 때 호출된다.
    /// </summary>
    public void TakeDamage(int damage, Vector3 attackerPosition)
    {
        if (isDead) return;                   // 이미 쓰러짐
        if (invincibleTimer > 0f) return;     // 방금 맞아서 무적
        if (controller.IsDashing()) return;   // 구르는 중에는 피함 (회피 무적)

        currentHP = Mathf.Max(currentHP - damage, 0);
        UpdateHealthBar();

        if (currentHP <= 0)
        {
            Die(attackerPosition);
        }
        else
        {
            invincibleTimer = invincibleDuration;
            animator.SetTrigger(HitParam);
            controller.OnHit(attackerPosition, knockbackDistance, knockbackDuration, stunDuration);
        }
    }

    void Die(Vector3 attackerPosition)
    {
        isDead = true;

        // 때린 쪽을 바라보고 뒤로 쓰러지도록
        Vector3 toAttacker = attackerPosition - transform.position;
        toAttacker.y = 0f;
        if (toAttacker != Vector3.zero) transform.rotation = Quaternion.LookRotation(toAttacker);

        controller.enabled = false;   // 조작 끄기
        animator.SetFloat("Speed", 0f);
        animator.SetTrigger(DieParam);

        StartCoroutine(RespawnAfterDelay());
    }

    IEnumerator RespawnAfterDelay()
    {
        yield return new WaitForSeconds(respawnDelay);

        // CharacterController가 켜져 있으면 위치를 바로 옮길 수 없어서 잠깐 끈다.
        characterController.enabled = false;
        transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        characterController.enabled = true;

        currentHP = maxHP;
        isDead = false;
        invincibleTimer = invincibleDuration;   // 부활 직후 잠깐 무적
        UpdateHealthBar();

        animator.ResetTrigger(HitParam);
        animator.ResetTrigger(DieParam);
        animator.Play(LocomotionState, 0, 0f);
        controller.enabled = true;

        // 좀비들도 처음 자리, 처음 체력으로 되돌린다.
        foreach (ZombieHealth zombie in FindObjectsByType<ZombieHealth>(FindObjectsSortMode.None))
        {
            zombie.ResetZombie();
        }
    }

    void UpdateHealthBar()
    {
        if (healthBar != null) healthBar.SetHP(currentHP, maxHP);
    }
}
