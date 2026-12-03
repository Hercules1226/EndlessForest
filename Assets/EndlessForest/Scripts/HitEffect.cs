using UnityEngine;
using UnityEngine.Rendering;

// 공격 범위를 보여 주는 동그란 파동 이펙트
public class HitEffect : MonoBehaviour
{
    const float Duration = 0.25f;
    float radius, timer;
    Material material;

    public static void Spawn(Vector3 position, float radius, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "HitEffect";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = new Vector3(position.x, 0.05f, position.z);

        var renderer = go.GetComponent<Renderer>();
        var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        mat.SetColor("_BaseColor", color);
        renderer.sharedMaterial = mat;
        renderer.shadowCastingMode = ShadowCastingMode.Off;

        var fx = go.AddComponent<HitEffect>();
        fx.radius = radius;
        fx.material = mat;
        fx.Update();
    }

    void Update()
    {
        timer += Time.deltaTime;
        float t = Mathf.Clamp01(timer / Duration);
        float size = Mathf.Lerp(0.3f, 1f, t) * radius * 2f;
        transform.localScale = new Vector3(size, Mathf.Lerp(0.03f, 0.005f, t), size);
        if (timer >= Duration) Destroy(gameObject);
    }

    void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}
