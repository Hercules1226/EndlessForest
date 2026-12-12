using UnityEngine;

// 몬스터가 떨어뜨리는 하트
// 플레이어가 가까이 오면 끌려와서 하트 1개가 쌓이고, 오래 두면 깜빡이다 사라짐
// 모은 하트는 HeartUpgrades에서 회복(H)이나 업그레이드(1~6)에 씀
public class HealthPickup : MonoBehaviour
{
    [Tooltip("주웠을 때 얻는 하트 수")] public int hearts = 1;
    [Tooltip("이 거리 안에 들어오면 플레이어 쪽으로 끌려감")] public float magnetRadius = 2.5f;
    public float magnetSpeed = 9f;
    [Tooltip("이 거리 안이면 먹은 것으로 처리")] public float pickupRadius = 0.7f;
    [Tooltip("떨어진 뒤 사라지기까지 시간(초)")] public float lifetime = 12f;
    [Tooltip("사라지기 전에 깜빡이는 시간(초)")] public float blinkTime = 3f;

    Transform visual;
    float age;
    bool attracted;

    void Awake() { visual = transform.Find("Visual"); }

    void Update()
    {
        if (GameManager.Instance.State != GameState.Playing) return;

        age += Time.deltaTime;
        if (age >= lifetime) { Destroy(gameObject); return; }
        Animate();

        var player = PlayerController.Instance;
        if (player == null || player.Health.IsDead) return;

        Vector3 toPlayer = player.transform.position - transform.position;
        toPlayer.y = 0f;
        float distance = toPlayer.magnitude;
        if (distance <= magnetRadius) attracted = true;
        if (attracted) transform.position += toPlayer.normalized * Mathf.Min(distance, magnetSpeed * Time.deltaTime);
        if (distance <= pickupRadius) Collect(player);
    }

    // 둥실둥실 떠서 빙글빙글 돌고, 사라지기 직전에는 깜빡임
    void Animate()
    {
        if (visual == null) return;
        visual.localPosition = new Vector3(0f, 0.7f + Mathf.Sin(age * 3f) * 0.12f, 0f);
        visual.Rotate(0f, 120f * Time.deltaTime, 0f, Space.World);
        bool blinking = age > lifetime - blinkTime;
        visual.gameObject.SetActive(!blinking || Mathf.Repeat(age * 8f, 1f) > 0.35f);
    }

    void Collect(PlayerController player)
    {
        if (HeartUpgrades.Instance != null) HeartUpgrades.Instance.AddHeart(hearts);
        HitEffect.Spawn(player.transform.position, 1f, new Color(1f, 0.4f, 0.5f));
        AudioManager.Play(Sfx.Pickup);
        Destroy(gameObject);
    }
}
