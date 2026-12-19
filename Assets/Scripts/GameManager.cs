using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Templates.MR;

namespace NeDayImUyti
{
    public partial class GameManager : MonoBehaviour
    {
        enum Phase { Loading, Menu, Countdown, Playing, Paused, Result }
        enum Mode { Arcade, Campaign }

        static readonly string[] Praise =
        {
            "Отлично!", "Так держать!", "Прямо в цель!", "Точный удар!", "Хорош!"
        };
        static readonly string[] EscapeLines =
        {
            "Сбежал! Не дай уйти следующему!", "Он растворился в темноте...", "Не дай им уйти!", "Упустил..."
        };
        static readonly Color Gold = new Color(1f, 0.82f, 0.2f);
        static readonly Color Wood = new Color(0.075f, 0.06f, 0.07f);
        static readonly Color Accent = new Color(0.90f, 0.22f, 0.18f);
        static readonly Color Gray = new Color(0.40f, 0.40f, 0.42f);

        Phase phase = Phase.Loading;
        Phase phaseBeforePause = Phase.Playing;
        Mode mode = Mode.Arcade;
        Camera cam;
        Transform head;
        Transform trackingSpace;
        Transform origin;
        AxeController axe;
        UiPointer uiPointer;
        PlayerMover mover;
        Arena arena;
        MrSpaceManager mrSpace;
        GameObject[] animalPrefabs;
        readonly List<Animal> animals = new List<Animal>();
        float editorFloorY;

        Difficulty difficulty = Difficulty.Normal;
        DifficultySettings cfg;
        DifficultySettings Cfg { get { return cfg != null ? cfg : GameConfig.Get(difficulty); } }

        int chapterIndex;
        Chapter chapter { get { return Campaign.All[Mathf.Clamp(chapterIndex, 0, Campaign.All.Length - 1)]; } }

        // UI экраны
        GameObject menuRoot;
        GameObject pauseRoot;
        ChopButton[] diffButtons;
        Text infoText;
        Text statusText;
        float statusRefresh;
        string scanMessage = "";
        float scanMessageUntil;
        bool settingsFromPause;

        // HUD
        GameObject hudRoot;
        Text timerText;
        Text scoreText;
        Text bannerText;
        Vector3 hudTarget;
        float hudRefresh;
        string banner = "";
        float bannerUntil;

        // результат
        GameObject resultRoot;

        // раунд
        float timeLeft, spawnTimer, elapsed, countdownT;
        int score, combo, bestCombo, kills, escaped, goldenKills, starsNow, planeFailStreak, roundCoins;
        string lastAnimal = "";
        bool tenSecWarned, bossHalfShown;
        Animal boss;
        bool pauseButtonWasDown;
        Coroutine finishRoutine;

        bool UseArena { get { return !XRSettings.isDeviceActive || PlayerPrefs.GetInt("ndiu_arena", 0) == 1; } }

        float UiDistance { get { return XRSettings.isDeviceActive ? 1.20f : 1.75f; } }

        float FloorY
        {
            get
            {
                if (XRSettings.isDeviceActive)
                {
                    if (mrSpace != null && mrSpace.HasDetectedFloor) return mrSpace.DetectedFloorY;
                    if (origin != null) return origin.position.y;
                }
                return editorFloorY;
            }
        }

        float SpawnHeightFor(float surfaceY)
        {
            float minComfortable = FloorY + GameConfig.AnimalElevation;
            float maxComfortable = head != null ? head.position.y - 0.25f : minComfortable + 0.4f;
            float y = Mathf.Max(surfaceY, minComfortable);
            return Mathf.Clamp(y, minComfortable, Mathf.Max(minComfortable, maxComfortable));
        }

        // ---------- запуск ----------

        void Awake()
        {
            CleanTemplate();
        }

