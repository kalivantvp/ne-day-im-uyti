using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR;

namespace NeDayImUyti
{
    public partial class GameManager
    {
        // ---------- HUD: пауза слева, таймер сверху, очки справа ----------

        void BuildHud()
        {
            hudRoot = new GameObject("HUD");
            hudRoot.transform.localScale = Vector3.one * 0.9f;
            Transform t = hudRoot.transform;
            Color back = new Color(0.04f, 0.05f, 0.08f);
            Color frame = new Color(0.42f, 0.10f, 0.09f);

            // Кнопки паузы и быстрой перекалибровки MR слева (крупные и на удобной высоте для рук)
            ChopButton.Create(t, new Vector3(-0.68f, 0.14f, 0.01f), new Vector3(0.42f, 0.16f, 0.05f),
                new Color(0.28f, 0.22f, 0.30f), "ПАУЗА", 38, PauseGame);
            ChopButton.Create(t, new Vector3(-0.68f, -0.05f, 0.01f), new Vector3(0.42f, 0.13f, 0.05f),
                new Color(0.18f, 0.40f, 0.36f), "КАЛИБРОВКА", 26, RecalibrateSpace);

            // Таймер сверху по центру
            MakeSlab(t, new Vector2(0.46f, 0.26f), new Vector3(0f, 0.25f, 0.025f), frame);
            MakeSlab(t, new Vector2(0.43f, 0.23f), new Vector3(0f, 0.25f, 0.02f), back);
            timerText = GameUtil.WorldText(t, "Timer", "", 140, Color.white, new Vector2(0.42f, 0.22f), new Vector3(0f, 0.25f, 0f));

            // Баннер под таймером
            bannerText = GameUtil.WorldText(t, "Banner", "", 50, Accent, new Vector2(1.2f, 0.14f), new Vector3(0f, 0.07f, 0f));

            // Очки справа
            MakeSlab(t, new Vector2(0.50f, 0.80f), new Vector3(0.78f, -0.05f, 0.025f), frame);
            MakeSlab(t, new Vector2(0.47f, 0.77f), new Vector3(0.78f, -0.05f, 0.02f), back);
            scoreText = GameUtil.WorldText(t, "Score", "", 40, Color.white, new Vector2(0.45f, 0.74f), new Vector3(0.78f, -0.05f, 0f));

            Pose p = FrontPose(1.50f, 0.22f);
            hudRoot.transform.position = p.position;
            hudRoot.transform.rotation = p.rotation;
            hudTarget = p.position;
        }

        void UpdateHud()
        {
            if (hudRoot == null || head == null) return;

            Vector3 flat = GameUtil.FlatForward(head);
            Vector3 toHud = hudRoot.transform.position - head.position;
            toHud.y = 0f;
            if (toHud.sqrMagnitude < 0.01f || Vector3.Angle(flat, toHud) > 35f)
            {
                hudTarget = head.position + flat * 1.50f + Vector3.up * 0.22f;
            }
            hudRoot.transform.position = Vector3.Lerp(hudRoot.transform.position, hudTarget, Time.deltaTime * 3f);
            Vector3 look = hudRoot.transform.position - head.position;
            if (look.sqrMagnitude > 0.0001f)
            {
                hudRoot.transform.rotation = Quaternion.Slerp(hudRoot.transform.rotation,
                    Quaternion.LookRotation(look), Time.deltaTime * 6f);
            }

            hudRefresh -= Time.deltaTime;
            if (hudRefresh > 0f) return;
            hudRefresh = 0.1f;

            if (timerText == null || scoreText == null || bannerText == null) return;

            int mult = Mathf.Min(1 + combo / 3, 5);
            int secs = Mathf.Max(0, Mathf.CeilToInt(timeLeft));
            string timeColor = (phase == Phase.Playing && timeLeft <= 10f) ? "#ff6a5a" : "#ffffff";
            timerText.text = "<color=" + timeColor + "><b>" + secs + "</b></color>";

            string goalLine = "";
            if (mode == Mode.Campaign)
            {
                if (chapter.boss) goalLine = "<size=34><color=#ff9a8a>Победи Короля!</color></size>\n";
                else goalLine = "<size=40><color=#9be8a0>Цель: <b>" + kills + "/" + chapter.killGoal + "</b></color></size>\n";
            }
            else if (phase == Phase.Playing)
            {
                float target = Cfg.targetScore;
                if (starsNow >= 3) goalLine = "<size=34><color=#ffe08a>Все звёзды!</color></size>\n";
                else
                {
                    float next = starsNow == 0 ? target * 0.25f : (starsNow == 1 ? target * 0.55f : target);
                    goalLine = "<size=34><color=#ffe08a>До звезды " + (starsNow + 1) + ": " + Mathf.Max(0, Mathf.CeilToInt(next - score)) + "</color></size>\n";
                }
            }

            string escLine = (mode == Mode.Campaign && !chapter.boss)
                ? "Сбежало: <b>" + escaped + "/" + chapter.maxEscaped + "</b>"
                : "Сбежало: <b>" + escaped + "</b>";

            scoreText.text = "<size=32><color=#bbbbbb>ОЧКИ</color></size>\n<size=100><b><color=#ffd633>" + score + "</color></b></size>\n"
                             + goalLine
                             + "<size=40>Комбо: <b>x" + mult + "</b></size>\n"
                             + "<size=40>" + escLine + "</size>\n"
                             + "<size=36><color=#ffd633>Монеты: <b>" + roundCoins + "</b></color></size>";

            bannerText.text = Time.time < bannerUntil ? banner : "";
        }

