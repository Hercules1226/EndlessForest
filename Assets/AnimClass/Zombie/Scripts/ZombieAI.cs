using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 좀비 인공지능 — 상태 머신(State Machine)
///
/// [상태]
///   Idle   : 제자리 대기. 플레이어가 감지 거리 안에 들어오면 → Chase
///   Chase  : NavMesh로 길을 찾아 쫓아감. 공격 거리 안이면 → Attack, 너무 멀어지면 → Idle
///   Attack : 멈춰서 팔을 휘두름. 동작이 끝나면 → Chase
///   Hit    : 맞아서 잠깐 멈춤. 시간이 지나면 → Chase
///   Dead   : 쓰러짐. ZombieHealth가 부활시키면 → Idle
///
/// [핵심]
///   Animator의 상태 머신과 같은 생각을 코드로 만든 것이다.
///   "지금 어떤 상태인가"에 따라 Update에서 하는 일이 달라진다.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Animator))]
public class ZombieAI : MonoBehaviour
{
    public enum State { Idle, Chase, Attack, Hit, Dead }

    [Header("대상")]
    [Tooltip("쫓아갈 플레이어. 비워 두면 Player 태그로 자동으로 찾는다.")]
    public Transform player;

    [Header("거리 (m)")]
    [Tooltip("이 거리 안에 플레이어가 들어오면 쫓아가기 시작")]
    public float detectRange = 8f;

    [Tooltip("이 거리보다 멀어지면 쫓아가기를 포기")]
    public float loseRange = 15f;

    [Tooltip("이 거리 안이면 멈춰서 공격")]
    public float attackRange = 1.5f;

    [Header("공격")]
    [Tooltip("한 번 맞힐 때 주는 데미지")]
    public int damage = 1;

    [Tooltip("공격 동작 하나가 걸리는 시간 (초). 애니메이션 길이 ÷ 재생 배속")]
    public float attackDuration = 2f;

    [Tooltip("공격 범위(구)의 반지름 (m)")]
    public float attackHitRadius = 0.7f;

    [Header("피격")]
    [Tooltip("맞고 멈춰 있는 시간 (초)")]
    public float hitStunDuration = 1f;

    [Header("디버그 (읽기 전용)")]
    [SerializeField] State state = State.Idle;   // Inspector에서 지금 상태를 볼 수 있게

    const string SpeedParam = "Speed";
    const string AttackParam = "Attack";

    NavMeshAgent agent;
    Animator animator;
    Transform rightHand;
    PlayerHealth playerHealth;
    float stateTimer;   // 공격·피격 상태에서 남은 시간

