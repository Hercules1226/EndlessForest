using UnityEngine;
using UnityEngine.UI;

// 몬스터 머리 위에 떠오르는 데미지 숫자 (치명타일 때 크게)
// 게임 화면(HUD) 위에 UI 글자로 그리고, 매 프레임 몬스터가 있던 위치를 화면 좌표로 바꿔 따라감
public class DamagePopup : MonoBehaviour
{
    const float Duration = 0.8f;
    const float RisePixels = 70f;

    Vector3 worldPos;
    float timer;
    Text text;
    RectTransform rect, parent;
    Canvas canvas;
    Camera cam;

    public static void Spawn(Vector3 worldPos, float damage, bool critical)
    {
        var ui = GameManager.Instance != null ? GameManager.Instance.ui : null;
        if (ui == null || !ui.hudPanel.activeInHierarchy) return;

        var go = new GameObject(critical ? "CritPopup" : "DamagePopup", typeof(RectTransform), typeof(Text), typeof(Outline));
        var rt = (RectTransform)go.transform;
        rt.SetParent(ui.hudPanel.transform, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(400f, 80f);

        var t = go.GetComponent<Text>();
        t.font = ui.resultText.font;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.raycastTarget = false;
        t.supportRichText = true;
        int amount = Mathf.CeilToInt(damage);
        if (critical)
        {
            t.text = "<size=28>치명타!</size>\n" + amount;
            t.fontSize = 46;
            t.fontStyle = FontStyle.Bold;
            t.color = new Color(1f, 0.72f, 0.15f);
        }
        else
        {
            t.text = amount.ToString();
            t.fontSize = 30;
            t.color = Color.white;
        }
        var outline = go.GetComponent<Outline>();
        outline.effectColor = new Color(0.25f, 0.1f, 0f, 0.9f);
        outline.effectDistance = new Vector2(2f, -2f);

        var popup = go.AddComponent<DamagePopup>();
        // 여러 마리를 한꺼번에 때려도 숫자가 겹치지 않도록 살짝 흩뿌림
        Vector2 jitter = Random.insideUnitCircle * 0.5f;
        popup.worldPos = worldPos + new Vector3(jitter.x, Random.Range(0f, 0.4f), jitter.y);
        popup.text = t;
        popup.rect = rt;
        popup.parent = (RectTransform)ui.hudPanel.transform;
        popup.canvas = ui.hudPanel.GetComponentInParent<Canvas>().rootCanvas;
        popup.cam = Camera.main;
        popup.LateUpdate();
    }

    void LateUpdate()
    {
        timer += Time.deltaTime;
        float k = timer / Duration;
        if (k >= 1f || cam == null) { Destroy(gameObject); return; }

        Vector3 screen = cam.WorldToScreenPoint(worldPos);
        if (screen.z < 0f) { text.enabled = false; return; }
        Camera uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, uiCam, out Vector2 local);

        // 위로 떠오르며 처음에 톡 튀어나왔다가 끝에 흐려짐
        rect.anchoredPosition = local + Vector2.up * (RisePixels * (1f - (1f - k) * (1f - k)));
        float pop = k < 0.15f ? Mathf.Lerp(1.6f, 1f, k / 0.15f) : 1f;
        rect.localScale = Vector3.one * pop;
        Color c = text.color;
        c.a = k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f;
        text.color = c;
    }
}
