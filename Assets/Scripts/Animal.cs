using UnityEngine;
using UnityEngine.Rendering;

namespace NeDayImUyti
{
    /// <summary>
    /// Один зверёк: появляется из облачка, танцует (анимация рисуется кодом),
    /// потом пытается убежать. Если ударить топором - лопается облачком.
    /// </summary>
    public class Animal : MonoBehaviour, IHittable
    {
        public enum State { Spawning, Dancing, Relocating, Fleeing, Dying, Gone }
        enum Dance { Hop, Twist, Wobble, Spin }

        public event System.Action<Animal> Damaged;
        public event System.Action<Animal> Killed;
        public event System.Action<Animal> Escaped;

        public bool IsGolden { get; private set; }
        public bool IsBoss { get; private set; }
        public bool LastCrit { get; private set; }
        public State Current { get { return state; } }
        public bool IsAlive
        {
            get { return state == State.Spawning || state == State.Dancing || state == State.Relocating || state == State.Fleeing; }
        }
        public float MinHitSpeed { get { return settings.minHitSpeed; } }
        public bool CanBeHit { get { return IsAlive && Time.time >= nextHitAllowed; } }
        public int Hp { get { return hp; } }
        public Vector3 Center { get { return transform.position + Vector3.up * height * 0.5f; } }
        public Color MainColor { get; private set; }

        static readonly Color Gold = new Color(1f, 0.82f, 0.2f);

        DifficultySettings settings;
        Transform player;
        Transform pivot;
        Transform visual;
        Renderer[] renderers;
        readonly System.Collections.Generic.List<Material> ownedMaterials = new System.Collections.Generic.List<Material>();
        SphereCollider col;
        Transform[] sparkles;

        State state = State.Spawning;
        Dance dance;
        float stateTime;
        float aliveTime;
        float animTime;
        float height = 0.35f;
        float tempo;
        float phase;
        float yaw;
        float nextRelocate;
        Vector3 relocateTarget;
        bool relocateMoved;
        Vector3 fleeDir;
        int hp = 1;
        int maxHp = 1;
        bool onSurface = true;
        float nextHitAllowed;
        float hitTime = -10f;
        Transform hpBar;
        Transform hpFill;
        float barWidth = 0.16f;
        GameObject shadow;
        System.Func<Vector3, bool> walkable;
        Vector3 walkTarget;
        Vector3 moveDir;
        bool moving;
        float nextPick;
        static readonly Vector3 FlatScale = new Vector3(1.6f, 0.18f, 1.6f);

        const float SpawnDuration = 0.45f;
        const float RelocateDuration = 0.5f;
        const float DeathHold = 1.4f;
        const float DeathSink = 0.4f;
        const float HitSquashTime = 0.5f;

        public static Animal Create(GameObject prefab, Vector3 groundPos, Transform player, DifficultySettings s, bool golden,
            int hitPoints, bool onSurface, System.Func<Vector3, bool> walkable = null, bool boss = false, float sizeMul = 1f)
        {
            var root = new GameObject("Animal_" + prefab.name);
            root.transform.position = groundPos;
            var a = root.AddComponent<Animal>();
            a.walkable = walkable;
            a.IsBoss = boss;
            a.Setup(prefab, player, s, golden, hitPoints, onSurface, sizeMul);
            return a;
        }

        void Setup(GameObject prefab, Transform playerTransform, DifficultySettings s, bool golden, int hitPoints, bool surface, float sizeMul)
        {
            settings = s;
            maxHp = Mathf.Max(1, hitPoints);
            hp = maxHp;
            onSurface = surface;
            player = playerTransform;
            IsGolden = golden;

            tempo = Random.Range(1.8f, 2.8f);
            phase = Random.value * 4f;
            dance = (Dance)Random.Range(0, 4);

            pivot = new GameObject("Pivot").transform;
            pivot.SetParent(transform, false);

            visual = Instantiate(prefab, pivot).transform;
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            visual.localScale = Vector3.one;

            foreach (var c in visual.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (var an in visual.GetComponentsInChildren<Animator>()) Destroy(an);

            renderers = visual.GetComponentsInChildren<Renderer>();
            FixMaterials();

            // подгоняем размер и ставим "ногами" в точку появления
            Bounds b = Measure();
            float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (maxDim < 0.0001f) maxDim = 1f;
            float target = s.animalSize * (golden ? 1.15f : 1f) * sizeMul;
            visual.localScale = Vector3.one * (target / maxDim);

            b = Measure();
            Vector3 shift = transform.position - new Vector3(b.center.x, b.min.y, b.center.z);
            visual.position += shift;
            height = Mathf.Max(0.05f, b.size.y);

            col = gameObject.AddComponent<SphereCollider>();
            col.center = new Vector3(0f, height * 0.5f, 0f);
            col.radius = Mathf.Max(0.18f, Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z)) * 1.35f);

