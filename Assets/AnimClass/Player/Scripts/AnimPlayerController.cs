using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 플레이어 조작 + 애니메이션 연동 스크립트
///
/// [조작법]
///   WASD          : 걷기
///   Shift + WASD  : 달리기
///   Space         : 대시 (구르기)
///   마우스 왼쪽    : 공격 (펀치)
///
/// [핵심 개념]
///   1. 캐릭터를 실제로 움직이는 것은 이 스크립트(CharacterController)이다.
///   2. 애니메이터에는 "지금 속도"와 "대시/공격 신호"만 알려 준다.
///      → 애니메이터는 그 값을 보고 어떤 동작을 보여 줄지 정한다.
///   3. 대시·공격 중에는 타이머가 끝날 때까지 다른 입력을 받지 않는다.
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(Animator))]
public class AnimPlayerController : MonoBehaviour
{
    // =====================================================================
    //  Inspector에서 조절하는 값
    // =====================================================================

    [Header("이동")]
    [Tooltip("걷기 속도 (m/s). 블렌드 트리의 Walking Threshold와 같아야 발이 미끄러지지 않는다.")]
    public float walkSpeed = 2f;

    [Tooltip("달리기 속도 (m/s). 블렌드 트리의 Running Threshold와 같아야 한다.")]
    public float runSpeed = 5.5f;

    [Tooltip("속도가 목표값까지 변하는 빠르기. 클수록 즉시 멈추고 즉시 출발한다.")]
    public float acceleration = 12f;

    [Tooltip("1초에 몸을 돌릴 수 있는 최대 각도")]
    public float turnSpeed = 720f;

    [Tooltip("중력 가속도 (음수 = 아래 방향)")]
    public float gravity = -20f;

    [Header("대시")]
    [Tooltip("대시하는 동안의 이동 속도 (m/s)")]
    public float dashSpeed = 8f;

    [Tooltip("대시가 지속되는 시간 (초)")]
    public float dashDuration = 0.8f;

    [Tooltip("대시가 끝난 뒤 다시 쓸 수 있을 때까지 기다리는 시간 (초)")]
    public float dashCooldown = 0.5f;

    [Header("공격")]
    [Tooltip("공격하는 동안 제자리에 멈춰 있는 시간 (초)")]
    public float attackDuration = 0.75f;

    [Header("카메라")]
    [Tooltip("이동 방향의 기준이 되는 카메라. 비워 두면 Main Camera를 자동으로 사용한다.")]
    public Transform cameraTransform;

    // =====================================================================
    //  애니메이터 파라미터 이름
    //  - Animator Controller에 만든 파라미터 이름과 글자 하나까지 같아야 한다.
    //  - 여러 곳에 문자열을 직접 쓰면 오타가 나기 쉬우므로 한 곳에 모아 둔다.
    // =====================================================================

    const string SpeedParam  = "Speed";   // Float   : 현재 이동 속도
    const string DashParam   = "Dash";    // Trigger : 대시 시작 신호
    const string AttackParam = "Attack";  // Trigger : 공격 시작 신호

    // =====================================================================
    //  내부에서만 쓰는 변수
    // =====================================================================

    CharacterController controller;  // 충돌을 처리하며 캐릭터를 움직이는 컴포넌트
    Animator animator;               // 애니메이션 상태를 관리하는 컴포넌트

    float currentSpeed;       // 지금 이동 속도 (애니메이터 Speed 값으로 전달)
    float verticalVelocity;   // 위아래 속도 (중력으로 점점 아래로 커짐)

    float dashTimer;          // 대시 남은 시간 (0보다 크면 대시 중)
    float dashCooldownTimer;  // 대시 재사용까지 남은 시간
    float attackTimer;        // 공격 남은 시간 (0보다 크면 공격 중)
    Vector3 dashDirection;    // 대시하는 방향

    float hitTimer;           // 맞고 움찔하는 남은 시간 (0보다 크면 조작 불가)
    float hitElapsed;         // 맞은 뒤 지난 시간 (넉백 계산용)
    float hitKnockbackDistance;
    float hitKnockbackDuration;
    Vector3 hitDirection;     // 밀려나는 방향

    // =====================================================================
    //  Unity 이벤트 함수
    // =====================================================================

