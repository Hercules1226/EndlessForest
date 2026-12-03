using UnityEngine;
using UnityEngine.UI;

// 몬스터 머리 위에 떠 있는 체력바 (월드 공간 Canvas)
// 부모의 Health 이벤트를 듣고 스스로 갱신하므로 Enemy 코드는 이 스크립트를 몰라도 됨
public class EnemyHealthBar : MonoBehaviour
{
    [Tooltip("현재 체력을 보여 주는 막대")] public RectTransform fill;
    [Tooltip("깎인 만큼 뒤늦게 줄어드는 흰 막대")] public RectTransform delayedFill;
    public Image fillImage;
    [Tooltip("한 번도 맞지 않았을 때는 숨기기")] public bool hideWhenFull = true;
    public Color fullColor = new Color(0.45f, 0.85f, 0.35f);
    public Color lowColor = new Color(0.95f, 0.3f, 0.25f);
    [Tooltip("흰 막대가 따라 줄어드는 속도")] public float delayedSpeed = 1.2f;

    Health health;
    Camera cam;
    CanvasGroup group;
    float target = 1f;   // 실제 체력 비율
    float delayed = 1f;  // 흰 막대 비율

    void Awake()
    {
        health = GetComponentInParent<Health>();
        group = GetComponent<CanvasGroup>();
        cam = Camera.main;
    }

    void OnEnable()
    {
        health.OnChanged += OnHpChanged;
        health.OnDeath += OnDeath;
    }

    void OnDisable()
    {
        health.OnChanged -= OnHpChanged;
        health.OnDeath -= OnDeath;
    }

    void Start()
    {
        SetFill(1f);
        SetDelayed(1f);
        SetVisible(!hideWhenFull);
    }

    void OnHpChanged(float current, float max)
    {
        target = max > 0f ? current / max : 0f;
        SetFill(target);
        if (target < 1f) SetVisible(true);
    }

    void OnDeath() { SetVisible(false); }

    void LateUpdate()
    {
        // 몬스터가 어느 쪽을 보든 체력바는 항상 카메라를 정면으로 바라보게 (빌보드)
        if (cam == null) cam = Camera.main;
        if (cam != null) transform.rotation = cam.transform.rotation;

        // 흰 막대가 빨간·초록 막대를 천천히 따라 내려옴 → 얼마나 깎였는지 눈에 보임
        if (delayed > target) SetDelayed(Mathf.MoveTowards(delayed, target, delayedSpeed * Time.deltaTime));
        else if (delayed < target) SetDelayed(target);
    }

    void SetFill(float ratio)
    {
        fill.anchorMax = new Vector2(ratio, 1f);
        fillImage.color = Color.Lerp(lowColor, fullColor, ratio);   // 체력이 줄수록 초록 → 빨강
    }

    void SetDelayed(float ratio)
    {
        delayed = ratio;
        delayedFill.anchorMax = new Vector2(ratio, 1f);
    }

    void SetVisible(bool visible)
    {
        if (group != null) group.alpha = visible ? 1f : 0f;
    }
}