            MainColor = golden ? Gold : ReadMainColor();
            if (golden) MakeGolden();

            walkTarget = transform.position;
            nextPick = Time.time + Random.Range(0.3f, 1.2f);
            barWidth = IsBoss ? 0.45f : 0.16f;

            // тёмное пятно под ногами: зверька лучше видно на любом полу
            shadow = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var sc = shadow.GetComponent<Collider>();
            sc.enabled = false;
            Destroy(sc);
            shadow.name = "Shadow";
            shadow.transform.SetParent(transform, false);
            shadow.transform.localPosition = new Vector3(0f, 0.004f, 0f);
            float sd = Mathf.Max(0.16f, col.radius * 1.15f);
            shadow.transform.localScale = new Vector3(sd, 0.002f, sd);
            var sr = shadow.GetComponent<Renderer>();
            sr.shadowCastingMode = ShadowCastingMode.Off;
            sr.sharedMaterial = GameUtil.Unlit(IsGolden ? new Color(0.45f, 0.35f, 0.05f) : new Color(0.04f, 0.04f, 0.06f));

            if (IsBoss) BuildCrown();

            yaw = DesiredYaw();
            pivot.localScale = Vector3.zero;
            if (maxHp > 1) BuildHpBar();

            Fx.Poof(Center, MainColor, 12, 0.035f, 1.2f);
            Sfx.Play(Sfx.Spawn, Center, 0.8f);
        }

        // ---------- материалы ----------

