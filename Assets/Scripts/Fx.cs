using UnityEngine;
using UnityEngine.Rendering;

namespace NeDayImUyti
{
    /// <summary>Облачко из разлетающихся шариков (появление, удар, побег).</summary>
    public static class Fx
    {
        public static void Poof(Vector3 pos, Color color, int count = 12, float size = 0.04f, float speed = 1.4f, float whiteMix = 0.4f)
        {
            for (int i = 0; i < count; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                var col = go.GetComponent<Collider>();
                if (col != null) col.enabled = false;
                Object.Destroy(col);

                go.name = "PoofBit";
                go.transform.position = pos + Random.insideUnitSphere * 0.03f;
                go.transform.localScale = Vector3.one * size * Random.Range(0.6f, 1.4f);

                var r = go.GetComponent<Renderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.sharedMaterial = GameUtil.Lit(Color.Lerp(color, Color.white, Random.Range(0, 3) * 0.5f * whiteMix), 0.3f);

                var bit = go.AddComponent<PoofBit>();
                bit.velocity = Random.onUnitSphere * speed * Random.Range(0.4f, 1f) + Vector3.up * 0.8f;
                bit.life = Random.Range(0.4f, 0.8f);
            }
        }
    }
}