        IEnumerator Start()
        {
            CleanTemplate();
            Sfx.Init();

            float waited = 0f;
            while (Camera.main == null && waited < 10f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            if (cam == null)
            {
                Debug.LogError("[NeDayImUyti] Main camera not found.");
                yield break;
            }

            head = cam.transform;
            trackingSpace = head.parent != null ? head.parent : new GameObject("TrackingSpace").transform;
            origin = trackingSpace.parent != null ? trackingSpace.parent : trackingSpace;
            if (cam.farClipPlane < 100f) cam.farClipPlane = 100f;

#if UNITY_EDITOR
            if (!XRSettings.isDeviceActive)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
            }
#endif

            RequestScenePermission();

            yield return null;
            CleanTemplate();

            var loaded = new List<GameObject>();
            foreach (var g in Resources.LoadAll<GameObject>("Animals"))
                if (g != null && g.transform.parent == null) loaded.Add(g);
            animalPrefabs = loaded.ToArray();
            difficulty = (Difficulty)Mathf.Clamp(PlayerPrefs.GetInt("ndiu_diff", 1), 0, 2);

            axe = AxeController.Create(trackingSpace);
            uiPointer = UiPointer.Create(trackingSpace);
            uiPointer.OnHandPauseGesture = PauseGame;

            editorFloorY = head.position.y - 1.15f;
            mrSpace = MrSpaceManager.Create(head, FloorY);
            mover = PlayerMover.Create(head, origin, trackingSpace);
            if (!XRSettings.isDeviceActive) mover.SetPitch(4f);
            ApplyArena();

            if (animalPrefabs.Length == 0)
                Debug.LogError("[NeDayImUyti] No animal prefabs found in Resources/Animals.");

            ShowMenu();

            yield return new WaitForSeconds(2f);
            CleanTemplate();
        }

        void OnDestroy()
        {
            Time.timeScale = 1f;
        }

