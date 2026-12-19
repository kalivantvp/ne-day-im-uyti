using UnityEngine;

namespace NeDayImUyti
{
    public enum Difficulty { Easy = 0, Normal = 1, Hard = 2 }

    public class DifficultySettings
    {
        public string title;
        public string description;
        public Color color;
        public float roundTime;
        public float spawnInterval;
        public int maxAlive;
        public float danceTime;
        public float fleeTime;
        public float fleeSpeed;
        public float animalSize;
        public float relocateEvery;
        public float minHitSpeed;
        public float maxSpawnDistance;
        public float scoreMultiplier;
        public int targetScore;
        public float[] hpWeights;
        public float walkSpeed;

        public DifficultySettings Clone()
        {
            return (DifficultySettings)MemberwiseClone();
        }
    }

    public static class GameConfig
    {
        public const string GameTitle = "НЕ ДАЙ ИМ УЙТИ";

        // Топор
        public const float AxeLength = 0.72f;
        public const float AxeGripFraction = 0.22f;
        public const float AxeForwardTiltDegrees = 52f;
        public const float AxeHitRadius = 0.14f;
        public const float SwingMemory = 0.18f;
        public const float SwingMemoryFactor = 0.85f;
        public const float SwingSoundSpeed = 2.4f;

        // Зверьки (высота спавна поднята на уровень пояса/груди)
        public const float AnimalYawOffset = 0f;
        public const float AnimalElevation = 0.72f;
        public const float GoldenChance = 0.08f;
        public const float GoldenBonusSeconds = 3f;
        public const int BasePoints = 10;
        public const int HitPoints = 4;

        // Дистанция кольца вокруг игрока
        public const float ComfortMin = 0.55f;
        public const float ComfortMax = 1.25f;

        public static readonly DifficultySettings[] All = new DifficultySettings[]
        {
            new DifficultySettings
            {
                title = "ЛЁГКИЙ",
                description = "Зверьки крупнее, танцуют дольше и убегают медленно. Почти все погибают с одного удара.",
                color = new Color(0.30f, 0.75f, 0.35f),
                roundTime = 60f, spawnInterval = 2.4f, maxAlive = 3,
                danceTime = 7f, fleeTime = 1.8f, fleeSpeed = 0.45f,
                animalSize = 0.42f, relocateEvery = 0f, minHitSpeed = 1.4f,
                maxSpawnDistance = 1.6f, scoreMultiplier = 1f, targetScore = 450, walkSpeed = 0.10f,
                hpWeights = new float[] { 0.70f, 0.30f, 0f }
            },
            new DifficultySettings
            {
                title = "ОБЫЧНЫЙ",
                description = "Зверьки быстрее, многим нужно 2-3 удара. Очки x1.5.",
                color = new Color(0.95f, 0.70f, 0.20f),
                roundTime = 60f, spawnInterval = 1.7f, maxAlive = 4,
                danceTime = 5f, fleeTime = 1.5f, fleeSpeed = 0.7f,
                animalSize = 0.36f, relocateEvery = 0f, minHitSpeed = 1.8f,
                maxSpawnDistance = 1.8f, scoreMultiplier = 1.5f, targetScore = 800, walkSpeed = 0.18f,
                hpWeights = new float[] { 0.45f, 0.40f, 0.15f }
            },
            new DifficultySettings
            {
                title = "СЛОЖНЫЙ",
                description = "Быстрые, прыгучие и живучие: чаще нужно 2-3 удара. Очки x2.",
                color = new Color(0.85f, 0.25f, 0.25f),
                roundTime = 60f, spawnInterval = 1.1f, maxAlive = 6,
                danceTime = 3.5f, fleeTime = 1.2f, fleeSpeed = 1.0f,
                animalSize = 0.30f, relocateEvery = 1.6f, minHitSpeed = 2.1f,
                maxSpawnDistance = 2.0f, scoreMultiplier = 2f, targetScore = 1400, walkSpeed = 0.28f,
                hpWeights = new float[] { 0.20f, 0.45f, 0.35f }
            }
        };

        public static DifficultySettings Get(Difficulty d)
        {
            return All[(int)d];
        }
    }

    public interface IHittable
    {
        float MinHitSpeed { get; }
        bool CanBeHit { get; }
        void OnAxeHit(Vector3 point, float speed);
    }
}