        // ---------- конец раунда ----------

        void FinishRound(bool win, string reason, float delay)
        {
            if (phase != Phase.Playing) return;
            phase = Phase.Result;
            finishRoutine = StartCoroutine(FinishRoutine(win, reason, delay));
        }

        IEnumerator FinishRoutine(bool win, string reason, float delay)
        {
            if (mode == Mode.Campaign)
            {
                if (win) SetBanner(chapter.boss ? "КОРОЛЬ ПОВЕРЖЕН!" : "ПОБЕДА!", delay + 0.5f);
                else SetBanner(reason, delay + 0.5f);
            }
            yield return new WaitForSeconds(delay);
            finishRoutine = null;
            EndRound(win, reason);
        }

        void EndRound(bool win, string reason)
        {
            phase = Phase.Result;
            Time.timeScale = 1f;
            SetInteractionMode(false);
            ClearAnimals();
            ClearScreens();

            if (mode == Mode.Campaign) EndCampaignRound(win, reason);
            else EndArcadeRound();
        }

        void EndArcadeRound()
        {
            int stars = StarsFor(score);
            int bestKey = (int)difficulty;
            int oldBest = PlayerPrefs.GetInt("ndiu_best_" + bestKey, 0);
            bool newRecord = score > oldBest;
            if (newRecord) PlayerPrefs.SetInt("ndiu_best_" + bestKey, score);
            if (stars > PlayerPrefs.GetInt("ndiu_stars_" + bestKey, 0)) PlayerPrefs.SetInt("ndiu_stars_" + bestKey, stars);
            PlayerPrefs.SetInt("ndiu_total", PlayerPrefs.GetInt("ndiu_total", 0) + kills);

            int coins = roundCoins + stars * 5;
            Progress.AddCoins(coins);
            PlayerPrefs.Save();

            Sfx.PlayUi(newRecord || stars >= 2 ? Sfx.Win : Sfx.Star, 0.85f);
            BuildResult(stars, newRecord, oldBest, coins);
        }

        int ChapterStarsEarned()
        {
            if (chapter.boss)
            {
                float f = timeLeft / Mathf.Max(1f, chapter.time + Progress.ExtraTime);
                return f > 0.45f ? 3 : (f > 0.2f ? 2 : 1);
            }
            if (escaped <= chapter.maxEscaped / 4) return 3;
            if (escaped <= chapter.maxEscaped / 2) return 2;
            return 1;
        }

        void EndCampaignRound(bool win, string reason)
        {
            int stars = 0;
            int coins = roundCoins;
            if (win)
            {
                stars = ChapterStarsEarned();
                Progress.SetChapterStars(chapterIndex, stars);
                coins += chapter.reward + stars * 10;
            }
            Progress.AddCoins(coins);
            PlayerPrefs.SetInt("ndiu_total", PlayerPrefs.GetInt("ndiu_total", 0) + kills);
            PlayerPrefs.Save();

            Sfx.PlayUi(win ? Sfx.Win : Sfx.Lose, 0.9f);
            BuildCampaignResult(win, reason, stars, coins);
        }