    void Start()
    {
        controller = GetComponent<CharacterController>();
        animator = GetComponent<Animator>();

        // 이동은 스크립트가 담당하므로, 애니메이션이 캐릭터를 움직이지 못하게 끈다.
        animator.applyRootMotion = false;

        // 카메라를 지정하지 않았다면 씬의 Main Camera를 사용한다.
        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }
    }

    void Update()
    {
        // 키보드가 연결되어 있지 않으면 아무것도 하지 않는다.
        if (Keyboard.current == null) return;

        UpdateDashCooldown();

        // ---- 0. 맞는 중이면: 밀려나기만 하고 끝 ----
        if (IsHit())
        {
            UpdateHit();
            return;
        }

        // ---- 1. 대시 중이면: 대시 이동만 하고 끝 ----
        if (IsDashing())
        {
            UpdateDash();
            return;
        }

        // ---- 2. 공격 중이면: 제자리에 멈춰 있고 끝 ----
        if (IsAttacking())
        {
            UpdateAttack();
            return;
        }

        // ---- 3. 평소 상태: 입력 → 속도 → 회전 → 이동 → 애니메이션 ----
        Vector3 moveDirection = GetMoveDirection();
        bool isMoving = moveDirection != Vector3.zero;
        bool isRunning = Keyboard.current.leftShiftKey.isPressed;

        UpdateSpeed(isMoving, isRunning);
        RotateTowards(moveDirection);
        Move(transform.forward * currentSpeed);

        // 애니메이터에 현재 속도를 알려 주면
        // 블렌드 트리가 Idle / Walking / Running을 알맞게 섞어 준다.
        animator.SetFloat(SpeedParam, currentSpeed);

        // ---- 4. 대시 / 공격 입력 확인 ----
        HandleActionInput(moveDirection);
    }

    // =====================================================================
    //  입력
    // =====================================================================

    /// <summary>
    /// WASD 입력을 카메라 기준의 이동 방향으로 바꿔서 돌려준다.
    /// 아무 키도 누르지 않았으면 Vector3.zero를 돌려준다.
    /// </summary>
    Vector3 GetMoveDirection()
    {
        Keyboard keyboard = Keyboard.current;

        // 1) 키 입력을 x(좌우), y(앞뒤) 값으로 모은다.
        Vector2 input = Vector2.zero;
        if (keyboard.wKey.isPressed) input.y += 1;
        if (keyboard.sKey.isPressed) input.y -= 1;
        if (keyboard.dKey.isPressed) input.x += 1;
        if (keyboard.aKey.isPressed) input.x -= 1;

        if (input == Vector2.zero) return Vector3.zero;

        // 2) 카메라가 바라보는 앞쪽·오른쪽 방향을 구한다.
        //    (카메라가 없으면 월드의 앞쪽·오른쪽을 사용)
        Vector3 forward = cameraTransform != null ? cameraTransform.forward : Vector3.forward;
        Vector3 right   = cameraTransform != null ? cameraTransform.right   : Vector3.right;

        // 3) 카메라는 아래를 내려다보고 있으므로 높이(y) 성분을 없애서 바닥과 평행하게 만든다.
        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        // 4) 입력값과 카메라 방향을 합쳐서 최종 이동 방향을 만든다.
        //    → W는 항상 "화면 위쪽", D는 항상 "화면 오른쪽"이 된다.
        return (forward * input.y + right * input.x).normalized;
    }

    /// <summary>
    /// Space를 누르면 대시, 마우스 왼쪽을 누르면 공격을 시작한다.
    /// </summary>
    void HandleActionInput(Vector3 moveDirection)
    {
        bool dashPressed = Keyboard.current.spaceKey.wasPressedThisFrame;
        bool attackPressed = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        if (dashPressed && CanDash())
        {
            // 이동 중이면 그 방향으로, 서 있으면 바라보는 방향으로 대시
            Vector3 direction = moveDirection != Vector3.zero ? moveDirection : transform.forward;
            StartDash(direction);
        }
        else if (attackPressed)
        {
            StartAttack();
        }
    }

    // =====================================================================
    //  이동 · 회전
    // =====================================================================

    /// <summary>
    /// 목표 속도(정지 / 걷기 / 달리기)를 정하고, 현재 속도를 그쪽으로 서서히 바꾼다.
    /// 속도가 갑자기 튀지 않아야 블렌드 트리가 동작을 부드럽게 섞을 수 있다.
    /// </summary>
    void UpdateSpeed(bool isMoving, bool isRunning)
    {
        float targetSpeed = 0f;
        if (isMoving)
        {
            targetSpeed = isRunning ? runSpeed : walkSpeed;
        }

        // MoveTowards: 현재값을 목표값 쪽으로 최대 (acceleration × 시간)만큼만 움직인다.
        currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, acceleration * Time.deltaTime);
    }

    /// <summary>
    /// 이동 방향을 향해 몸을 서서히 돌린다.
    /// </summary>
    void RotateTowards(Vector3 direction)
    {
        if (direction == Vector3.zero) return;

        Quaternion targetRotation = Quaternion.LookRotation(direction);

        // RotateTowards: 1초에 turnSpeed도까지만 회전한다.
        transform.rotation = Quaternion.RotateTowards(
            transform.rotation, targetRotation, turnSpeed * Time.deltaTime);
    }

    /// <summary>
    /// 수평 이동에 중력을 더해서 실제로 캐릭터를 움직인다.
    /// 모든 이동(걷기, 달리기, 대시, 멈춤)은 이 함수 하나를 거친다.
    /// </summary>
    void Move(Vector3 horizontalVelocity)
    {
        // 땅에 서 있을 때는 아래 속도를 작은 값으로 고정한다.
        // (0으로 두면 경사나 계단에서 땅에서 살짝 떠 버릴 수 있다.)
        if (controller.isGrounded && verticalVelocity < 0f)
        {
            verticalVelocity = -2f;
        }

        // 중력 적용: 매 프레임 아래 방향 속도가 조금씩 커진다.
        verticalVelocity += gravity * Time.deltaTime;

        // 수평 속도 + 수직 속도를 합친 뒤, Time.deltaTime을 곱해 "이번 프레임 이동량"으로 바꾼다.
        Vector3 velocity = horizontalVelocity + Vector3.up * verticalVelocity;
        controller.Move(velocity * Time.deltaTime);
    }

    // =====================================================================
    //  대시
    // =====================================================================

    public bool IsDashing() { return dashTimer > 0f; }  // PlayerHealth가 구르기 무적 판단에 사용
    bool CanDash()   { return dashCooldownTimer <= 0f; }

    void StartDash(Vector3 direction)
    {
        dashDirection = direction.normalized;
        transform.rotation = Quaternion.LookRotation(dashDirection);  // 대시 방향으로 즉시 회전

        dashTimer = dashDuration;
        dashCooldownTimer = dashDuration + dashCooldown;  // 대시 시간 + 대기 시간이 지나야 다시 사용 가능

        animator.SetTrigger(DashParam);  // 애니메이터: Any State → Dash
    }

    void UpdateDash()
    {
        dashTimer -= Time.deltaTime;
        Move(dashDirection * dashSpeed);
    }

    void UpdateDashCooldown()
    {
        if (dashCooldownTimer > 0f)
        {
            dashCooldownTimer -= Time.deltaTime;
        }
    }

    // =====================================================================
    //  공격
    // =====================================================================

    bool IsAttacking() { return attackTimer > 0f; }

    void StartAttack()
    {
        attackTimer = attackDuration;

        // 공격하는 동안은 멈춰 있으므로 속도를 0으로 만든다.
        currentSpeed = 0f;
        animator.SetFloat(SpeedParam, 0f);

        animator.SetTrigger(AttackParam);  // 애니메이터: Any State → Attack
    }

    void UpdateAttack()
    {
        attackTimer -= Time.deltaTime;
        Move(Vector3.zero);  // 수평 이동 없이 중력만 적용
    }

    // =====================================================================
    //  피격 (PlayerHealth가 호출)
    // =====================================================================

    bool IsHit() { return hitTimer > 0f; }

    /// <summary>
    /// 좀비에게 맞았을 때 PlayerHealth가 호출한다.
    /// 하던 행동(공격·대시)을 멈추고, 때린 쪽을 바라본 채 뒤로 밀려난다.
    /// </summary>
    /// <param name="attackerPosition">때린 쪽의 위치</param>
    /// <param name="knockbackDistance">밀려나는 거리 (m)</param>
    /// <param name="knockbackDuration">밀려나는 데 걸리는 시간 (초)</param>
    /// <param name="stunDuration">조작할 수 없는 시간 (초)</param>
    public void OnHit(Vector3 attackerPosition, float knockbackDistance, float knockbackDuration, float stunDuration)
    {
        // 하던 행동 취소
        attackTimer = 0f;
        dashTimer = 0f;
        currentSpeed = 0f;
        animator.SetFloat(SpeedParam, 0f);

        // 밀려날 방향 = 때린 쪽의 반대
        hitDirection = transform.position - attackerPosition;
        hitDirection.y = 0f;
        hitDirection.Normalize();

        // 맞는 동작은 "앞에서 배를 맞는" 동작이므로 때린 쪽을 바라보게 돌린다.
        // (등 뒤에서 맞았는데 앞으로 숙이면 어색하기 때문)
        if (hitDirection != Vector3.zero)
        {
            transform.rotation = Quaternion.LookRotation(-hitDirection);
        }

        hitKnockbackDistance = knockbackDistance;
        hitKnockbackDuration = Mathf.Max(knockbackDuration, 0.01f);
        hitTimer = stunDuration;
        hitElapsed = 0f;
    }

    void UpdateHit()
    {
        hitTimer -= Time.deltaTime;

        // Ease Out 넉백: 이번 프레임에 "얼마나 더 밀려나야 하는지"를 계산해 속도로 바꾼다.
        float before = EaseOut(hitElapsed / hitKnockbackDuration);
        hitElapsed += Time.deltaTime;
        float after = EaseOut(hitElapsed / hitKnockbackDuration);

        float distanceThisFrame = hitKnockbackDistance * (after - before);
        Move(hitDirection * distanceThisFrame / Time.deltaTime);
    }

    // 처음엔 빠르게, 끝엔 천천히: 1 - (1 - t)^2
    float EaseOut(float t)
    {
        t = Mathf.Clamp01(t);
        return 1f - (1f - t) * (1f - t);
    }
}
