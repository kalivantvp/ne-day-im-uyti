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
        // ---------- общие помощники для экранов ----------

        Pose FrontPose(float distance, float yOffset)
        {
            Vector3 f = GameUtil.FlatForward(head);
            Vector3 p = head.position + f * distance + Vector3.up * yOffset;
            if (!XRSettings.isDeviceActive) p.y = head.position.y - 0.08f;
            return new Pose(p, Quaternion.LookRotation(f));
        }

        void ClearScreens()
        {
            if (menuRoot != null) Destroy(menuRoot);
            if (pauseRoot != null) Destroy(pauseRoot);
            if (resultRoot != null) Destroy(resultRoot);
            if (hudRoot != null) Destroy(hudRoot);
            menuRoot = pauseRoot = resultRoot = hudRoot = null;
            timerText = scoreText = bannerText = null;
            statusText = null;
            infoText = null;
            diffButtons = null;
        }

        void ClearMenuOverlay()
        {
            if (menuRoot != null) Destroy(menuRoot);
            if (pauseRoot != null) Destroy(pauseRoot);
            menuRoot = pauseRoot = null;
            statusText = null;
            infoText = null;
            diffButtons = null;
        }

        void ClearAnimals()
        {
            foreach (var a in animals) if (a != null) Destroy(a.gameObject);
            animals.Clear();
            boss = null;
        }

        void SetAnimalsVisible(bool visible)
        {
            for (int i = 0; i < animals.Count; i++)
            {
                if (animals[i] != null) animals[i].gameObject.SetActive(visible);
            }
        }

        static void NoCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c == null) return;
            c.enabled = false;
            Destroy(c);
        }

        static GameObject MakeSlab(Transform parent, Vector2 size, Vector3 localPos, Color color)
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            NoCollider(slab);
            slab.transform.SetParent(parent, false);
            slab.transform.localPosition = localPos;
            slab.transform.localScale = new Vector3(size.x, size.y, 0.03f);
            var r = slab.GetComponent<Renderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.sharedMaterial = GameUtil.Lit(color, 0.1f);
            return slab;
        }

        GameObject MakeBoard(Pose pose, string name, Vector2 size)
        {
            var root = new GameObject(name);
            root.transform.SetPositionAndRotation(pose.position, pose.rotation);
            MakeSlab(root.transform, size + new Vector2(0.04f, 0.04f), new Vector3(0f, 0f, 0.012f), new Color(0.42f, 0.10f, 0.09f))
                .transform.localScale = new Vector3(size.x + 0.04f, size.y + 0.04f, 0.03f);
            MakeSlab(root.transform, size, Vector3.zero, Wood).transform.localScale = new Vector3(size.x, size.y, 0.04f);
            return root;
        }

        Transform NewBoard(string name, Vector2 size)
        {
            Time.timeScale = 1f;
            ClearScreens();
            phase = Phase.Menu;
            SetInteractionMode(false);
            statusRefresh = 0f;
            Pose pose = FrontPose(UiDistance, -0.04f);
            menuRoot = MakeBoard(pose, name, size);
            return menuRoot.transform;
        }

        void Say(string message)
        {
            Transform anchor = pauseRoot != null ? pauseRoot.transform : (menuRoot != null ? menuRoot.transform : null);
            Vector3 p = anchor != null ? anchor.position - anchor.forward * 0.3f + Vector3.up * 0.4f : head.position + head.forward;
            FloatingText.Spawn(p, message, Accent, 1.3f, 2.5f);
        }

        // ---------- главное меню ----------

        void ShowMenu()
        {
            Time.timeScale = 1f;
            ClearAnimals();
            mode = Mode.Arcade;
            cfg = null;

            Transform t = NewBoard("MainMenu", new Vector2(1.15f, 1.05f));
            float z = -0.025f;

            GameUtil.WorldText(t, "Title", GameConfig.GameTitle, 96, Accent, new Vector2(1.10f, 0.18f), new Vector3(0f, 0.38f, z));
            GameUtil.WorldText(t, "Sub", "Они пляшут и улыбаются. Не дай им уйти в чащу.", 36,
                Color.white, new Vector2(1.08f, 0.10f), new Vector3(0f, 0.24f, z));

            Vector3 btn = new Vector3(0.76f, 0.16f, 0.06f);

            ChopButton.Create(t, new Vector3(0f, 0.06f, -0.05f), btn, new Color(0.22f, 0.50f, 0.32f),
                "НАЧАТЬ ИГРУ", 52, ShowPlayMenu);

            ChopButton.Create(t, new Vector3(0f, -0.14f, -0.05f), btn, new Color(0.24f, 0.34f, 0.48f),
                "НАСТРОЙКИ", 48, () => ShowSettings(false));

            ChopButton.Create(t, new Vector3(0f, -0.34f, -0.05f), btn, new Color(0.55f, 0.18f, 0.18f),
                "ВЫХОД", 46, QuitGame);

            string hint = XRSettings.isDeviceActive
                ? "Меню: щипок любой рукой или курок  |  Перехват топора: кулак другой рукой / Grip  |  Пауза: ладонь к себе + щипок"
                : "Меню: клик мышью   |   Бой: WASD, ПКМ — обзор, ЛКМ — удар, Esc — пауза";
            GameUtil.WorldText(t, "Hint", hint, 24, new Color(1f, 0.95f, 0.8f), new Vector2(1.10f, 0.07f), new Vector3(0f, -0.47f, z));
        }

        void ShowPlayMenu()
        {
            Transform t = NewBoard("PlayMenu", new Vector2(1.2f, 1.0f));
            float z = -0.025f;

            GameUtil.WorldText(t, "Title", "ВЫБОР РЕЖИМА", 80, Accent, new Vector2(1.15f, 0.15f), new Vector3(0f, 0.38f, z));

            Vector3 big = new Vector3(0.52f, 0.22f, 0.06f);
            ChopButton.Create(t, new Vector3(-0.30f, 0.10f, -0.05f), big, new Color(0.22f, 0.50f, 0.32f),
                "ИСТОРИЯ\n<size=26>звёзд: " + Progress.TotalChapterStars() + " / " + (Campaign.All.Length * 3) + "</size>", 50, ShowChapters);

            ChopButton.Create(t, new Vector3(0.30f, 0.10f, -0.05f), big, new Color(0.65f, 0.32f, 0.12f),
                "АРКАДА\n<size=26>три сложности</size>", 50, ShowArcadeMenu);

            ChopButton.Create(t, new Vector3(0f, -0.17f, -0.05f), new Vector3(0.76f, 0.17f, 0.06f), new Color(0.38f, 0.24f, 0.50f),
                "КУЗНИЦА   <size=30>монет: " + Progress.Coins + "</size>", 44, ShowShop);

            ChopButton.Create(t, new Vector3(0f, -0.39f, -0.05f), new Vector3(0.42f, 0.12f, 0.05f),
                new Color(0.50f, 0.26f, 0.14f), "НАЗАД", 36, ShowMenu);
        }

        // ---------- настройки ----------

        void ShowSettings(bool fromPause)
        {
            settingsFromPause = fromPause;
            Transform t;

            if (fromPause)
            {
                ClearMenuOverlay();
                Pose pose = FrontPose(UiDistance, -0.04f);
                pauseRoot = MakeBoard(pose, "SettingsOverlay", new Vector2(1.2f, 1.1f));
                t = pauseRoot.transform;
            }
            else
            {
                t = NewBoard("Settings", new Vector2(1.2f, 1.1f));
            }

            float z = -0.025f;
            GameUtil.WorldText(t, "Title", "НАСТРОЙКИ", 84, Accent, new Vector2(1.15f, 0.15f), new Vector3(0f, 0.43f, z));

            // Музыка
            int musicPct = Mathf.RoundToInt(Sfx.MusicVolume * 100f);
            GameUtil.WorldText(t, "MusicLbl", "Музыка: <b>" + musicPct + "%</b>", 42, Color.white,
                new Vector2(0.55f, 0.12f), new Vector3(-0.22f, 0.22f, z), TextAnchor.MiddleLeft);
            ChopButton.Create(t, new Vector3(0.22f, 0.22f, -0.05f), new Vector3(0.14f, 0.11f, 0.05f),
                new Color(0.45f, 0.20f, 0.20f), "-", 50, () => { Sfx.MusicVolume -= 0.1f; ShowSettings(settingsFromPause); });
            ChopButton.Create(t, new Vector3(0.40f, 0.22f, -0.05f), new Vector3(0.14f, 0.11f, 0.05f),
                new Color(0.22f, 0.48f, 0.30f), "+", 50, () => { Sfx.MusicVolume += 0.1f; ShowSettings(settingsFromPause); });

            // Звуки
            int sfxPct = Mathf.RoundToInt(Sfx.SfxVolume * 100f);
            GameUtil.WorldText(t, "SfxLbl", "Звуки: <b>" + sfxPct + "%</b>", 42, Color.white,
                new Vector2(0.55f, 0.12f), new Vector3(-0.22f, 0.06f, z), TextAnchor.MiddleLeft);
            ChopButton.Create(t, new Vector3(0.22f, 0.06f, -0.05f), new Vector3(0.14f, 0.11f, 0.05f),
                new Color(0.45f, 0.20f, 0.20f), "-", 50, () => { Sfx.SfxVolume -= 0.1f; ShowSettings(settingsFromPause); });
            ChopButton.Create(t, new Vector3(0.40f, 0.06f, -0.05f), new Vector3(0.14f, 0.11f, 0.05f),
                new Color(0.22f, 0.48f, 0.30f), "+", 50, () => { Sfx.SfxVolume += 0.1f; ShowSettings(settingsFromPause); });

            // Режим пространства + перекалибровка + сканирование
            string modeLabel = (XRSettings.isDeviceActive && !UseArena) ? "КОМНАТА" : "АРЕНА";
            ChopButton.Create(t, new Vector3(-0.36f, -0.14f, -0.05f), new Vector3(0.35f, 0.14f, 0.05f),
                new Color(0.18f, 0.42f, 0.46f), "РЕЖИМ:\n<size=24>" + modeLabel + "</size>", 26, ToggleArenaFromSettings);

            ChopButton.Create(t, new Vector3(0f, -0.14f, -0.05f), new Vector3(0.35f, 0.14f, 0.05f),
                new Color(0.24f, 0.46f, 0.34f), "КАЛИБРОВКА\n<size=22>якоря MR</size>", 24, RecalibrateSpace);

            ChopButton.Create(t, new Vector3(0.36f, -0.14f, -0.05f), new Vector3(0.35f, 0.14f, 0.05f),
                new Color(0.20f, 0.32f, 0.50f), "СКАН\n<size=22>комнаты</size>", 26, RequestRoomScan);

            statusText = GameUtil.WorldText(t, "Status", "", 26, new Color(0.85f, 0.95f, 1f),
                new Vector2(1.05f, 0.10f), new Vector3(0f, -0.29f, z));
            statusRefresh = 0f;

            ChopButton.Create(t, new Vector3(0f, -0.44f, -0.05f), new Vector3(0.44f, 0.12f, 0.05f),
                new Color(0.50f, 0.26f, 0.14f), "НАЗАД", 36, () =>
                {
                    if (settingsFromPause) ShowPauseMenu();
                    else ShowMenu();
                });
        }

        void ToggleArenaFromSettings()
        {
            if (!XRSettings.isDeviceActive)
            {
                scanMessage = "Режим КОМНАТА (MR) доступен в шлеме Quest";
                scanMessageUntil = Time.unscaledTime + 5f;
                statusRefresh = 0f;
                Say(scanMessage);
                return;
            }
            PlayerPrefs.SetInt("ndiu_arena", UseArena ? 0 : 1);
            PlayerPrefs.Save();
            ApplyArena();
            ShowSettings(settingsFromPause);
        }

        void QuitGame()
        {
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------- пауза ----------

        void PauseGame()
        {
            if (phase != Phase.Playing && phase != Phase.Countdown) return;
            phaseBeforePause = phase;
            phase = Phase.Paused;
            Time.timeScale = 0f;
            SetInteractionMode(false);
            if (hudRoot != null) hudRoot.SetActive(false);
            SetAnimalsVisible(false);
            Sfx.PlayUi(Sfx.Pause, 0.85f);
            ShowPauseMenu();
        }

        void ShowPauseMenu()
        {
            ClearMenuOverlay();
            Pose pose = FrontPose(UiDistance, -0.04f);
            pauseRoot = MakeBoard(pose, "PauseMenu", new Vector2(1.05f, 1.12f));
            Transform t = pauseRoot.transform;
            float z = -0.025f;

            GameUtil.WorldText(t, "Title", "ПАУЗА", 82, Accent, new Vector2(1.0f, 0.15f), new Vector3(0f, 0.43f, z));

            Vector3 btn = new Vector3(0.76f, 0.13f, 0.06f);

            ChopButton.Create(t, new Vector3(0f, 0.23f, -0.05f), btn, new Color(0.22f, 0.50f, 0.32f),
                "ПРОДОЛЖИТЬ", 42, ResumeGame);

            ChopButton.Create(t, new Vector3(0f, 0.07f, -0.05f), btn, new Color(0.60f, 0.34f, 0.14f),
                "НАЧАТЬ ЗАНОВО", 40, StartCountdown);

            ChopButton.Create(t, new Vector3(0f, -0.09f, -0.05f), btn, new Color(0.20f, 0.44f, 0.38f),
                "ПЕРЕКАЛИБРОВАТЬ MR", 34, RecalibrateSpace);

            ChopButton.Create(t, new Vector3(0f, -0.25f, -0.05f), btn, new Color(0.24f, 0.34f, 0.48f),
                "НАСТРОЙКИ", 40, () => ShowSettings(true));

            ChopButton.Create(t, new Vector3(0f, -0.41f, -0.05f), btn, new Color(0.52f, 0.18f, 0.18f),
                "В ГЛАВНОЕ МЕНЮ", 38, ReturnToMainMenu);
        }

        void ResumeGame()
        {
            if (phase != Phase.Paused) return;
            ClearMenuOverlay();
            Time.timeScale = 1f;
            phase = phaseBeforePause;
            SetAnimalsVisible(true);
            if (hudRoot != null) hudRoot.SetActive(true);
            SetInteractionMode(true);
            Sfx.PlayUi(Sfx.Click, 0.8f);
        }

        void ReturnToMainMenu()
        {
            Time.timeScale = 1f;
            if (finishRoutine != null) { StopCoroutine(finishRoutine); finishRoutine = null; }
            ClearAnimals();
            ShowMenu();
        }

        // ---------- аркада ----------

        void ShowArcadeMenu()
        {
            mode = Mode.Arcade;
            cfg = null;
            Transform t = NewBoard("Arcade", new Vector2(1.2f, 1.05f));
            float z = -0.025f;

            GameUtil.WorldText(t, "Title", "АРКАДА", 90, Accent, new Vector2(1.15f, 0.16f), new Vector3(0f, 0.40f, z));
            GameUtil.WorldText(t, "Sub", "Выберите сложность:", 40, Color.white, new Vector2(1.15f, 0.08f), new Vector3(0f, 0.30f, z));

            diffButtons = new ChopButton[3];
            for (int i = 0; i < 3; i++)
            {
                var d = (Difficulty)i;
                var s = GameConfig.Get(d);
                float x = (i - 1) * 0.38f;
                diffButtons[i] = ChopButton.Create(t, new Vector3(x, 0.14f, -0.05f), new Vector3(0.35f, 0.22f, 0.06f),
                    s.color, s.title + "\n<size=26>" + Mathf.RoundToInt(s.roundTime) + " сек</size>", 40,
                    () => SelectDifficulty(d));
            }

            infoText = GameUtil.WorldText(t, "Info", "", 34, new Color(1f, 0.95f, 0.8f),
                new Vector2(1.1f, 0.22f), new Vector3(0f, -0.07f, z));

            ChopButton.Create(t, new Vector3(0f, -0.28f, -0.05f), new Vector3(0.6f, 0.2f, 0.07f),
                new Color(0.22f, 0.50f, 0.32f), "СТАРТ!", 72, StartCountdown);

            ChopButton.Create(t, new Vector3(-0.40f, -0.44f, -0.05f), new Vector3(0.34f, 0.11f, 0.05f),
                new Color(0.55f, 0.28f, 0.12f), "НАЗАД", 34, ShowPlayMenu);

            RefreshMenu();
        }

        void SelectDifficulty(Difficulty d)
        {
            difficulty = d;
            PlayerPrefs.SetInt("ndiu_diff", (int)d);
            RefreshMenu();
        }

        void RefreshMenu()
        {
            if (diffButtons == null) return;
            for (int i = 0; i < diffButtons.Length; i++)
                if (diffButtons[i] != null) diffButtons[i].SetSelected(i == (int)difficulty);

            if (infoText != null)
            {
                int best = PlayerPrefs.GetInt("ndiu_best_" + (int)difficulty, 0);
                int stars = PlayerPrefs.GetInt("ndiu_stars_" + (int)difficulty, 0);
                string record = best > 0
                    ? "Рекорд: <b>" + best + "</b>  ·  звёзд: <b>" + stars + " / 3</b>"
                    : "Рекорд пока не установлен";
                infoText.text = GameConfig.Get(difficulty).description + "\n" + record;
            }
        }

        // ---------- история ----------

        void ShowChapters()
        {
            Transform t = NewBoard("Chapters", new Vector2(1.2f, 1.2f));
            float z = -0.025f;

            GameUtil.WorldText(t, "Title", "ИСТОРИЯ", 90, Accent, new Vector2(1.15f, 0.16f), new Vector3(0f, 0.50f, z));

            for (int i = 0; i < Campaign.All.Length; i++)
            {
                var ch = Campaign.All[i];
                bool unlocked = Progress.ChapterUnlocked(i);
                int st = Progress.ChapterStars(i);
                string state = unlocked ? (st > 0 ? "звёзд: " + st + "/3" : "новая") : "закрыта";
                string label = (i + 1) + ". " + ch.title + "   <size=26>" + state + "</size>";

                Color c = !unlocked ? Gray : (ch.boss ? new Color(0.60f, 0.10f, 0.12f) : new Color(0.20f, 0.42f, 0.28f));
                int idx = i;
                ChopButton.Create(t, new Vector3(0f, 0.32f - i * 0.15f, -0.05f), new Vector3(1.0f, 0.13f, 0.06f), c, label, 40,
                    () =>
                    {
                        if (Progress.ChapterUnlocked(idx)) StartChapterStory(idx);
                        else Say("Сначала пройдите предыдущую главу");
                    });
            }

            ChopButton.Create(t, new Vector3(0f, -0.50f, -0.05f), new Vector3(0.4f, 0.11f, 0.05f),
                new Color(0.55f, 0.28f, 0.12f), "НАЗАД", 34, ShowPlayMenu);
        }

        void StartChapterStory(int index)
        {
            mode = Mode.Campaign;
            chapterIndex = index;
            ShowStory("ГЛАВА " + (index + 1) + ": " + chapter.title, chapter.intro, chapter.GoalLine(), "В БОЙ!", StartCountdown, 0);
        }

        void ShowStory(string title, string[] pages, string goalLine, string lastLabel, System.Action onDone, int page)
        {
            Transform t = NewBoard("Story", new Vector2(1.2f, 0.95f));
            float z = -0.025f;
            bool last = page >= pages.Length - 1;

            GameUtil.WorldText(t, "Title", title, 58, Accent, new Vector2(1.15f, 0.12f), new Vector3(0f, 0.38f, z));
            GameUtil.WorldText(t, "Page", pages[page], 44, Color.white, new Vector2(1.1f, 0.5f), new Vector3(0f, 0.08f, z));

            if (last && !string.IsNullOrEmpty(goalLine))
                GameUtil.WorldText(t, "Goal", goalLine, 36, Accent, new Vector2(1.1f, 0.12f), new Vector3(0f, -0.24f, z));

            GameUtil.WorldText(t, "Num", (page + 1) + " / " + pages.Length, 26, new Color(0.8f, 0.8f, 0.8f),
                new Vector2(0.2f, 0.06f), new Vector3(0.48f, -0.41f, z));

            ChopButton.Create(t, new Vector3(0f, -0.38f, -0.05f), new Vector3(0.55f, 0.15f, 0.06f),
                new Color(0.22f, 0.50f, 0.32f), last ? lastLabel : "ДАЛЬШЕ", 52,
                () =>
                {
                    if (last) onDone();
                    else ShowStory(title, pages, goalLine, lastLabel, onDone, page + 1);
                });
        }

        // ---------- кузница ----------

        void ShowShop()
        {
            Transform t = NewBoard("Shop", new Vector2(1.2f, 1.2f));
            float z = -0.025f;

            GameUtil.WorldText(t, "Title", "КУЗНИЦА ЗАХАРА", 66, Accent, new Vector2(1.15f, 0.12f), new Vector3(0f, 0.52f, z));
            GameUtil.WorldText(t, "Coins", "Монет: <b><color=#ffd633>" + Progress.Coins + "</color></b>", 52, Color.white,
                new Vector2(1.1f, 0.09f), new Vector3(0f, 0.41f, z));

            for (int i = 0; i < 4; i++)
            {
                var up = (Upgrade)i;
                float y = 0.24f - i * 0.18f;
                GameUtil.WorldText(t, "Up" + i, Progress.Describe(up), 38, Color.white, new Vector2(0.78f, 0.15f),
                    new Vector3(-0.17f, y, z), TextAnchor.MiddleLeft);

                int cost = Progress.Cost(up);
                string lbl = cost < 0 ? "МАКС" : "КУПИТЬ\n<size=28>" + cost + "</size>";
                Color col = cost < 0 ? Gray : (Progress.Coins >= cost ? new Color(0.22f, 0.50f, 0.32f) : new Color(0.45f, 0.15f, 0.15f));
                ChopButton.Create(t, new Vector3(0.43f, y, -0.05f), new Vector3(0.28f, 0.15f, 0.06f), col, lbl, 36,
                    () => BuyUpgrade(up));
            }

            GameUtil.WorldText(t, "Tip", "Монеты начисляются за зверьков и пройденные главы.", 26, new Color(1f, 0.95f, 0.8f),
                new Vector2(1.1f, 0.06f), new Vector3(0f, -0.45f, z));

            ChopButton.Create(t, new Vector3(0f, -0.53f, -0.05f), new Vector3(0.4f, 0.1f, 0.05f),
                new Color(0.55f, 0.28f, 0.12f), "НАЗАД", 32, ShowPlayMenu);
        }

        void BuyUpgrade(Upgrade up)
        {
            if (Progress.TryBuy(up))
            {
                Sfx.PlayUi(Sfx.Star, 0.8f);
                ShowShop();
                Say("Куплено!");
            }
            else if (Progress.Cost(up) < 0)
            {
                Say("Уже максимум");
            }
            else
            {
                Say("Не хватает монет");
            }
        }

    }
}
