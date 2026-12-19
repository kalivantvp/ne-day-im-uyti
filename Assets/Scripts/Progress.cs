using UnityEngine;

namespace NeDayImUyti
{
    public enum Upgrade { Blade = 0, Handle = 1, Hourglass = 2, Nose = 3 }

    /// <summary>
    /// Всё, что запоминается между запусками: монеты, купленные улучшения, пройденные главы.
    /// </summary>
    public static class Progress
    {
        public const int MaxLevel = 3;
        static readonly int[] Costs = { 60, 120, 220 };

        static readonly string[] Names =
        {
            "Острое лезвие", "Длинная рукоять", "Песочные часы", "Золотой нюх"
        };

        // {0} подставляется бонус текущего уровня
        static readonly string[] Descriptions =
        {
            "Шанс КРИТА (двойной урон): ",
            "Зона удара шире на ",
            "Дополнительное время раунда: +",
            "Золотых чаще, они дают больше секунд: +"
        };

        // ---------- монеты ----------

        public static int Coins
        {
            get { return PlayerPrefs.GetInt("ndiu_coins", 0); }
        }

        public static void AddCoins(int n)
        {
            PlayerPrefs.SetInt("ndiu_coins", Mathf.Max(0, Coins + n));
            PlayerPrefs.Save();
        }

        // ---------- улучшения ----------

        public static int Level(Upgrade u)
        {
            return Mathf.Clamp(PlayerPrefs.GetInt("ndiu_up_" + (int)u, 0), 0, MaxLevel);
        }

        public static string Name(Upgrade u) { return Names[(int)u]; }

        /// <summary>Цена следующего уровня или -1, если уже максимум.</summary>
        public static int Cost(Upgrade u)
        {
            int l = Level(u);
            return l >= MaxLevel ? -1 : Costs[l];
        }

        public static bool TryBuy(Upgrade u)
        {
            int cost = Cost(u);
            if (cost < 0 || Coins < cost) return false;
            PlayerPrefs.SetInt("ndiu_coins", Coins - cost);
            PlayerPrefs.SetInt("ndiu_up_" + (int)u, Level(u) + 1);
            PlayerPrefs.Save();
            return true;
        }

        public static string Describe(Upgrade u)
        {
            int l = Level(u);
            string now;
            switch (u)
            {
                case Upgrade.Blade: now = Mathf.RoundToInt(CritChance * 100f) + "%"; break;
                case Upgrade.Handle: now = Mathf.RoundToInt(HandleBonus * 100f) + " см"; break;
                case Upgrade.Hourglass: now = Mathf.RoundToInt(ExtraTime) + " сек"; break;
                default: now = Mathf.RoundToInt(GoldenChanceBonus * 100f) + "% и +" + Mathf.RoundToInt(GoldenSecondsBonus) + " сек"; break;
            }
            return Names[(int)u] + "  <color=#ffd633>ур. " + l + "/" + MaxLevel + "</color>\n"
                   + "<size=30>" + Descriptions[(int)u] + now + "</size>";
        }

        // ---------- эффекты улучшений ----------

        public static float CritChance { get { return 0.2f * Level(Upgrade.Blade); } }
        public static float HandleBonus { get { return 0.03f * Level(Upgrade.Handle); } }
        public static float ExtraTime { get { return 5f * Level(Upgrade.Hourglass); } }
        public static float GoldenChanceBonus { get { return 0.04f * Level(Upgrade.Nose); } }
        public static float GoldenSecondsBonus { get { return 1f * Level(Upgrade.Nose); } }

        /// <summary>Урон одного удара: обычно 1, а с острым лезвием иногда 2 (крит).</summary>
        public static int RollDamage(out bool crit)
        {
            crit = Random.value < CritChance;
            return crit ? 2 : 1;
        }

        // ---------- кампания ----------

        public static int ChapterStars(int chapter)
        {
            return PlayerPrefs.GetInt("ndiu_ch_" + chapter, 0);
        }

        public static void SetChapterStars(int chapter, int stars)
        {
            if (stars > ChapterStars(chapter))
            {
                PlayerPrefs.SetInt("ndiu_ch_" + chapter, stars);
                PlayerPrefs.Save();
            }
        }

        public static bool ChapterUnlocked(int chapter)
        {
            return chapter <= 0 || ChapterStars(chapter - 1) > 0;
        }

        public static int TotalChapterStars()
        {
            int n = 0;
            for (int i = 0; i < Campaign.All.Length; i++) n += ChapterStars(i);
            return n;
        }
    }
}