        void BuildCampaignResult(bool win, string reason, int stars, int coins)
        {
            Pose pose = FrontPose(UiDistance, -0.05f);
            resultRoot = MakeBoard(pose, "Result", new Vector2(1.2f, 1.05f));
            Transform t = resultRoot.transform;
            float z = -0.025f;

            GameUtil.WorldText(t, "Title", win ? "ГЛАВА ПРОЙДЕНА!" : "ПОРАЖЕНИЕ", 76,
                win ? Accent : new Color(1f, 0.5f, 0.45f), new Vector2(1.15f, 0.13f), new Vector3(0f, 0.43f, z));
            GameUtil.WorldText(t, "Chapter", "Глава " + (chapterIndex + 1) + ": " + chapter.title, 40, Color.white,
                new Vector2(1.15f, 0.07f), new Vector3(0f, 0.33f, z));

            if (win)
            {
                for (int i = 0; i < 3; i++) MakeStar(t, new Vector3((i - 1) * 0.16f, 0.21f, -0.04f), i < stars);
            }
            else
            {
                GameUtil.WorldText(t, "Reason", reason, 44, Accent, new Vector2(1.1f, 0.09f), new Vector3(0f, 0.21f, z));
            }

            GameUtil.WorldText(t, "Narrator", "<color=#bfe3ff>" + Campaign.Narrator + ":</color>\n" + (win ? chapter.win : chapter.lose), 38,
                new Color(0.95f, 0.95f, 0.95f), new Vector2(1.1f, 0.34f), new Vector3(0f, -0.02f, z));

            GameUtil.WorldText(t, "Stats", "Убито: " + kills + "   Сбежало: " + escaped + "   Очки: " + score + "   Лучшее комбо: " + bestCombo,
                28, new Color(0.9f, 0.9f, 0.9f), new Vector2(1.15f, 0.06f), new Vector3(0f, -0.23f, z));
            GameUtil.WorldText(t, "Coins", "Монеты: <b><color=#ffd633>+" + coins + "</color></b>  (всего " + Progress.Coins + ")", 42,
                Color.white, new Vector2(1.15f, 0.08f), new Vector3(0f, -0.31f, z));

            Vector3 size = new Vector3(0.36f, 0.14f, 0.06f);
            float y = -0.43f;
            if (win)
            {
                bool lastChapter = chapterIndex + 1 >= Campaign.All.Length;
                ChopButton.Create(t, new Vector3(-0.39f, y, -0.05f), size, new Color(0.22f, 0.50f, 0.32f),
                    lastChapter ? "ФИНАЛ" : "ДАЛЬШЕ", 38, () =>
                    {
                        if (lastChapter) ShowStory("ФИНАЛ", Campaign.Finale.Split(new[] { "\n\n" }, System.StringSplitOptions.None), "", "В МЕНЮ", ShowMenu, 0);
                        else StartChapterStory(chapterIndex + 1);
                    });
                ChopButton.Create(t, new Vector3(0f, y, -0.05f), size, new Color(0.55f, 0.28f, 0.12f), "ЕЩЁ РАЗ", 36, StartCountdown);
                ChopButton.Create(t, new Vector3(0.39f, y, -0.05f), size, new Color(0.20f, 0.32f, 0.50f), "В МЕНЮ", 34, ShowMenu);
            }
            else
            {
                ChopButton.Create(t, new Vector3(-0.39f, y, -0.05f), size, new Color(0.22f, 0.50f, 0.32f), "ЕЩЁ РАЗ", 36, StartCountdown);
                ChopButton.Create(t, new Vector3(0f, y, -0.05f), size, new Color(0.38f, 0.24f, 0.50f), "КУЗНИЦА", 32, ShowShop);
                ChopButton.Create(t, new Vector3(0.39f, y, -0.05f), size, new Color(0.20f, 0.32f, 0.50f), "В МЕНЮ", 34, ShowMenu);
            }
        }

