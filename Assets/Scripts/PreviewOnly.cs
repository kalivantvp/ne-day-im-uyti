using UnityEngine;

namespace NeDayImUyti
{
    /// <summary>
    /// Вешается на "превью" - модели, которые расставлены в сцене, чтобы их было видно до запуска игры.
    /// Когда игра стартует, превью исчезает (игра сама создаёт зверьков и топор).
    /// </summary>
    public class PreviewOnly : MonoBehaviour
    {
        void Awake()
        {
            if (Application.isPlaying) Destroy(gameObject);
        }
    }
}
