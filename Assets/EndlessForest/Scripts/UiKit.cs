using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// 코드로 UI를 만들 때 쓰는 공용 도우미 (일시정지 메뉴, 레벨 에디터에서 사용)
// 색과 크기는 기존 랭킹 화면 스타일에 맞춤
public static class UiKit
{
    public static readonly Color CardColor = new Color(1f, 0.973f, 0.91f);
    public static readonly Color TitleColor = new Color(0.227f, 0.2f, 0.149f);
    public static readonly Color SubColor = new Color(0.478f, 0.439f, 0.361f);
    public static readonly Color GoldColor = new Color(1f, 0.784f, 0.361f);
    public static readonly Color GreenColor = new Color(0.788f, 0.91f, 0.706f);
    public static readonly Color RedColor = new Color(0.95f, 0.6f, 0.55f);
    public static readonly Color NeutralColor = new Color(0.9f, 0.87f, 0.8f);
    public static readonly Color ErrorText = new Color(0.8f, 0.25f, 0.2f);
    public static readonly Color OkText = new Color(0.2f, 0.55f, 0.2f);
    public static readonly Color ButtonText = new Color(0.227f, 0.165f, 0.071f);

    public static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    public static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    public static RectTransform Group(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    public static Image Image(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    public static Text Text(string name, Transform parent, Font font, string text, int size, Color color, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.supportRichText = true;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        return t;
    }

    public static Button Button(string name, Transform parent, Font font, string label, Color color, UnityAction onClick, int fontSize = 32)
    {
        Image img = Image(name, parent, color);
        var button = img.gameObject.AddComponent<Button>();
        button.targetGraphic = img;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        Text t = Text("Label", img.transform, font, label, fontSize, ButtonText, TextAnchor.MiddleCenter);
        Stretch(t.rectTransform);
        if (onClick != null) button.onClick.AddListener(onClick);
        return button;
    }

    public static Text LabelOf(Button b) => b.transform.Find("Label").GetComponent<Text>();

    public static InputField Input(string name, Transform parent, Font font, string placeholder, int fontSize, int limit,
                                   InputField.ContentType contentType = InputField.ContentType.Standard,
                                   TextAnchor align = TextAnchor.MiddleLeft)
    {
        Image bg = Image(name, parent, Color.white);
        var outline = bg.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.478f, 0.439f, 0.361f, 0.6f);
        outline.effectDistance = new Vector2(2f, -2f);

        Text ph = Text("Placeholder", bg.transform, font, placeholder, fontSize, new Color(0.6f, 0.57f, 0.5f), align);
        ph.fontStyle = FontStyle.Italic;
        Text text = Text("Text", bg.transform, font, "", fontSize, TitleColor, align);
        text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        foreach (var t in new[] { ph, text })
        {
            Stretch(t.rectTransform);
            t.rectTransform.offsetMin = new Vector2(12f, 0f);
            t.rectTransform.offsetMax = new Vector2(-12f, 0f);
        }

        var input = bg.gameObject.AddComponent<InputField>();
        input.targetGraphic = bg;
        input.textComponent = text;
        input.placeholder = ph;
        input.characterLimit = limit;
        input.contentType = contentType;
        input.lineType = InputField.LineType.SingleLine;
        return input;
    }

    // 다른 사람이 만든 글자에 리치 텍스트 태그가 섞여도 안전하게
    public static string Clean(string raw, int maxLength)
    {
        string s = (raw ?? "").Trim().Replace("<", "").Replace(">", "");
        return s.Length > maxLength ? s.Substring(0, maxLength) : s;
    }
}