    // =====================================================================
    //  Unity 이벤트 함수
    // =====================================================================

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();
        animator.applyRootMotion = false;
        rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);

        if (player == null)
        {
            GameObject found = GameObject.FindWithTag("Player");
            if (found != null) player = found.transform;
        }
        if (player != null) playerHealth = player.GetComponent<PlayerHealth>();

        ChangeState(State.Idle);
    }

    void Update()
    {
        if (player == null) return;

        // 지금 상태에 맞는 일만 한다.
        switch (state)
        {
            case State.Idle:   UpdateIdle();   break;
            case State.Chase:  UpdateChase();  break;
            case State.Attack: UpdateAttack(); break;
            case State.Hit:    UpdateHit();    break;
            case State.Dead:   break;          // 아무것도 안 함
        }

        // 실제 이동 속도를 애니메이터에 전달 → 블렌드 트리가 대기/걷기를 섞어 줌
        float speed = agent.enabled ? agent.velocity.magnitude : 0f;
        animator.SetFloat(SpeedParam, speed);
    }

    // =====================================================================
    //  상태별 행동
    // =====================================================================

    void UpdateIdle()
    {
        if (IsPlayerAlive() && DistanceToPlayer() <= detectRange)
        {
            ChangeState(State.Chase);
        }
    }

    void UpdateChase()
    {
        if (!IsPlayerAlive() || DistanceToPlayer() > loseRange)
        {
            ChangeState(State.Idle);
            return;
        }

        if (DistanceToPlayer() <= attackRange)
        {
            ChangeState(State.Attack);
            return;
        }

        // 목적지를 플레이어 위치로 → NavMesh가 장애물을 피하는 길을 찾아 준다.
        agent.SetDestination(player.position);
    }

    void UpdateAttack()
    {
        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f) ChangeState(State.Chase);
    }

    void UpdateHit()
    {
        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f) ChangeState(State.Chase);
    }

    /// <summary>
    /// 상태를 바꾸고, 새 상태가 시작될 때 한 번만 해야 하는 일을 한다.
    /// </summary>
    void ChangeState(State newState)
    {
        state = newState;

        switch (newState)
        {
            case State.Idle:
                StopMoving();
                break;

            case State.Chase:
                agent.isStopped = false;
                break;

            case State.Attack:
                StopMoving();
                FacePlayer();
                animator.SetTrigger(AttackParam);
                stateTimer = attackDuration;
                break;

            case State.Hit:
                StopMoving();
                animator.ResetTrigger(AttackParam);   // 공격하려던 걸 취소
                stateTimer = hitStunDuration;
                break;

            case State.Dead:
                StopMoving();
                animator.ResetTrigger(AttackParam);
                agent.enabled = false;   // 쓰러진 좀비는 길찾기에서 빠진다
                break;
        }
    }

    // =====================================================================
    //  다른 스크립트가 부르는 함수
    // =====================================================================

    /// <summary>ZombieHealth: 맞았을 때</summary>
    public void OnHit()
    {
        if (state == State.Dead) return;
        ChangeState(State.Hit);
    }

    /// <summary>ZombieHealth: 쓰러졌을 때</summary>
    public void OnDie()
    {
        ChangeState(State.Dead);
    }

    /// <summary>ZombieHealth: 부활했을 때 (위치는 ZombieHealth가 이미 옮겨 둠)</summary>
    public void OnRespawn()
    {
        agent.enabled = true;
        agent.Warp(transform.position);   // NavMesh 위의 새 위치로 순간이동
        ChangeState(State.Idle);
    }

    /// <summary>
    /// 좀비 공격 애니메이션 이벤트가 팔을 가장 멀리 휘두른 순간(1.05초)에 호출한다.
    /// </summary>
    public void OnAttackHit()
    {
        // 공격 도중 맞아서 취소됐다면 판정하지 않는다.
        if (state != State.Attack) return;

        Vector3 center = rightHand != null ? rightHand.position : transform.position + transform.forward + Vector3.up;
        Collider[] hits = Physics.OverlapSphere(center, attackHitRadius);

        foreach (Collider hit in hits)
        {
            PlayerHealth target = hit.GetComponentInParent<PlayerHealth>();
            if (target != null)
            {
                target.TakeDamage(damage, transform.position);
                return;   // 한 번 휘두르면 한 번만 데미지
            }
        }
    }

    // =====================================================================
    //  도우미 함수
    // =====================================================================

    float DistanceToPlayer()
    {
        return Vector3.Distance(transform.position, player.position);
    }

    bool IsPlayerAlive()
    {
        return playerHealth == null || !playerHealth.IsDead;
    }

    void StopMoving()
    {
        if (!agent.enabled) return;
        agent.isStopped = true;
        agent.ResetPath();
    }

    void FacePlayer()
    {
        Vector3 direction = player.position - transform.position;
        direction.y = 0f;
        if (direction != Vector3.zero) transform.rotation = Quaternion.LookRotation(direction);
    }

    // Scene 창에서 좀비를 선택하면 거리 범위를 원으로 보여 준다.
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;               Gizmos.DrawWireSphere(transform.position, detectRange);
        Gizmos.color = Color.red;                  Gizmos.DrawWireSphere(transform.position, attackRange);
        Gizmos.color = new Color(0.5f, 0.5f, 0.5f); Gizmos.DrawWireSphere(transform.position, loseRange);
    }
}
