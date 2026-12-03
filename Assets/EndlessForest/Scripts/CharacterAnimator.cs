using UnityEngine;

// Animator 파라미터를 한곳에서 다루는 도우미
// 다른 스크립트는 문자열 이름을 몰라도 Attack(), Hit() 같은 함수만 부르면 됩니다.
public class CharacterAnimator : MonoBehaviour
{
    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly int AttackHash = Animator.StringToHash("Attack");
    static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");
    static readonly int HitHash = Animator.StringToHash("Hit");
    static readonly int DeadHash = Animator.StringToHash("Dead");

    Animator animator;
    public bool HasAnimator => animator != null;

    void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.applyRootMotion = false;
    }

    // 0 = 멈춤, 1 = 달리기
    public void SetSpeed(float normalized)
    {
        if (animator != null) animator.SetFloat(SpeedHash, normalized, 0.1f, Time.deltaTime);
    }

    public void Attack(float playSpeed = 1f)
    {
        if (animator == null) return;
        animator.SetFloat(AttackSpeedHash, playSpeed);
        animator.SetTrigger(AttackHash);
    }

    // 콤보 공격: 1타는 Attack, 2타는 Combo2, 3타는 Combo3 상태를 재생
    public void ComboAttack(int step, float playSpeed)
    {
        if (animator == null) return;
        if (step <= 1) { Attack(playSpeed); return; }
        animator.ResetTrigger(AttackHash);   // 남아 있던 입력이 엉뚱한 동작을 부르지 않도록 정리
        animator.SetFloat(AttackSpeedHash, playSpeed);
        animator.SetTrigger("Combo" + step);
    }

    public void Hit()
    {
        if (animator != null) animator.SetTrigger(HitHash);
    }

    public void Die()
    {
        if (animator != null) animator.SetBool(DeadHash, true);
    }
}
