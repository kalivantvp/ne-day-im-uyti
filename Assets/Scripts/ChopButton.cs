using UnityEngine;
using UnityEngine.Rendering;

namespace NeDayImUyti
{
    public class ChopButton : MonoBehaviour
    {
        public System.Action onClick;

        static float s_GlobalLock;

        Renderer rend;
        Color color;
        bool selected = true;
        bool hovered;
        float punchT = 1f;

        public bool CanClick { get { return Time.unscaledTime >= s_GlobalLock; } }

        public static ChopButton Create(Transform parent, Vector3 localPos, Vector3 size, Color color,
            string text, int fontSize, System.Action onClick)
        {
            var go = new GameObject("Button_" + text.Split('\n')[0]);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var b = go.AddComponent<ChopButton>();
            b.color = color;
            b.onClick = onClick;

            var box = go.AddComponent<BoxCollider>();
            box.size = size + new Vector3(0.02f, 0.02f, 0.02f);

            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var cc = cube.GetComponent<Collider>();
            cc.enabled = false;
            Destroy(cc);
            cube.transform.SetParent(go.transform, false);
            cube.transform.localScale = size;
            b.rend = cube.GetComponent<Renderer>();
            b.rend.shadowCastingMode = ShadowCastingMode.Off;

            GameUtil.WorldText(go.transform, "Label", text, fontSize, Color.white,
                new Vector2(size.x, size.y), new Vector3(0f, 0f, -size.z * 0.5f - 0.004f));

            b.Apply();
            return b;
        }

        public void SetSelected(bool value)
        {
            selected = value;
            Apply();
        }

        public void SetHovered(bool value)
        {
            if (hovered == value) return;
            hovered = value;
            if (hovered) Sfx.PlayUi(Sfx.Hover, 0.5f);
            Apply();
        }

        void Apply()
        {
            if (rend == null) return;
            Color c = selected ? color : color * 0.45f;
            if (hovered) c = Color.Lerp(c, Color.white, 0.28f);
            c.a = 1f;
            rend.sharedMaterial = GameUtil.Lit(c, hovered ? 0.35f : 0.2f);
        }

        void Update()
        {
            float s = hovered ? 1.05f : 1f;
            if (punchT < 1f)
            {
                punchT += Time.unscaledDeltaTime / 0.22f;
                s *= 1f + 0.10f * Mathf.Sin(Mathf.Clamp01(punchT) * Mathf.PI);
            }
            transform.localScale = Vector3.one * s;
        }

        public void Click(Vector3 hitPoint)
        {
            if (Time.unscaledTime < s_GlobalLock) return;
            s_GlobalLock = Time.unscaledTime + 0.28f;
            punchT = 0f;
            Sfx.PlayUi(Sfx.Click, 0.9f);
            if (onClick != null) onClick();
        }
    }
}
