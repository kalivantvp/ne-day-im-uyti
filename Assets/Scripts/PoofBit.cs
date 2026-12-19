using UnityEngine;

namespace NeDayImUyti
{
    /// <summary>Один шарик из облачка: летит, падает и тает.</summary>
    public class PoofBit : MonoBehaviour
    {
        public Vector3 velocity;
        public float life = 0.6f;

        float t;
        Vector3 startScale;

        void Start()
        {
            startScale = transform.localScale;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            velocity += Vector3.down * 3f * dt;
            transform.position += velocity * dt;
            float k = Mathf.Max(0f, 1f - t / life);
            transform.localScale = startScale * k;
            if (t >= life) Destroy(gameObject);
        }
    }
}
