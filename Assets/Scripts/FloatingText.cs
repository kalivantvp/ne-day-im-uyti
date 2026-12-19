using UnityEngine;
using UnityEngine.UI;

namespace NeDayImUyti
{
    /// <summary>Всплывающая надпись ("+30", "Ушёл!"): поднимается вверх, поворачивается к игроку и исчезает.</summary>
    public class FloatingText : MonoBehaviour
    {
        float life = 1.3f;
        float t;
        CanvasGroup group;
        Transform cam;

        public static void Spawn(Vector3 pos, string message, Color color, float scale = 1f, float life = 1.3f)
        {
            var go = new GameObject("FloatingText");
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;

            var f = go.AddComponent<FloatingText>();
            f.life = life;

            Text text = GameUtil.WorldText(go.transform, "t", message, 90, color, new Vector2(1.4f, 0.3f), Vector3.zero);
            f.group = text.transform.parent.gameObject.AddComponent<CanvasGroup>();

            if (Camera.main != null)
            {
                f.cam = Camera.main.transform;
                f.FaceCamera();
            }
        }

        void FaceCamera()
        {
            if (cam == null) return;
            Vector3 d = transform.position - cam.position;
            if (d.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(d);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            transform.position += Vector3.up * 0.35f * dt;
            FaceCamera();
            if (group != null)
            {
                float k = t / life;
                group.alpha = k < 0.6f ? 1f : Mathf.Clamp01(1f - (k - 0.6f) / 0.4f);
            }
            if (t >= life) Destroy(gameObject);
        }
    }
}