        void BuildResult(int stars, bool newRecord, int oldBest, int coins)
        {
            Pose pose = FrontPose(UiDistance, -0.05f);
            resultRoot = MakeBoard(pose, "Result", new Vector2(1.2f, 1.0f));
            Transform t = resultRoot.transform;
            float z = -0.025f;

            string[] ranks = { "Новичок", "Дровосек", "Мастер топора", "Легенда леса" };

            GameUtil.WorldText(t, "Title", "РАУНД ОКОНЧЕН", 76, Accent, new Vector2(1.15f, 0.13f), new Vector3(0f, 0.40f, z));
            GameUtil.WorldText(t, "Score", "Очки: <b>" + score + "</b>", 70, Color.white, new Vector2(1.15f, 0.12f), new Vector3(0f, 0.28f, z));

            for (int i = 0; i < 3; i++) MakeStar(t, new Vector3((i - 1) * 0.16f, 0.15f, -0.04f), i < stars);

            GameUtil.WorldText(t, "Rank", "Ранг: <b>" + ranks[stars] + "</b>", 46, new Color(1f, 0.95f, 0.8f),
                new Vector2(1.15f, 0.08f), new Vector3(0f, 0.05f, z));

            string recordLine = newRecord
                ? "<color=#ffd633><b>НОВЫЙ РЕКОРД!</b></color>"
                : "До рекорда: " + (oldBest - score + 1) + " очков";
            GameUtil.WorldText(t, "Record", recordLine, 40, Color.white, new Vector2(1.15f, 0.07f), new Vector3(0f, -0.04f, z));

            GameUtil.WorldText(t, "Motivation", MotivationLine(stars), 36, new Color(0.85f, 1f, 0.85f),
                new Vector2(1.1f, 0.12f), new Vector3(0f, -0.14f, z));

            GameUtil.WorldText(t, "Stats",
                "Убито: " + kills + "   Сбежало: " + escaped + "   Лучшее комбо: " + bestCombo
                + (goldenKills > 0 ? "   Золотых: " + goldenKills : ""),
                28, new Color(0.9f, 0.9f, 0.9f), new Vector2(1.15f, 0.06f), new Vector3(0f, -0.24f, z));
            GameUtil.WorldText(t, "Coins", "Монеты: <b><color=#ffd633>+" + coins + "</color></b>  (всего " + Progress.Coins + ")", 40,
                Color.white, new Vector2(1.15f, 0.08f), new Vector3(0f, -0.32f, z));

            Vector3 size = new Vector3(0.36f, 0.14f, 0.06f);
            ChopButton.Create(t, new Vector3(-0.39f, -0.43f, -0.05f), size, new Color(0.22f, 0.50f, 0.32f), "ЕЩЁ РАЗ", 38, StartCountdown);
            ChopButton.Create(t, new Vector3(0f, -0.43f, -0.05f), size, new Color(0.38f, 0.24f, 0.50f), "КУЗНИЦА", 34, ShowShop);
            ChopButton.Create(t, new Vector3(0.39f, -0.43f, -0.05f), size, new Color(0.55f, 0.28f, 0.12f), "В МЕНЮ", 38, ShowMenu);
        }

        string MotivationLine(int stars)
        {
            if (stars >= 3)
            {
                if (difficulty == Difficulty.Easy) return "Все 3 звезды! Попробуйте уровень «Обычный».";
                if (difficulty == Difficulty.Normal) return "Все 3 звезды! На «Сложном» очки x2.";
                return "Максимальный результат на сложном уровне!";
            }
            if (stars == 2) return "Почти максимум — ещё немного до третьей звезды.";
            if (stars == 1) return "Неплохой заход. Улучшения в Кузнице помогут набрать больше.";
            return "Попробуйте ещё раз или улучшите топор в Кузнице.";
        }

        void MakeStar(Transform parent, Vector3 localPos, bool earned)
        {
            Color c = earned ? Gold : new Color(0.3f, 0.3f, 0.3f);
            for (int i = 0; i < 2; i++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Cube);
                NoCollider(q);
                q.transform.SetParent(parent, false);
                q.transform.localPosition = localPos;
                q.transform.localRotation = Quaternion.Euler(0f, 0f, i * 45f);
                q.transform.localScale = new Vector3(0.08f, 0.08f, 0.02f);
                var r = q.GetComponent<Renderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.sharedMaterial = GameUtil.Lit(c, earned ? 0.7f : 0.1f);
            }
        }

    }
}
