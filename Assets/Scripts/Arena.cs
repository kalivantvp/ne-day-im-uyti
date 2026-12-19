using UnityEngine;
using UnityEngine.Rendering;

namespace NeDayImUyti
{
    /// <summary>
    /// Виртуальная арена в духе мрачного ночного леса: туман, красная луна, мёртвые деревья, надгробия и тусклые свечи.
    /// Нужна, когда ты без шлема (в Unity) или в шлеме выбран режим "АРЕНА": тогда можно ходить стиками.
    /// В режиме "КОМНАТА" арена выключена, видна твоя реальная комната.
    /// Те же декорации (BuildDecor) редактор расставляет в сцене заранее, чтобы их было видно до запуска игры.
    /// </summary>
    public class Arena : MonoBehaviour
    {
        static readonly Color SkyColor = new Color(0.035f, 0.03f, 0.055f);

        const string TreeResource = "Props/DeadTree";
        const string TreeMaterialResource = "Props/DeadTreeMaterial";

        bool savedFog;
        FogMode savedFogMode;
        Color savedFogColor;
        float savedFogDensity;
        bool hasSaved;
        Mesh skyMesh;

        static Material s_TreeMat;

        public static Arena Create()
        {
            var go = new GameObject("Arena");
            var a = go.AddComponent<Arena>();
            a.Build();
            return a;
        }

        void OnEnable()
        {
            if (!hasSaved)
            {
                savedFog = RenderSettings.fog;
                savedFogMode = RenderSettings.fogMode;
                savedFogColor = RenderSettings.fogColor;
                savedFogDensity = RenderSettings.fogDensity;
                hasSaved = true;
            }
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = SkyColor;
            RenderSettings.fogDensity = 0.055f;
        }

        void OnDisable()
        {
            if (!hasSaved) return;
            RenderSettings.fog = savedFog;
            RenderSettings.fogMode = savedFogMode;
            RenderSettings.fogColor = savedFogColor;
            RenderSettings.fogDensity = savedFogDensity;
        }

        static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            var c = go.GetComponent<Collider>();
            if (c != null)
            {
                c.enabled = false;
                if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
            }
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        void OnDestroy()
        {
            if (skyMesh != null) Destroy(skyMesh);
        }

        Mesh FlipMesh(MeshFilter mf)
        {
            var mesh = Instantiate(mf.sharedMesh);
            int[] tris = mesh.triangles;
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int tmp = tris[i];
                tris[i] = tris[i + 1];
                tris[i + 1] = tmp;
            }
            mesh.triangles = tris;
            mf.sharedMesh = mesh;
            return mesh;
        }

