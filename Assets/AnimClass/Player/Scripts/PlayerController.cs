using UnityEngine;
using UnityEngine.InputSystem;

// 다른 프로젝트(EndlessForest)의 같은 이름 스크립트와 겹치지 않도록 namespace로 구분
namespace AnimClass
{
    // 플레이어 이동 + 애니메이션 제어 스크립트
    // 조작: WASD 이동 / Shift 달리기 / Space 대시(구르기) / 마우스 왼쪽 클릭 공격
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("이동")]
        public float walkSpeed = 2f;        // 걷기 속도
        public float runSpeed = 5.5f;       // 달리기 속도
        public float acceleration = 12f;    // 속도가 변하는 빠르기
        public float turnSpeed = 720f;      // 회전 속도 (초당 각도)
        public float gravity = -20f;        // 중력
    
        [Header("대시")]
        public float dashSpeed = 8f;        // 대시 이동 속도
        public float dashDuration = 0.8f;   // 대시 지속 시간
        public float dashCooldown = 0.5f;   // 대시 후 다시 쓸 수 있을 때까지 시간
    
        [Header("공격")]
        public float attackDuration = 0.75f; // 공격하는 동안 이동 불가 시간
    
        [Header("카메라 (이동 방향 기준)")]
        public Transform cameraTransform;
    
        CharacterController controller;
        Animator animator;
    
        float currentSpeed;       // 지금 이동 속도 (애니메이터 Speed 값으로 사용)
        float verticalVelocity;   // 아래로 떨어지는 속도
        float dashTimer;          // 남은 대시 시간
        float dashCooldownTimer;  // 남은 대시 쿨타임
        float attackTimer;        // 남은 공격 시간
        Vector3 dashDirection;
    
        void Start()
        {
            controller = GetComponent<CharacterController>();
            animator = GetComponent<Animator>();
            animator.applyRootMotion = false; // 이동은 스크립트가 담당
            if (cameraTransform == null && Camera.main != null)
                cameraTransform = Camera.main.transform;
        }
    
        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null) return;
    
            float dt = Time.deltaTime;
            if (dashCooldownTimer > 0) dashCooldownTimer -= dt;
    
            // 1) 대시 중: 정해진 방향으로 빠르게 이동만 한다
            if (dashTimer > 0)
            {
                dashTimer -= dt;
                Move(dashDirection * dashSpeed);
                return;
            }
    
            // 2) 공격 중: 제자리에 멈춰 있는다
            if (attackTimer > 0)
            {
                attackTimer -= dt;
                Move(Vector3.zero);
                return;
            }
    
            // 3) 키보드 입력 읽기 (WASD)
            Vector2 input = Vector2.zero;
            if (keyboard.wKey.isPressed) input.y += 1;
            if (keyboard.sKey.isPressed) input.y -= 1;
            if (keyboard.dKey.isPressed) input.x += 1;
            if (keyboard.aKey.isPressed) input.x -= 1;
    
            // 카메라가 보는 방향을 기준으로 이동 방향 계산
            Vector3 moveDir = GetCameraRelativeDirection(input);
            bool isMoving = moveDir.sqrMagnitude > 0.01f;
            bool isRunning = keyboard.leftShiftKey.isPressed;
    
            // 4) 목표 속도로 부드럽게 변경
            float targetSpeed = isMoving ? (isRunning ? runSpeed : walkSpeed) : 0f;
            currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, acceleration * dt);
    
            // 5) 이동 방향으로 몸 돌리기
            if (isMoving)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, turnSpeed * dt);
            }
    
            // 6) 이동 + 애니메이터에 속도 전달 (Blend Tree가 Idle/Walk/Run을 섞어 줌)
            Move(transform.forward * currentSpeed);
            animator.SetFloat("Speed", currentSpeed);
    
            // 7) 대시 / 공격 입력
            if (keyboard.spaceKey.wasPressedThisFrame && dashCooldownTimer <= 0)
            {
                StartDash(isMoving ? moveDir : transform.forward);
            }
            else if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                StartAttack();
            }
        }
    
        void StartDash(Vector3 direction)
        {
            dashDirection = direction.normalized;
            transform.rotation = Quaternion.LookRotation(dashDirection);
            dashTimer = dashDuration;
            dashCooldownTimer = dashDuration + dashCooldown;
            animator.SetTrigger("Dash");
        }
    
        void StartAttack()
        {
            attackTimer = attackDuration;
            currentSpeed = 0f;
            animator.SetFloat("Speed", 0f);
            animator.SetTrigger("Attack");
        }
    
        // 수평 이동 + 중력을 함께 적용
        void Move(Vector3 horizontalVelocity)
        {
            if (controller.isGrounded && verticalVelocity < 0)
                verticalVelocity = -2f;
            verticalVelocity += gravity * Time.deltaTime;
    
            Vector3 velocity = horizontalVelocity + Vector3.up * verticalVelocity;
            controller.Move(velocity * Time.deltaTime);
        }
    
        Vector3 GetCameraRelativeDirection(Vector2 input)
        {
            if (input == Vector2.zero) return Vector3.zero;
            Vector3 forward = Vector3.forward;
            Vector3 right = Vector3.right;
            if (cameraTransform != null)
            {
                forward = cameraTransform.forward;
                right = cameraTransform.right;
            }
            forward.y = 0; right.y = 0;
            forward.Normalize(); right.Normalize();
            return (forward * input.y + right * input.x).normalized;
        }
    }
}
