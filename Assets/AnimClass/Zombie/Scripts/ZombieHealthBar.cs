using UnityEngine;

/// <summary>
/// 좀비 머리 위에 떠 있는 간단한 HP 바
///
/// [구성]
///   이 오브젝트 아래에 Background(회색 막대)와 Fill(빨간 막대) 두 개가 있다.
///   HP 비율(0~1)에 맞춰 Fill의 가로 길이를 줄인다.
///
/// [포인트]
///   항상 카메라 쪽을 바라보도록 회전시켜서(빌보드) 어느 방향에서 봐도 보이게 한다.
/// </summary>
public class ZombieHealthBar : MonoBehaviour
{
    [Tooltip("빨간 막대 (가로 길이가 줄어드는 부분)")]
    public Transform fill;

    [Tooltip("막대 전체의 가로 길이")]
    public float width = 0.8f;

    [Tooltip("HP가 가득일 때 색")]
    public Color fullColor = new Color(0.3f, 0.85f, 0.3f);

    [Tooltip("HP가 바닥일 때 색")]
    public Color emptyColor = new Color(0.9f, 0.2f, 0.2f);

    Camera mainCamera;
    Renderer fillRenderer;
    MaterialPropertyBlock block;

    void Start()
    {
        mainCamera = Camera.main;
    }

    /// <summary>
    /// HP 비율(0 = 없음, 1 = 가득)을 받아서 막대 길이를 바꾼다.
    /// </summary>
    public void SetRatio(float ratio)
    {
        if (fill == null) return;
        ratio = Mathf.Clamp01(ratio);

        // 가로 길이를 비율만큼 줄이고, 왼쪽 끝이 고정되도록 위치를 옮긴다.
        Vector3 scale = fill.localScale;
        scale.x = width * ratio;
        fill.localScale = scale;

        Vector3 position = fill.localPosition;
        position.x = -width * (1f - ratio) * 0.5f;
        fill.localPosition = position;

        SetColor(Color.Lerp(emptyColor, fullColor, ratio));   // HP가 줄수록 초록 → 빨강
    }

    void SetColor(Color color)
    {
        if (fillRenderer == null) fillRenderer = fill.GetComponent<Renderer>();
        if (fillRenderer == null) return;

        // 스프라이트면 색을 바로 바꾸고,
        if (fillRenderer is SpriteRenderer sprite)
        {
            sprite.color = color;
            return;
        }

        // 3D 막대면 MaterialPropertyBlock으로 바꿔서 좀비마다 머티리얼이 복제되지 않게 한다.
        // (_BaseColor = URP/HDRP, _Color = Built-in)
        if (block == null) block = new MaterialPropertyBlock();
        fillRenderer.GetPropertyBlock(block);
        block.SetColor("_BaseColor", color);
        block.SetColor("_Color", color);
        fillRenderer.SetPropertyBlock(block);
    }

    // 카메라가 움직인 뒤에 회전해야 하므로 LateUpdate 사용
    void LateUpdate()
    {
        if (mainCamera != null)
        {
            transform.rotation = mainCamera.transform.rotation;
        }
    }
}
