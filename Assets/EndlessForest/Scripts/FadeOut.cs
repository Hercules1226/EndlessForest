using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 오브젝트를 서서히 투명하게 만든 뒤 삭제하는 컴포넌트
// 불투명(URP Lit 등) 머티리얼은 사본을 만들어 투명 모드로 바꾼 뒤 알파를 줄입니다.
public class FadeOut : MonoBehaviour
{
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");

    float delay, duration, timer;
    readonly List<(Material mat, int colorId, float alpha)> fading = new List<(Material, int, float)>();
    readonly List<Material> instances = new List<Material>();

    // delay초 기다린 뒤 duration초 동안 투명해지고 삭제됨
    public static void Begin(GameObject target, float delay, float duration)
    {
        var fx = target.GetComponent<FadeOut>();
        if (fx == null) fx = target.AddComponent<FadeOut>();
        fx.delay = Mathf.Max(0f, delay);
        fx.duration = Mathf.Max(0.01f, duration);
        fx.timer = 0f;
    }

    void Update()
    {
        if (delay > 0f) { delay -= Time.deltaTime; return; }
        if (timer == 0f) Prepare();

        timer += Time.deltaTime;
        float k = 1f - Mathf.Clamp01(timer / duration);
        k = k * k; // 끝으로 갈수록 빠르게 사라지도록
        foreach (var f in fading)
        {
            Color c = f.mat.GetColor(f.colorId);
            c.a = f.alpha * k;
            f.mat.SetColor(f.colorId, c);
        }
        if (timer >= duration) Destroy(gameObject);
    }

    void Prepare()
    {
        if (template == null) template = Resources.Load<Material>("EnemyFade");

        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            r.shadowCastingMode = ShadowCastingMode.Off; // 투명해지는 동안 그림자가 그대로 남지 않도록

            var originals = r.sharedMaterials;
            var replaced = new Material[originals.Length];
            for (int i = 0; i < originals.Length; i++)
            {
                Material mat = originals[i] == null ? null
                    : template != null ? FromTemplate(originals[i])
                    : FallbackCopy(originals[i]);
                replaced[i] = mat;
                if (mat == null) continue;
                instances.Add(mat);
                int colorId = mat.HasProperty(BaseColorId) ? BaseColorId : mat.HasProperty(ColorId) ? ColorId : -1;
                if (colorId >= 0) fading.Add((mat, colorId, mat.GetColor(colorId).a));
            }
            r.sharedMaterials = replaced; // 새로 만든 사본만 씌움 → 같은 머티리얼을 쓰는 다른 몬스터는 영향 없음
        }
    }

    static Material template;

    // 빌드에 항상 포함되는 투명 머티리얼(Resources/EnemyFade)을 복제해 원래 머티리얼의 텍스처·색을 옮겨 담음
    // 원래 머티리얼의 셰이더를 투명으로 바꾸면 그 키워드 조합이 빌드에서 빠져 있을 수 있어서 이렇게 함
    static Material FromTemplate(Material source)
    {
        var mat = new Material(template) { name = source.name + " (Fade)" };
        int texId = source.HasProperty("_BaseMap") ? Shader.PropertyToID("_BaseMap")
                  : source.HasProperty("_MainTex") ? Shader.PropertyToID("_MainTex") : -1;
        if (texId >= 0)
        {
            mat.SetTexture("_BaseMap", source.GetTexture(texId));
            mat.SetTextureScale("_BaseMap", source.GetTextureScale(texId));
            mat.SetTextureOffset("_BaseMap", source.GetTextureOffset(texId));
        }
        Color color = source.HasProperty(BaseColorId) ? source.GetColor(BaseColorId)
                    : source.HasProperty(ColorId) ? source.GetColor(ColorId) : Color.white;
        mat.SetColor(BaseColorId, color);
        if (source.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", source.GetFloat("_Smoothness"));
        if (source.HasProperty("_Metallic")) mat.SetFloat("_Metallic", source.GetFloat("_Metallic"));
        return mat;
    }

    // 템플릿을 못 찾았을 때만 사용: 원래 머티리얼 사본을 직접 투명 모드로 전환
    static Material FallbackCopy(Material source)
    {
        var mat = new Material(source);
        MakeTransparent(mat);
        return mat;
    }

    // URP Lit / Simple Lit / Unlit 머티리얼을 알파 블렌딩 투명 모드로 전환
    static void MakeTransparent(Material mat)
    {
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;
    }

    void OnDestroy()
    {
        foreach (var m in instances) if (m != null) Destroy(m);
    }
}
