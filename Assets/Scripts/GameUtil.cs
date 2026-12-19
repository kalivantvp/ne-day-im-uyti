using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace NeDayImUyti
{
    /// <summary>Мелкие помощники: материалы и тексты в 3D-пространстве.</summary>
    public static class GameUtil
    {
        static Shader s_Lit;
        static Font s_Font;
        static readonly Dictionary<int, Material> s_Cache = new Dictionary<int, Material>();

        static Shader FindLit()
        {
            if (s_Lit != null) return s_Lit;
            s_Lit = Shader.Find("Universal Render Pipeline/Lit");
            if (s_Lit == null) s_Lit = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (s_Lit == null) s_Lit = Shader.Find("Standard");
            if (s_Lit == null) s_Lit = Shader.Find("Sprites/Default");
            return s_Lit;
        }

        /// <summary>Новый материал нужного цвета (URP/Lit).</summary>
        public static Material NewLit(Color c, float smoothness = 0.25f)
        {
            var m = new Material(FindLit());
            m.SetColor("_BaseColor", c);
            m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            return m;
        }

        /// <summary>Общий материал для цвета (кешируется).</summary>
        public static Material Lit(Color c, float smoothness = 0.25f)
        {
            Color32 k = c;
            int key = (k.r << 24) | (k.g << 16) | (k.b << 8) | k.a;
            Material m;
            if (s_Cache.TryGetValue(key, out m) && m != null) return m;
            m = NewLit(c, smoothness);
            s_Cache[key] = m;
            return m;
        }

        static Shader s_Unlit;

        /// <summary>Материал без освещения (светится ровным цветом) - для неба, колонн, теней.</summary>
        public static Material Unlit(Color c)
        {
            if (s_Unlit == null) s_Unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (s_Unlit == null) s_Unlit = Shader.Find("Unlit/Color");
            if (s_Unlit == null) return NewLit(c, 0f);
            var m = new Material(s_Unlit);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }

        public static Font UIFont
        {
            get
            {
                if (s_Font == null)
                {
                    s_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    if (s_Font == null) s_Font = Font.CreateDynamicFontFromOSFont("Arial", 32);
                }
                return s_Font;
            }
        }

        /// <summary>
        /// Текст, висящий в воздухе. sizeMeters - размер области в метрах,
        /// fontSize - в "пикселях" (100 пикселей = 10 см высоты букв).
        /// Текст виден со стороны, куда смотрит -Z родителя (то есть спереди, если родитель повёрнут "от тебя").
        /// </summary>
        public static Text WorldText(Transform parent, string name, string content, int fontSize, Color color,
            Vector2 sizeMeters, Vector3 localPos, TextAnchor anchor = TextAnchor.MiddleCenter, bool outline = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = sizeMeters * 1000f;
            rt.localScale = Vector3.one * 0.001f;
            rt.localPosition = localPos;

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 3f; // чтобы буквы не были мыльными в шлеме

            var tgo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            tgo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            var t = tgo.GetComponent<Text>();
            t.font = UIFont;
            t.fontSize = fontSize;
            t.color = color;
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.text = content;

            if (outline)
            {
                var o = tgo.AddComponent<Outline>();
                o.effectColor = new Color(0f, 0f, 0f, 0.85f);
                o.effectDistance = new Vector2(3f, -3f);
            }
            return t;
        }

        /// <summary>Горизонтальное "вперёд" для камеры (без наклона вверх/вниз).</summary>
        public static Vector3 FlatForward(Transform head)
        {
            Vector3 f = head.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.01f)
            {
                f = head.up;
                f.y = 0f;
            }
            if (f.sqrMagnitude < 0.01f) return Vector3.forward;
            return f.normalized;
        }
    }
}
