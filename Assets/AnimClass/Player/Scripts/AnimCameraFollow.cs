using UnityEngine;

/// <summary>
/// 플레이어를 일정한 거리에서 부드럽게 따라가는 카메라
///
/// [동작 방식]
///   1. 목표 위치 = 플레이어 위치 + offset
///   2. 지금 위치에서 목표 위치로 조금씩 다가간다 (Lerp)
///   3. 항상 플레이어를 바라본다 (LookAt)
///
/// [포인트]
///   offset은 플레이어가 회전해도 같이 돌지 않는다.
///   → 카메라 방향이 고정되어 있어서 "W = 화면 위쪽" 조작 감각이 유지된다.
/// </summary>
public class AnimCameraFollow : MonoBehaviour
{
    // =====================================================================
    //  Inspector에서 조절하는 값
    // =====================================================================

    [Header("따라갈 대상")]
    [Tooltip("카메라가 따라갈 오브젝트 (보통 Player)")]
    public Transform target;

    [Header("위치")]
    [Tooltip("대상으로부터 떨어진 거리. (0, 4, -6) = 위로 4, 뒤로 6")]
    public Vector3 offset = new Vector3(0f, 4f, -6f);

    [Tooltip("대상의 어느 높이를 바라볼지 (1 = 발에서 1m 위, 대략 허리)")]
    public float lookHeight = 1f;

    [Header("부드러움")]
    [Tooltip("따라가는 빠르기. 클수록 바로 따라붙고, 작을수록 천천히 따라온다.")]
    public float smoothSpeed = 8f;

    // =====================================================================
    //  Unity 이벤트 함수
    // =====================================================================

    // LateUpdate는 모든 Update가 끝난 뒤에 실행된다.
    // 플레이어가 이번 프레임 이동을 마친 다음에 카메라가 따라가야 화면이 떨리지 않는다.
    void LateUpdate()
    {
        if (target == null) return;

        FollowTarget();
        LookAtTarget();
    }

    // =====================================================================
    //  카메라 이동
    // =====================================================================

    /// <summary>
    /// 목표 위치로 부드럽게 이동한다.
    /// </summary>
    void FollowTarget()
    {
        Vector3 desiredPosition = target.position + offset;

        // Lerp(a, b, t): a와 b 사이에서 t 비율만큼 이동한 위치
        // 매 프레임 "남은 거리의 일부"만큼 다가가므로, 멀면 빠르게 가까우면 천천히 움직인다.
        transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);
    }

    /// <summary>
    /// 대상의 lookHeight 높이를 바라보도록 회전한다.
    /// </summary>
    void LookAtTarget()
    {
        Vector3 lookPoint = target.position + Vector3.up * lookHeight;
        transform.LookAt(lookPoint);
    }
}