        /// <summary>Материал мёртвого дерева: готовый из Resources (его делает редактор), а если его нет - собираем из текстур.</summary>
        public static Material TreeMaterial()
        {
            if (s_TreeMat != null) return s_TreeMat;

            s_TreeMat = Resources.Load<Material>(TreeMaterialResource);
            if (s_TreeMat != null) return s_TreeMat;

            var baseTex = Resources.Load<Texture2D>("Props/DeadTree_BaseColor");
            if (baseTex == null) return null;

            var m = GameUtil.NewLit(new Color(0.9f, 0.9f, 0.9f), 0.12f);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", baseTex);
            m.mainTexture = baseTex;
            var normal = Resources.Load<Texture2D>("Props/DeadTree_Normal");
            if (normal != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normal);
                m.EnableKeyword("_NORMALMAP");
            }
            var ao = Resources.Load<Texture2D>("Props/DeadTree_AO");
            if (ao != null && m.HasProperty("_OcclusionMap"))
            {
                m.SetTexture("_OcclusionMap", ao);
                m.EnableKeyword("_OCCLUSIONMAP");
            }
            s_TreeMat = m;
            return s_TreeMat;
        }

        /// <summary>Ставит мёртвое дерево заданной высоты "корнями" в точку (локально в parent).</summary>
        static GameObject PlaceTree(GameObject prefab, Material mat, Transform parent, Vector3 localPos, float height, float yaw)
        {
            var go = Instantiate(prefab, parent, false);
            go.name = "Дерево";
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one;
            go.transform.localPosition = localPos;

            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return go;

            foreach (var r in rs)
            {
                if (mat != null)
                {
                    var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                    for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                    r.sharedMaterials = mats;
                }
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            if (b.size.y < 0.0001f) return go;
            go.transform.localScale = Vector3.one * (height / b.size.y);

            b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            Vector3 target = parent.TransformPoint(localPos);
            go.transform.position += new Vector3(target.x - b.center.x, target.y - b.min.y, target.z - b.center.z);
            return go;
        }

        void Build()
        {
            Transform t = transform;

            var sky = Prim(PrimitiveType.Sphere, t, "Sky", Vector3.zero, new Vector3(80f, 80f, 80f), GameUtil.Unlit(SkyColor));
            skyMesh = FlipMesh(sky.GetComponent<MeshFilter>());

            // редкие холодные звёзды
            var starMat = GameUtil.Unlit(new Color(0.75f, 0.78f, 0.9f));
            var rnd = new System.Random(7);
            for (int i = 0; i < 40; i++)
            {
                double az = rnd.NextDouble() * Mathf.PI * 2f;
                double el = 0.2 + rnd.NextDouble() * 1.1;
                float r = 38f;
                Vector3 p = new Vector3((float)(System.Math.Cos(el) * System.Math.Cos(az)), (float)System.Math.Sin(el),
                    (float)(System.Math.Cos(el) * System.Math.Sin(az))) * r;
                float s = 0.18f + (float)rnd.NextDouble() * 0.25f;
                Prim(PrimitiveType.Cube, t, "Star", p, new Vector3(s, s, s), starMat);
            }

            // красная луна
            Vector3 moonDir = new Vector3(-0.45f, 0.42f, 0.78f).normalized;
            Prim(PrimitiveType.Sphere, t, "Moon", moonDir * 36f, Vector3.one * 5.5f, GameUtil.Unlit(new Color(0.62f, 0.08f, 0.07f)));
            Prim(PrimitiveType.Sphere, t, "MoonGlow", moonDir * 37f, Vector3.one * 8f, GameUtil.Unlit(new Color(0.16f, 0.03f, 0.04f)));

            BuildDecor(t);
        }

        /// <summary>Пол, надгробия, свечи и мёртвые деревья. Вызывается и в игре, и редактором для превью в сцене.</summary>
        public static void BuildDecor(Transform t)
        {
            // пол: тёмная земля, круги чередуются двумя оттенками, чтобы было видно расстояние
            Material m1 = GameUtil.Lit(new Color(0.15f, 0.14f, 0.17f), 0.05f);
            Material m2 = GameUtil.Lit(new Color(0.11f, 0.105f, 0.13f), 0.05f);
            float[] radii = { 5.5f, 4.5f, 3.5f, 2.5f, 1.5f, 0.7f };
            for (int i = 0; i < radii.Length; i++)
            {
                float d = radii[i] * 2f;
                Prim(PrimitiveType.Cylinder, t, "Floor" + i, new Vector3(0f, -0.01f + i * 0.002f, 0f),
                    new Vector3(d, 0.01f, d), (i % 2 == 0) ? m1 : m2);
            }

            // надгробия по краю и тусклые свечи
            Material stone = GameUtil.Lit(new Color(0.28f, 0.28f, 0.32f), 0.1f);
            Material flame = GameUtil.Unlit(new Color(1f, 0.55f, 0.12f));
            Material wax = GameUtil.Lit(new Color(0.75f, 0.72f, 0.62f), 0.1f);
            var gr = new System.Random(5);
            for (int i = 0; i < 18; i++)
            {
                float a = i / 18f * Mathf.PI * 2f + (float)gr.NextDouble() * 0.2f;
                float dist = 6.0f + (float)gr.NextDouble() * 0.9f;
                Vector3 p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * dist;
                float h = 0.5f + (float)gr.NextDouble() * 0.5f;
                var tomb = Prim(PrimitiveType.Cube, t, "Tomb", p + Vector3.up * h * 0.5f, new Vector3(0.45f, h, 0.12f), stone);
                tomb.transform.localRotation = Quaternion.Euler((float)gr.NextDouble() * 8f - 4f, -a * Mathf.Rad2Deg + 90f, (float)gr.NextDouble() * 10f - 5f);
                if (i % 3 == 0)
                {
                    Vector3 cp = p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * -0.6f;
                    Prim(PrimitiveType.Cylinder, t, "Candle", cp + Vector3.up * 0.12f, new Vector3(0.07f, 0.12f, 0.07f), wax);
                    Prim(PrimitiveType.Sphere, t, "Flame", cp + Vector3.up * 0.28f, new Vector3(0.05f, 0.09f, 0.05f), flame);
                }
            }

            // мёртвые деревья вокруг (модель из Resources/Props); если модели нет - простые "палки"
            var treePrefab = Resources.Load<GameObject>(TreeResource);
            Material treeMat = treePrefab != null ? TreeMaterial() : null;
            Material trunk = GameUtil.Lit(new Color(0.10f, 0.08f, 0.08f), 0.05f);
            var tr = new System.Random(11);
            int count = treePrefab != null ? 24 : 26;
            for (int i = 0; i < count; i++)
            {
                float a = (float)(tr.NextDouble() * Mathf.PI * 2f);
                float dist = (treePrefab != null ? 7.5f : 8f) + (float)tr.NextDouble() * 6f;
                float h = 3.5f + (float)tr.NextDouble() * 3f;
                Vector3 p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * dist;

                if (treePrefab != null)
                {
                    PlaceTree(treePrefab, treeMat, t, p, h, (float)(tr.NextDouble() * 360.0));
                    continue;
                }

                Prim(PrimitiveType.Cylinder, t, "Trunk", p + Vector3.up * h * 0.5f, new Vector3(0.35f, h * 0.5f, 0.35f), trunk);
                for (int b = 0; b < 4; b++)
                {
                    float ba = (float)(tr.NextDouble() * 360.0);
                    float by = h * (0.55f + (float)tr.NextDouble() * 0.4f);
                    var branch = Prim(PrimitiveType.Cylinder, t, "Branch", p + Vector3.up * by, new Vector3(0.12f, 0.9f, 0.12f), trunk);
                    branch.transform.localRotation = Quaternion.Euler(0f, ba, 55f + (float)tr.NextDouble() * 20f);
                }
            }
        }
    }
}