        void FixMaterials()
        {
            foreach (var r in renderers)
            {
                var mats = r.materials; // свои копии, чтобы красить по-разному
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    bool bad = m == null || m.shader == null || !m.shader.isSupported
                               || m.shader.name == "Standard" || m.shader.name.StartsWith("Hidden/");
                    if (!bad) continue;

                    Color c = Color.white;
                    if (m != null)
                    {
                        if (m.HasProperty("_BaseColor")) c = m.GetColor("_BaseColor");
                        else if (m.HasProperty("_Color")) c = m.GetColor("_Color");
                    }
                    mats[i] = GameUtil.NewLit(c, 0.25f);
                    ownedMaterials.Add(mats[i]);
                    changed = true;
                }
                if (changed) r.materials = mats;
                else foreach (var m in mats) if (m != null) ownedMaterials.Add(m);
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        void OnDestroy()
        {
            for (int i = 0; i < ownedMaterials.Count; i++)
            {
                if (ownedMaterials[i] != null) Destroy(ownedMaterials[i]);
            }
            ownedMaterials.Clear();
        }

        Color ReadMainColor()
        {
            foreach (var r in renderers)
            {
                var m = r.sharedMaterial;
                if (m == null) continue;
                if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
                if (m.HasProperty("_Color")) return m.GetColor("_Color");
            }
            return Color.white;
        }

        void MakeGolden()
        {
            foreach (var r in renderers)
            {
                foreach (var m in r.materials)
                {
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Gold);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", Gold);
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.8f);
                    if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.6f);
                }
            }

            sparkles = new Transform[3];
            for (int i = 0; i < sparkles.Length; i++)
            {
                var sp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                var c = sp.GetComponent<Collider>();
                c.enabled = false;
                Destroy(c);
                sp.name = "Sparkle";
                sp.transform.SetParent(transform, false);
                sp.transform.localScale = Vector3.one * 0.035f;
                var rr = sp.GetComponent<Renderer>();
                rr.shadowCastingMode = ShadowCastingMode.Off;
                rr.sharedMaterial = GameUtil.Lit(new Color(1f, 0.95f, 0.5f), 0.9f);
                sparkles[i] = sp.transform;
            }
        }

        Bounds Measure()
        {
            if (renderers == null || renderers.Length == 0) return new Bounds(transform.position, Vector3.one * 0.2f);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        // ---------- поведение ----------

        float DesiredYaw()
        {
            return DesiredYawTowards(player != null ? player.position : transform.position + Vector3.back);
        }

        float DesiredYawTowards(Vector3 target)
        {
            Vector3 d = target - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude < 0.0001f) return yaw;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg + GameConfig.AnimalYawOffset;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            stateTime += dt;
            animTime += dt;

            switch (state)
            {
                case State.Spawning: UpdateSpawning(dt); break;
                case State.Dancing: UpdateDancing(dt); break;
                case State.Relocating: UpdateRelocating(dt); break;
                case State.Fleeing: UpdateFleeing(dt); break;
                case State.Dying: UpdateDying(); break;
            }

            if (hpBar != null && player != null)
            {
                hpBar.position = transform.position + Vector3.up * (height * 1.5f + 0.05f);
                Vector3 look = hpBar.position - player.position;
                if (look.sqrMagnitude > 0.0001f) hpBar.rotation = Quaternion.LookRotation(look);
            }

            if (sparkles != null)
            {
                for (int i = 0; i < sparkles.Length; i++)
                {
                    float a = Time.time * 3f + i * 2.094f;
                    float r = Mathf.Max(0.12f, col != null ? col.radius * 0.9f : 0.2f);
                    sparkles[i].position = transform.position + new Vector3(Mathf.Cos(a) * r,
                        height * 0.55f + Mathf.Sin(Time.time * 5f + i) * 0.04f, Mathf.Sin(a) * r);
                }
            }
        }

        void UpdateSpawning(float dt)
        {
            float k = Mathf.Clamp01(stateTime / SpawnDuration);
            yaw = Mathf.LerpAngle(yaw, DesiredYaw(), dt * 6f);
            ApplyDance(1f, EaseOutBack(k), yaw, 0f);
            if (k >= 1f)
            {
                state = State.Dancing;
                stateTime = 0f;
                nextRelocate = settings.relocateEvery;
            }
        }

        void UpdateDancing(float dt)
        {
            aliveTime += dt;
            float left = IsBoss ? 999f : settings.danceTime - aliveTime;
            bool urgent = left < 1.2f;

            WalkStep(dt);
            yaw = Mathf.LerpAngle(yaw, WalkYaw(), dt * 6f);
            ApplyDance(urgent ? 1.8f : 1f, 1f, yaw, urgent ? Mathf.Sin(Time.time * 40f) * 6f : 0f);

            if (!IsBoss && aliveTime >= settings.danceTime)
            {
                StartFlee();
                return;
            }

            if (!IsBoss && settings.relocateEvery > 0f && stateTime >= nextRelocate && left > 0.8f)
            {
                state = State.Relocating;
                stateTime = 0f;
                relocateMoved = false;
                Vector2 off = Random.insideUnitCircle.normalized * Random.Range(0.45f, 0.8f);
                relocateTarget = transform.position + new Vector3(off.x, 0f, off.y);
                Fx.Poof(Center, MainColor, 6, 0.03f, 1f);
            }
        }

        void UpdateRelocating(float dt)
        {
            aliveTime += dt;
            float k = stateTime / RelocateDuration;
            float scale;
            if (k < 0.5f)
            {
                scale = 1f - k * 2f;
            }
            else
            {
                if (!relocateMoved)
                {
                    relocateMoved = true;
                    transform.position = relocateTarget;
                    Fx.Poof(Center, MainColor, 6, 0.03f, 1f);
                    Sfx.Play(Sfx.Spawn, Center, 0.5f);
                }
                scale = (k - 0.5f) * 2f;
            }
            yaw = Mathf.LerpAngle(yaw, DesiredYaw(), dt * 6f);
            ApplyDance(1.4f, Mathf.Clamp01(scale), yaw, 0f);

            if (k >= 1f)
            {
                state = State.Dancing;
                stateTime = 0f;
                nextRelocate = settings.relocateEvery * Random.Range(0.8f, 1.2f);
            }
        }

        void StartFlee()
        {
            state = State.Fleeing;
            stateTime = 0f;
            Vector3 away = player != null ? transform.position - player.position : Vector3.forward;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
            fleeDir = Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f) * away.normalized;
        }

        void UpdateFleeing(float dt)
        {
            float k = Mathf.Clamp01(stateTime / settings.fleeTime);
            transform.position += fleeDir * settings.fleeSpeed * dt;
            yaw = Mathf.LerpAngle(yaw, DesiredYawTowards(transform.position + fleeDir), dt * 10f);
            ApplyDance(2.4f, Mathf.Lerp(1f, 0.15f, k), yaw, 0f);

            if (k >= 1f)
            {
                state = State.Gone;
                Fx.Poof(Center, new Color(0.7f, 0.7f, 0.7f), 8, 0.03f, 0.8f);
                if (Escaped != null) Escaped(this);
                Destroy(gameObject);
            }
        }

        void UpdateDying()
        {
            // 1) мгновенно сплющивается, 2) лежит лепёшкой, пока растекается кровь, 3) проваливается и исчезает
            float flat = Mathf.Clamp01(stateTime / 0.12f);
            float sink = Mathf.Clamp01((stateTime - DeathHold) / DeathSink);

            pivot.localPosition = Vector3.zero;
            pivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
            pivot.localScale = Vector3.Lerp(Vector3.one, FlatScale, flat) * (1f - sink);

            if (stateTime >= DeathHold + DeathSink)
            {
                state = State.Gone;
                Destroy(gameObject);
            }
        }

        // ---------- корона босса ----------

        void BuildCrown()
        {
            Material gold = GameUtil.Lit(new Color(1f, 0.8f, 0.15f), 0.8f);
            float top = height * 0.98f;
            float r = Mathf.Max(0.1f, col.radius * 0.45f);

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var rc = ring.GetComponent<Collider>();
            rc.enabled = false;
            Destroy(rc);
            ring.name = "Crown";
            ring.transform.SetParent(pivot, false);
            ring.transform.localPosition = new Vector3(0f, top, 0f);
            ring.transform.localScale = new Vector3(r * 2f, 0.025f, r * 2f);
            ring.GetComponent<Renderer>().sharedMaterial = gold;
            ring.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            for (int i = 0; i < 5; i++)
            {
                float a = i / 5f * Mathf.PI * 2f;
                var spike = GameObject.CreatePrimitive(PrimitiveType.Cube);
                var cc = spike.GetComponent<Collider>();
                cc.enabled = false;
                Destroy(cc);
                spike.name = "Spike";
                spike.transform.SetParent(pivot, false);
                spike.transform.localPosition = new Vector3(Mathf.Cos(a) * r * 0.9f, top + 0.05f, Mathf.Sin(a) * r * 0.9f);
                spike.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 45f);
                spike.transform.localScale = new Vector3(0.05f, 0.05f, 0.05f);
                spike.GetComponent<Renderer>().sharedMaterial = gold;
                spike.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ---------- прогулки ----------

        /// <summary>
        /// Выбирает, куда пойти дальше: точка на кольце вокруг игрока (на удобном для удара расстоянии),
        /// в передней полусфере и только туда, где можно стоять (в комнате - на реальной поверхности).
        /// </summary>
        void PickWalkTarget()
        {
            if (player == null) { walkTarget = transform.position; return; }

            Vector3 fwd = GameUtil.FlatForward(player);
            Vector3 toMe = transform.position - player.position;
            toMe.y = 0f;
            float curDist = toMe.magnitude;
            float curAngle = curDist > 0.01f ? Vector3.SignedAngle(fwd, toMe, Vector3.up) : 0f;

            float minR = IsBoss ? 0.9f : GameConfig.ComfortMin;
            float maxR = IsBoss ? 1.3f : GameConfig.ComfortMax;

            for (int i = 0; i < 14; i++)
            {
                float ang = Mathf.Clamp(curAngle + Random.Range(-55f, 55f), -105f, 105f);
                float dist = Mathf.Clamp(curDist + Random.Range(-0.35f, 0.35f), minR, maxR);
                Vector3 dir = Quaternion.Euler(0f, ang, 0f) * fwd;
                Vector3 p = player.position + dir * dist;
                p.y = transform.position.y;
                if (walkable != null && !walkable(p)) continue;
                walkTarget = p;
                return;
            }
            walkTarget = transform.position;
        }

        /// <summary>Один шаг прогулки. Возвращает true, если зверёк сейчас идёт.</summary>
        bool WalkStep(float dt)
        {
            moving = false;
            if (settings.walkSpeed <= 0.001f) return false;
            if (Time.time < hitTime + 0.4f) return false; // ранен - стоит оглушённый

            Vector3 d = walkTarget - transform.position;
            d.y = 0f;
            if (Time.time >= nextPick || d.sqrMagnitude < 0.0016f)
            {
                PickWalkTarget();
                nextPick = Time.time + Random.Range(2.2f, 4.5f);
                d = walkTarget - transform.position;
                d.y = 0f;
            }

            float dist = d.magnitude;
            if (dist < 0.04f) return false;

            float sp = settings.walkSpeed * (IsBoss ? 1.2f : 1f);
            Vector3 dir = d / dist;
            Vector3 next = transform.position + dir * Mathf.Min(dist, sp * dt);
            if (walkable != null && !walkable(next))
            {
                walkTarget = transform.position;
                nextPick = 0f;
                return false;
            }

            transform.position = next;
            moveDir = dir;
            moving = true;
            return true;
        }

        float WalkYaw()
        {
            if (moving) return Mathf.Atan2(moveDir.x, moveDir.z) * Mathf.Rad2Deg + GameConfig.AnimalYawOffset;
            return DesiredYaw();
        }

        // ---------- полоска жизней ----------

        void BuildHpBar()
        {
            hpBar = new GameObject("HpBar").transform;
            hpBar.SetParent(transform, false);

            var back = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var c1 = back.GetComponent<Collider>();
            c1.enabled = false;
            Destroy(c1);
            back.transform.SetParent(hpBar, false);
            back.transform.localScale = new Vector3(barWidth + 0.012f, IsBoss ? 0.05f : 0.032f, 0.01f);
            back.GetComponent<Renderer>().sharedMaterial = GameUtil.Lit(new Color(0.08f, 0.08f, 0.1f), 0.1f);
            back.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            var fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var c2 = fill.GetComponent<Collider>();
            c2.enabled = false;
            Destroy(c2);
            hpFill = fill.transform;
            hpFill.SetParent(hpBar, false);
            fill.GetComponent<Renderer>().sharedMaterial = GameUtil.Lit(new Color(0.9f, 0.15f, 0.2f), 0.2f);
            fill.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            UpdateHpBar();
        }

        void UpdateHpBar()
        {
            if (hpFill == null) return;
            float k = Mathf.Clamp01(hp / (float)maxHp);
            float w = Mathf.Max(0.001f, barWidth * k);
            hpFill.localScale = new Vector3(w, IsBoss ? 0.036f : 0.02f, 0.01f);
            hpFill.localPosition = new Vector3(-(barWidth - w) * 0.5f, 0f, -0.007f);
        }

        void ApplyDance(float tempoMul, float scaleMul, float faceYaw, float extraRoll)
        {
            float tt = animTime * tempo * tempoMul + phase;
            float s = Mathf.Abs(Mathf.Sin(tt * Mathf.PI));          // 0..1, один подскок на "долю"
            float squash = Mathf.Clamp01(1f - (Time.time - hitTime) / HitSquashTime);
            float hop = s * height * 0.35f * (1f - squash);
            float sy = Mathf.Lerp(0.86f, 1.10f, s);
            float sxz = 1f / Mathf.Sqrt(sy);

            float y = faceYaw;
            float roll = extraRoll;
            switch (dance)
            {
                case Dance.Twist: y += Mathf.Sin(tt * Mathf.PI * 0.5f) * 40f; break;
                case Dance.Wobble: roll += Mathf.Sin(tt * Mathf.PI * 0.5f) * 14f; break;
                case Dance.Spin: y += tt * 90f; break;
            }

            pivot.localPosition = new Vector3(0f, hop, 0f);
            pivot.localRotation = Quaternion.Euler(0f, y, roll);
            pivot.localScale = Vector3.Lerp(new Vector3(sxz, sy, sxz), FlatScale, squash) * scaleMul;
        }

        static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float p = x - 1f;
            return 1f + c3 * p * p * p + c1 * p * p;
        }

        // ---------- удар ----------

        public void OnAxeHit(Vector3 point, float speed)
        {
            if (!CanBeHit) return;
            nextHitAllowed = Time.time + 0.5f;
            bool crit;
            hp -= Progress.RollDamage(out crit);
            LastCrit = crit;

            Vector3 ground = transform.position;
            float splash = Mathf.Max(0.08f, settings.animalSize * 0.5f);

            if (hp > 0)
            {
                // ранен: сплющивает, брызги и пятнышко, но он ещё жив
                hitTime = Time.time;
                UpdateHpBar();
                Fx.Poof(Center, BloodPuddle.BloodColor, 8, 0.03f, 1.6f, 0f);
                if (onSurface) BloodPuddle.Splat(ground, splash * 0.6f, 3);
                Sfx.Play(Sfx.Hit, Center, 0.7f);
                if (Damaged != null) Damaged(this);
                return;
            }

            // убит: лепёшка и большая растекающаяся лужа
            state = State.Dying;
            stateTime = 0f;
            if (col != null) col.enabled = false;
            if (hpBar != null) hpBar.gameObject.SetActive(false);
            if (shadow != null) shadow.SetActive(false);
            Fx.Poof(Center, BloodPuddle.BloodColor, IsGolden ? 26 : 20, 0.045f, 2.2f, 0f);
            if (onSurface) BloodPuddle.Splat(ground, splash * 1.3f, 9);
            Sfx.Play(Sfx.Kill != null ? Sfx.Kill : Sfx.Hit, Center, 1f);
            if (Killed != null) Killed(this);
        }
    }
}