        void RequestScenePermission()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            const string perm = "com.oculus.permission.USE_SCENE";
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(perm))
                UnityEngine.Android.Permission.RequestUserPermission(perm);
#endif
        }

        GameObject templateEnv;

        void SetTemplateEnvironment(bool visible)
        {
            if (templateEnv == null)
            {
                foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (mb != null && mb.GetType().Name == "FadeMaterial")
                    {
                        templateEnv = mb.transform.root.gameObject;
                        break;
                    }
                }
                if (templateEnv == null) templateEnv = GameObject.Find("Environment");
            }
            if (templateEnv != null && templateEnv != gameObject) templateEnv.SetActive(visible);
        }

        void ApplyArena()
        {
            bool on = UseArena;
            SetTemplateEnvironment(!on);
            if (mrSpace != null)
            {
                mrSpace.EnableTracking(true);
                mrSpace.SetAnchorVisualsVisible(!on && XRSettings.isDeviceActive);
            }
            if (on)
            {
                if (arena == null) arena = Arena.Create();
                if (mrSpace != null && mrSpace.WorldRoot != null && arena.transform.parent != mrSpace.WorldRoot)
                    arena.transform.SetParent(mrSpace.WorldRoot, true);
                arena.gameObject.SetActive(true);
                Vector3 c = new Vector3(head.position.x, FloorY, head.position.z);
                arena.transform.position = c;
                mover.Center = c;
            }
            else if (arena != null)
            {
                arena.gameObject.SetActive(false);
            }
            mover.Active = on && (phase == Phase.Playing || phase == Phase.Countdown);
        }

        void CleanTemplate()
        {
            var all = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var mb in all)
            {
                if (mb == null) continue;
                string n = mb.GetType().Name;
                if (n == "GoalManager")
                {
                    string[] fields = { "m_CoachingUIParent", "m_LearnButton", "m_LearnModal", "m_TapTooltip", "m_VideoPlayer" };
                    foreach (var f in fields) HideField(mb, f);
                    mb.enabled = false;
                }
                else if (n == "ObjectSpawner" || n == "ARInteractorSpawnTrigger")
                {
                    mb.enabled = false;
                }
            }

            foreach (var tmp in FindObjectsByType<TMPro.TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (tmp == null || string.IsNullOrEmpty(tmp.text)) continue;
                if (!tmp.text.Contains("Welcome to the MR Template")) continue;
                var canvas = tmp.GetComponentInParent<Canvas>();
                if (canvas != null) canvas.rootCanvas.gameObject.SetActive(false);
            }

            // Отключаем шаблонное Hand Menu (Player Settings на руке), Coaching UI и дублирующие лучи MR Template.
            string[] templateHidden = { "Hand Menu Setup MR Template Variant", "Coaching UI", "Spatial Panel Manipulator", "Near-Far Interactor", "Pinch Visual" };
            foreach (var tf in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (tf == null) continue;
                string goName = tf.gameObject.name;
                for (int i = 0; i < templateHidden.Length; i++)
                {
                    if (goName == templateHidden[i])
                    {
                        tf.gameObject.SetActive(false);
                        break;
                    }
                }
            }

            if (XRSettings.isDeviceActive)
            {
                var fc = FindFirstObjectByType<ARFeatureController>(FindObjectsInactive.Include);
                if (fc != null)
                {
                    fc.TogglePassthrough(true);
                    fc.TogglePlanes(true);
                    fc.TogglePlaneVisualization(false);
                }
            }
        }

        static void HideField(object owner, string fieldName)
        {
            var f = owner.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) return;
            var go = f.GetValue(owner) as GameObject;
            if (go != null) go.SetActive(false);
        }

        void SetInteractionMode(bool combat)
        {
            if (axe != null) axe.CombatActive = combat;
            if (uiPointer != null) uiPointer.PointerVisible = !combat;
            if (mover != null) mover.Active = UseArena && combat;
            Sfx.SetMusicDucked(!combat);
        }

        void Update()
        {
            if (phase == Phase.Loading) return;

            CheckPauseShortcut();

            if (phase == Phase.Playing || phase == Phase.Countdown)
            {
                EditorMouseSwing();
            }

            if (phase == Phase.Countdown) UpdateCountdown();
            else if (phase == Phase.Playing) UpdatePlaying();
            else if (phase == Phase.Menu || phase == Phase.Paused) UpdateMenuStatus();

            if (phase == Phase.Countdown || phase == Phase.Playing) UpdateHud();
        }

        void CheckPauseShortcut()
        {
            bool pressed = false;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame))
                pressed = true;

            if (XRSettings.isDeviceActive)
            {
                bool down = IsXrPauseDown(XRNode.LeftHand) || IsXrPauseDown(XRNode.RightHand);
                if (down && !pauseButtonWasDown) pressed = true;
                pauseButtonWasDown = down;
            }

            if (!pressed) return;

            if (phase == Phase.Playing || phase == Phase.Countdown) PauseGame();
            else if (phase == Phase.Paused) ResumeGame();
        }

        static bool IsXrPauseDown(XRNode node)
        {
            var d = InputDevices.GetDeviceAtXRNode(node);
            if (!d.isValid) return false;
            bool menuBtn = false;
            bool secBtn = false;
            d.TryGetFeatureValue(CommonUsages.menuButton, out menuBtn);
            d.TryGetFeatureValue(CommonUsages.secondaryButton, out secBtn);
            return menuBtn || secBtn;
        }

        // ---------- сканирование и перекалибровка MR-пространства ----------

        void RecalibrateSpace()
        {
            if (mrSpace != null)
            {
                mrSpace.Recalibrate(head, FloorY);
                mrSpace.SetAnchorVisualsVisible(!UseArena && XRSettings.isDeviceActive);
            }

            if (UseArena && arena != null && head != null)
            {
                Vector3 c = new Vector3(head.position.x, FloorY, head.position.z);
                arena.transform.position = c;
                if (mover != null) mover.Center = c;
            }

            if (menuRoot != null)
            {
                Pose p = FrontPose(UiDistance, -0.04f);
                menuRoot.transform.SetPositionAndRotation(p.position, p.rotation);
            }
            if (pauseRoot != null)
            {
                Pose p = FrontPose(UiDistance, -0.04f);
                pauseRoot.transform.SetPositionAndRotation(p.position, p.rotation);
            }
            if (hudRoot != null)
            {
                Pose p = FrontPose(1.50f, 0.22f);
                hudRoot.transform.SetPositionAndRotation(p.position, p.rotation);
                hudTarget = p.position;
            }

            scanMessage = mrSpace != null
                ? "Пространство перекалибровано (якорей: " + mrSpace.AnchorCount + ")"
                : "Пространство перекалибровано";
            scanMessageUntil = Time.unscaledTime + 5f;
            statusRefresh = 0f;
            Sfx.PlayUi(Sfx.Star, 0.7f);
            if (phase == Phase.Playing || phase == Phase.Countdown) SetBanner("MR-пространство обновлено", 2f);
            else Say(scanMessage);
        }

        void RequestRoomScan()
        {
            RequestRoomScanInner();
            Say(scanMessage);
        }

        void RequestRoomScanInner()
        {
#if UNITY_ANDROID || UNITY_EDITOR
            var list = new List<XRSessionSubsystem>();
            SubsystemManager.GetSubsystems(list);
            foreach (var sub in list)
            {
                var meta = sub as UnityEngine.XR.OpenXR.Features.Meta.MetaOpenXRSessionSubsystem;
                if (meta == null) continue;
                bool ok = meta.TryRequestSceneCapture();
                scanMessage = ok
                    ? "Запущено сканирование комнаты"
                    : "Откройте Настройки Quest -> Окружение -> Настройка пространства";
                scanMessageUntil = Time.unscaledTime + 8f;
                statusRefresh = 0f;
                return;
            }
#endif
            scanMessage = XRSettings.isDeviceActive
                ? "Откройте Настройки Quest -> Окружение -> Настройка пространства"
                : "Сканирование доступно в шлеме Quest";
            scanMessageUntil = Time.unscaledTime + 8f;
            statusRefresh = 0f;
        }

        void UpdateMenuStatus()
        {
            statusRefresh -= Time.unscaledDeltaTime;
            if (statusRefresh > 0f || statusText == null) return;
            statusRefresh = 1f;

            string line;
            if (Time.unscaledTime < scanMessageUntil)
            {
                line = scanMessage;
            }
            else if (!XRSettings.isDeviceActive)
            {
                line = "Режим: АРЕНА (ПК)";
            }
            else if (UseArena)
            {
                line = "Режим: АРЕНА (виртуальный лес)";
            }
            else
            {
                line = mrSpace != null ? mrSpace.GetStatusLine() : "Поверхности комнаты ещё не найдены";
            }
            statusText.text = line;
        }

        // ---------- обратный отсчёт и раунд ----------

        void StartCountdown()
        {
            if (animalPrefabs == null || animalPrefabs.Length == 0) return;

            if (finishRoutine != null) { StopCoroutine(finishRoutine); finishRoutine = null; }
            Time.timeScale = 1f;
            cfg = mode == Mode.Campaign ? chapter.BuildSettings() : GameConfig.Get(difficulty);

            ClearScreens();
            ClearAnimals();
            BuildHud();
            SetInteractionMode(true);

            score = combo = bestCombo = kills = escaped = goldenKills = starsNow = planeFailStreak = roundCoins = 0;
            elapsed = 0f;
            timeLeft = Cfg.roundTime + Progress.ExtraTime;
            spawnTimer = 0.5f;
            tenSecWarned = false;
            bossHalfShown = false;
            lastAnimal = "";
            countdownT = 3.2f;
            hudRefresh = 0f;
            phase = Phase.Countdown;
        }

        void UpdateCountdown()
        {
            countdownT -= Time.deltaTime;
            if (countdownT > 2.2f) SetBanner("3", 0.3f);
            else if (countdownT > 1.2f) SetBanner("2", 0.3f);
            else if (countdownT > 0.2f) SetBanner("1", 0.3f);
            else
            {
                phase = Phase.Playing;
                SetBanner("РУБИ!", 1.5f);
                Sfx.Play(Sfx.Combo, head.position, 0.7f);
                if (mode == Mode.Campaign && chapter.boss) SpawnBoss();
            }
        }

        void UpdatePlaying()
        {
            float dt = Time.deltaTime;
            elapsed += dt;
            timeLeft -= dt;

            spawnTimer -= dt;
            if (spawnTimer <= 0f)
            {
                TrySpawn();
                float ramp = Mathf.Lerp(1f, 0.65f, Mathf.Clamp01(elapsed / Mathf.Max(1f, Cfg.roundTime)));
                spawnTimer = Cfg.spawnInterval * ramp * Random.Range(0.8f, 1.2f);
            }

            if (!tenSecWarned && timeLeft <= 10f)
            {
                tenSecWarned = true;
                SetBanner("Последние 10 секунд!", 3f);
            }

            if (timeLeft <= 0f)
            {
                if (mode == Mode.Arcade) FinishRound(true, "", 0.01f);
                else FinishRound(false, "Время вышло!", 0.01f);
            }
        }

        void SetBanner(string text, float seconds)
        {
            banner = text;
            bannerUntil = Time.time + seconds;
            hudRefresh = 0f;
        }

        // ---------- появление зверьков ----------

        int PickHp(bool golden)
        {
            float[] w = Cfg.hpWeights;
            float total = w[0] + w[1] + w[2];
            float r = Random.value * total;
            int hp = r < w[0] ? 1 : (r < w[0] + w[1] ? 2 : 3);
            return golden ? hp + 1 : hp;
        }

        float GoldenChance()
        {
            float c = GameConfig.GoldenChance + Progress.GoldenChanceBonus;
            if (mode == Mode.Campaign) c += chapter.goldenBonus;
            return c;
        }

        float GoldenSeconds()
        {
            return GameConfig.GoldenBonusSeconds + Progress.GoldenSecondsBonus;
        }

        void Hook(Animal an)
        {
            an.Damaged += OnAnimalDamaged;
            an.Killed += OnAnimalKilled;
            an.Escaped += OnAnimalEscaped;
            animals.Add(an);
        }

        void TrySpawn()
        {
            animals.RemoveAll(a => a == null);
            int alive = 0;
            foreach (var a in animals) if (a.IsAlive) alive++;
            if (alive >= Cfg.maxAlive) return;

            Vector3 pos;
            bool onSurface;
            if (!FindSpawnPoint(out pos, out onSurface)) return;

            GameObject prefab = animalPrefabs[Random.Range(0, animalPrefabs.Length)];
            for (int i = 0; i < 5 && prefab.name == lastAnimal && animalPrefabs.Length > 1; i++)
                prefab = animalPrefabs[Random.Range(0, animalPrefabs.Length)];
            lastAnimal = prefab.name;

            bool golden = Random.value < GoldenChance();
            Hook(Animal.Create(prefab, pos, head, Cfg, golden, PickHp(golden), onSurface, Walkable));
        }

        void SpawnBoss()
        {
            Vector3 pos;
            bool onSurface;
            if (!FindSpawnPoint(out pos, out onSurface))
            {
                Vector3 f = GameUtil.FlatForward(head);
                pos = new Vector3(head.position.x + f.x * 1.3f, SpawnHeightFor(FloorY), head.position.z + f.z * 1.3f);
                onSurface = true;
            }

            GameObject prefab = Resources.Load<GameObject>("Animals/Corgi");
            if (prefab == null) prefab = animalPrefabs[Random.Range(0, animalPrefabs.Length)];

            boss = Animal.Create(prefab, pos, head, Cfg, false, chapter.bossHp, onSurface, Walkable, true, 2.0f);
            Hook(boss);
            SetBanner("Король Пушистиков вышел из чащи!", 3f);
            Sfx.Play(Sfx.Combo, pos, 0.85f);
        }

        bool IsOccupied(Vector3 p)
        {
            foreach (var a in animals)
            {
                if (a == null || !a.IsAlive) continue;
                Vector3 d = a.transform.position - p;
                d.y = 0f;
                if (d.sqrMagnitude < 0.35f * 0.35f) return true;
            }
            return false;
        }

        bool Walkable(Vector3 p)
        {
            if (UseArena)
            {
                if (mover == null) return true;
                Vector3 d = p - mover.Center;
                d.y = 0f;
                return d.magnitude < mover.Radius + 1f;
            }

            return mrSpace == null || mrSpace.IsPointOnRealSurface(p);
        }

        bool FindSpawnPoint(out Vector3 pos, out bool onSurface)
        {
            pos = Vector3.zero;
            onSurface = true;

            if (!UseArena && mrSpace != null)
            {
                Vector3 w;
                if (mrSpace.TryPickRealSurfacePoint(head, GameConfig.ComfortMin, Cfg.maxSpawnDistance, out w) && !IsOccupied(w))
                {
                    planeFailStreak = 0;
                    float elevatedY = SpawnHeightFor(w.y);
                    onSurface = Mathf.Abs(elevatedY - w.y) < 0.08f;
                    pos = new Vector3(w.x, elevatedY, w.z);
                    return true;
                }

                if (mrSpace.PlaneCount > 0 || mrSpace.BoundingBoxCount > 0)
                {
                    planeFailStreak++;
                    if (planeFailStreak < 5) return false;
                }
            }

            Vector3 f = GameUtil.FlatForward(head);
            for (int attempt = 0; attempt < 12; attempt++)
            {
                Vector3 dir = Quaternion.Euler(0f, Random.Range(-85f, 85f), 0f) * f;
                float dist = Random.Range(0.85f, GameConfig.ComfortMax);
                Vector3 w = new Vector3(head.position.x + dir.x * dist, SpawnHeightFor(FloorY), head.position.z + dir.z * dist);
                if (IsOccupied(w)) continue;
                pos = w;
                onSurface = false;
                return true;
            }
            return false;
        }

        // ---------- события: ранили / убили / сбежал ----------

        void OnAnimalDamaged(Animal a)
        {
            if (phase != Phase.Playing) return;
            int pts = Mathf.RoundToInt(GameConfig.HitPoints * Cfg.scoreMultiplier * (a.LastCrit ? 2f : 1f));
            score += pts;
            FloatingText.Spawn(a.Center + Vector3.up * 0.1f, "+" + pts, new Color(1f, 0.8f, 0.75f), 0.7f, 1f);
            if (a.LastCrit) FloatingText.Spawn(a.Center + Vector3.up * 0.3f, "КРИТ!", new Color(1f, 0.55f, 0.2f), 1f, 1.1f);

            if (a.IsBoss)
            {
                if (!bossHalfShown && a.Hp * 2 <= chapter.bossHp)
                {
                    bossHalfShown = true;
                    SetBanner("Король злится! Добивай!", 2.5f);
                }
            }
            else if (a.Hp == 1 && Random.value < 0.4f)
            {
                SetBanner("Добей!", 1.2f);
            }
            CheckStars();
        }

        void OnAnimalKilled(Animal a)
        {
            if (phase != Phase.Playing) return;

            kills++;
            combo++;
            if (combo > bestCombo) bestCombo = combo;

            int mult = Mathf.Min(1 + combo / 3, 5);
            int pts = Mathf.RoundToInt(GameConfig.BasePoints * mult * Cfg.scoreMultiplier * (a.IsGolden ? 3f : 1f) * (a.IsBoss ? 10f : 1f));
            score += pts;
            roundCoins += a.IsBoss ? 30 : (a.IsGolden ? 4 : 1);

            Vector3 p = a.Center + Vector3.up * 0.15f;
            FloatingText.Spawn(p, "+" + pts, a.IsGolden ? Gold : Color.white, 1f);
            if (a.LastCrit) FloatingText.Spawn(p + Vector3.up * 0.25f, "КРИТ!", new Color(1f, 0.55f, 0.2f), 1f, 1.1f);

            if (a.IsBoss)
            {
                Sfx.Play(Sfx.Win, p, 1f);
                FinishRound(true, "", 2.2f);
                return;
            }

            bool milestone = combo == 3 || combo == 5 || combo == 8 || (combo >= 12 && combo % 5 == 2);
            if (a.IsGolden)
            {
                goldenKills++;
                timeLeft += GoldenSeconds();
                FloatingText.Spawn(p + Vector3.up * 0.2f, "+" + Mathf.RoundToInt(GoldenSeconds()) + " сек!", Gold, 1.2f, 1.6f);
                SetBanner("Золотой зверёк! +" + Mathf.RoundToInt(GoldenSeconds()) + " сек!", 2.5f);
                Sfx.Play(Sfx.Star, p, 0.85f);
            }
            else if (milestone)
            {
                SetBanner(ComboLine(combo), 2.5f);
                Sfx.Play(Sfx.Combo, p, 0.85f);
            }
            else if (kills == 1)
            {
                SetBanner("Первый есть!", 2f);
            }
            else if (Random.value < 0.2f)
            {
                SetBanner(Praise[Random.Range(0, Praise.Length)], 1.5f);
            }

            CheckStars();

            if (mode == Mode.Campaign && !chapter.boss && kills >= chapter.killGoal)
            {
                SetBanner("Цель выполнена!", 2f);
                FinishRound(true, "", 1.8f);
            }
        }

        static string ComboLine(int c)
        {
            if (c == 3) return "Комбо x3!";
            if (c == 5) return "Пять подряд!";
            if (c == 8) return "Восемь подряд!";
            return c + " подряд!";
        }

        void OnAnimalEscaped(Animal a)
        {
            if (phase != Phase.Playing) return;
            escaped++;
            combo = 0;
            FloatingText.Spawn(a.Center + Vector3.up * 0.2f, "Сбежал!", new Color(1f, 0.45f, 0.4f), 1.1f);
            SetBanner(EscapeLines[Random.Range(0, EscapeLines.Length)], 2f);
            Sfx.Play(Sfx.Escape, a.Center, 0.8f);

            if (mode == Mode.Campaign && !chapter.boss && escaped > chapter.maxEscaped)
                FinishRound(false, "Сбежало слишком много зверьков!", 1.2f);
        }

        int StarsFor(int s)
        {
            float t = Cfg.targetScore;
            if (s >= t) return 3;
            if (s >= t * 0.55f) return 2;
            if (s >= t * 0.25f) return 1;
            return 0;
        }

        void CheckStars()
        {
            if (mode != Mode.Arcade) return;
            int s = StarsFor(score);
            if (s > starsNow)
            {
                starsNow = s;
                SetBanner(s == 3 ? "Все три звезды!" : "Звезда " + s + " из 3!", 2.5f);
                Sfx.Play(Sfx.Star, head.position, 0.75f);
            }
        }

#if UNITY_EDITOR
        void EditorMouseSwing()
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse == null || cam == null || !mouse.leftButton.wasPressedThisFrame) return;

            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            RaycastHit hit;
            if (Physics.Raycast(ray, out hit, 30f))
            {
                // Если клик по кнопке (например, ПАУЗА) — её обработает UiPointer, замах не нужен
                if (hit.collider.GetComponentInParent<ChopButton>() != null) return;
                if (axe != null) axe.EditorSwing();
                var h = hit.collider.GetComponentInParent<IHittable>();
                if (h != null && h.CanBeHit) h.OnAxeHit(hit.point, 5f);
            }
            else if (axe != null)
            {
                axe.EditorSwing();
            }
        }
#else
        void EditorMouseSwing() { }
#endif
    }
}
