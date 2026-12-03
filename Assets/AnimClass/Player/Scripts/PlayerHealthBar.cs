using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 화면 왼쪽 위에 표시되는 플레이어 HP 바
///
/// [구성]
///   Background(어두운 막대) 안에 Fill(빨간 막대)이 들어 있다.
///   Fill의 오른쪽 끝(anchorMax.x)을 HP 비율만큼 옮겨서 길이를 줄인다.
/// </summary>
public class PlayerHealthBar : MonoBehaviour
{
    [Tooltip("빨간 막대 (줄어드는 부분)")]
    public RectTransform fill;

    [Tooltip("HP 숫자를 보여 줄 글자 (선택)")]
    public Text label;

    [Tooltip("HP가 가득일 때 색")]
    public Color fullColor = new Color(0.3f, 0.85f, 0.3f);

    [Tooltip("HP가 바닥일 때 색")]
    public Color emptyColor = new Color(0.9f, 0.2f, 0.2f);

    Graphic fillGraphic;

    public void SetHP(int current, int max)
    {
        float ratio = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;

        if (fill != null)
        {
            // anchorMax.x: 0이면 길이 없음, 1이면 가득
            Vector2 anchorMax = fill.anchorMax;
            anchorMax.x = ratio;
            fill.anchorMax = anchorMax;

            // HP가 줄수록 초록 → 빨강
            if (fillGraphic == null) fillGraphic = fill.GetComponent<Graphic>();
            if (fillGraphic != null) fillGraphic.color = Color.Lerp(emptyColor, fullColor, ratio);
        }

        if (label != null)
        {
            label.text = "HP " + current + " / " + max;
        }
    }
}
