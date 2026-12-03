using UnityEngine;

// 위에서 비스듬히 내려다보며 플레이어를 부드럽게 따라가는 카메라 (+ 화면 흔들림)
public class CameraFollow : MonoBehaviour
{
    public static CameraFollow Instance { get; private set; }

    public Vector3 offset = new Vector3(0f, 14f, -9f);
    public float smooth = 6f;

    Vector3 followPos;      // 흔들림을 뺀 원래 카메라 위치
    float shakeTimer, shakeDuration, shakeStrength;

    void Awake() { Instance = this; }

    void Start()
    {
        transform.rotation = Quaternion.LookRotation(-offset);
        followPos = transform.position;
    }

    // 다른 스크립트에서 CameraFollow.Shake(세기, 시간)으로 호출
    public static void Shake(float strength, float duration)
    {
        if (Instance == null) return;
        Instance.shakeStrength = strength;
        Instance.shakeDuration = duration;
        Instance.shakeTimer = duration;
    }

    void LateUpdate()
    {
        var player = PlayerController.Instance;
        if (player != null)
            followPos = Vector3.Lerp(followPos, player.transform.position + offset, smooth * Time.deltaTime);

        Vector3 shake = Vector3.zero;
        if (shakeTimer > 0f)
        {
            shakeTimer -= Time.deltaTime;
            float fade = shakeTimer / shakeDuration;          // 점점 약해짐
            shake = Random.insideUnitSphere * shakeStrength * fade;
        }
        transform.position = followPos + shake;
    }
}
