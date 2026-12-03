using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 좀비 체력 + 피격 · 사망 · 리스폰 스크립트
///
/// [흐름]
///   맞음 → HP 감소 → (HP 남음) 맞는 애니메이션 + 뒤로 밀림 + AI에게 알림(잠깐 멈춤)
///                  → (HP 0)   쓰러지는 애니메이션 + AI 정지 → 5초 뒤 처음 자리에서 다시 등장
/// </summary>
[RequireComponent(typeof(Animator))]
public class ZombieHealth : MonoBehaviour
{
    [Header("체력")]
    [Tooltip("최대 체력. 데미지 1 기준으로 몇 대 맞으면 죽는지와 같다.")]
    public int maxHP = 5;

    [Header("넉백")]
    [Tooltip("밀려나는 데 걸리는 시간 (초). 맞는 애니메이션에서 몸이 젖혀지는 구간과 맞춘 값이다.")]
    public float knockbackDuration = 0.2f;

    [Header("리스폰")]
    [Tooltip("쓰러진 뒤 다시 나타날 때까지의 시간 (초)")]
    public float respawnDelay = 5f;

    [Header("HP 바 (선택)")]
    public ZombieHealthBar healthBar;

    // 애니메이터 파라미터와 상태 이름 (Zombie_Animator와 같아야 함)
    const string HitParam = "Hit";
    const string DieParam = "Die";
    const string AttackParam = "Attack";
    const string LocomotionState = "Locomotion";

    int currentHP;
    bool isDead;
    Coroutine knockbackRoutine;
    Coroutine respawnRoutine;

    Animator animator;
    NavMeshAgent agent;   // 있으면 넉백을 길찾기와 충돌 없이 처리
    ZombieAI ai;          // 있으면 맞거나 쓰러졌을 때 알려 줌
    Collider[] colliders;

    Vector3 spawnPosition;
    Quaternion spawnRotation;

    void Start()
    {
        animator = GetComponent<Animator>();
        animator.applyRootMotion = false;
        agent = GetComponent<NavMeshAgent>();
        ai = GetComponent<ZombieAI>();
        colliders = GetComponentsInChildren<Collider>();

        spawnPosition = transform.position;
        spawnRotation = transform.rotation;

        currentHP = maxHP;
        UpdateHealthBar();
    }

    /// <summary>
    /// 플레이어가 공격했을 때 호출된다.
    /// </summary>
    public void TakeDamage(int damage, Vector3 attackerPosition, float knockbackDistance)
    {
        if (isDead) return;

        currentHP = Mathf.Max(currentHP - damage, 0);
        UpdateHealthBar();

        LookAt(attackerPosition);

        if (currentHP <= 0)
        {
            Die();
        }
        else
        {
            animator.SetTrigger(HitParam);
            if (ai != null) ai.OnHit();

            if (knockbackRoutine != null) StopCoroutine(knockbackRoutine);
            knockbackRoutine = StartCoroutine(Knockback(attackerPosition, knockbackDistance));
        }
    }

    void Die()
    {
        isDead = true;
        animator.SetTrigger(DieParam);
        if (ai != null) ai.OnDie();

        SetCollidersEnabled(false);
        if (healthBar != null) healthBar.gameObject.SetActive(false);

        respawnRoutine = StartCoroutine(RespawnAfterDelay());
    }

    IEnumerator RespawnAfterDelay()
    {
        yield return new WaitForSeconds(respawnDelay);
        ResetZombie();
    }

    /// <summary>
    /// 처음 자리, 처음 체력으로 되돌린다.
    /// 리스폰할 때와, 플레이어가 부활할 때(PlayerHealth) 호출된다.
    /// </summary>
    public void ResetZombie()
    {
        if (respawnRoutine != null) { StopCoroutine(respawnRoutine); respawnRoutine = null; }
        if (knockbackRoutine != null) { StopCoroutine(knockbackRoutine); knockbackRoutine = null; }

        if (agent != null) agent.enabled = false;   // 위치를 옮기는 동안 길찾기를 잠깐 끔
        transform.SetPositionAndRotation(spawnPosition, spawnRotation);

        currentHP = maxHP;
        isDead = false;

        animator.ResetTrigger(HitParam);
        animator.ResetTrigger(DieParam);
        animator.ResetTrigger(AttackParam);
        animator.Play(LocomotionState, 0, 0f);

        SetCollidersEnabled(true);
        if (healthBar != null) healthBar.gameObject.SetActive(true);
        UpdateHealthBar();

        if (ai != null) ai.OnRespawn();
        else if (agent != null) agent.enabled = true;
    }

    /// <summary>
    /// 코루틴: 공격 반대 방향으로 밀려난다. (Ease Out: 처음엔 빠르게, 끝엔 천천히)
    /// </summary>
    IEnumerator Knockback(Vector3 attackerPosition, float distance)
    {
        Vector3 direction = transform.position - attackerPosition;
        direction.y = 0f;
        direction.Normalize();

        float elapsed = 0f;
        float movedSoFar = 0f;

        while (elapsed < knockbackDuration && !isDead)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / knockbackDuration);

            float eased = 1f - (1f - t) * (1f - t);

            // 이번 프레임에 더 밀려나야 하는 거리
            float step = distance * eased - movedSoFar;
            movedSoFar += step;

            // NavMeshAgent가 있으면 agent.Move로 움직여야 길찾기와 위치가 어긋나지 않는다.
            if (agent != null && agent.enabled) agent.Move(direction * step);
            else transform.position += direction * step;

            yield return null;
        }
    }

    void LookAt(Vector3 target)
    {
        Vector3 direction = target - transform.position;
        direction.y = 0f;
        if (direction != Vector3.zero) transform.rotation = Quaternion.LookRotation(direction);
    }

    void SetCollidersEnabled(bool enabled)
    {
        foreach (Collider c in colliders) c.enabled = enabled;
    }

    void UpdateHealthBar()
    {
        if (healthBar != null) healthBar.SetRatio((float)currentHP / maxHP);
    }
}
