using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeDayImUyti
{
    /// <summary>
    /// Мультяшная лужа: несколько плоских кругов разной величины растекаются от центра,
    /// лежат на поверхности несколько секунд и потом съёживаются.
    /// </summary>
    public class BloodPuddle : MonoBehaviour
    {
        public static readonly Color BloodColor = new Color(0.62f, 0.03f, 0.06f);

        class Blob
        {
            public Transform t;
            public Vector2 dir;
            public float dist;
            public float diameter;
            public float delay;
        }

        readonly List<Blob> blobs = new List<Blob>();
        float t;
        float grow = 0.7f;
        float life = 7f;
        float fade = 1.5f;

        /// <summary>radius - примерный радиус лужи, count - сколько кругов (3 = брызги, 8 = большая лужа).</summary>
        public static void Splat(Vector3 groundPos, float radius, int count)
        {
            var go = new GameObject("Blood");
            go.transform.position = groundPos + Vector3.up * 0.006f;
            var p = go.AddComponent<BloodPuddle>();
            p.life = count >= 6 ? 8f : 4f;

            // главное пятно в центре
            p.AddBlob(Vector2.zero, 0f, radius * 1.6f, 0f, 0);

            for (int i = 1; i < count; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                p.AddBlob(new Vector2(Mathf.Cos(a), Mathf.Sin(a)), radius * Random.Range(0.5f, 1.15f),
                    radius * Random.Range(0.35f, 0.85f), Random.Range(0f, 0.15f), i);
            }
        }

        void AddBlob(Vector2 dir, float dist, float diameter, float delay, int index)
        {
            var d = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var col = d.GetComponent<Collider>();
            col.enabled = false;
            Destroy(col);
            d.name = "BloodBlob";
            d.transform.SetParent(transform, false);
            d.transform.localPosition = new Vector3(0f, index * 0.0004f, 0f);
            d.transform.localScale = new Vector3(0.001f, 0.0012f, 0.001f);

            var r = d.GetComponent<Renderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.sharedMaterial = GameUtil.Lit(Color.Lerp(BloodColor, new Color(0.35f, 0.01f, 0.03f), (index % 3) * 0.3f), 0.65f);

            blobs.Add(new Blob { t = d.transform, dir = dir, dist = dist, diameter = diameter, delay = delay });
        }

        void Update()
        {
            t += Time.deltaTime;

            float shrink = 1f;
            if (t > life) shrink = Mathf.Clamp01(1f - (t - life) / fade);

            foreach (var b in blobs)
            {
                float k = Mathf.Clamp01((t - b.delay) / grow);
                float e = 1f - (1f - k) * (1f - k) * (1f - k); // быстро растёт и замедляется
                float d = b.diameter * e * shrink;
                b.t.localScale = new Vector3(Mathf.Max(0.0005f, d), 0.0012f, Mathf.Max(0.0005f, d));
                Vector2 off = b.dir * b.dist * e;
                b.t.localPosition = new Vector3(off.x, b.t.localPosition.y, off.y);
            }

            if (t > life + fade) Destroy(gameObject);
        }
    }
}
