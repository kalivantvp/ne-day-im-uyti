using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

namespace NeDayImUyti
{
    /// <summary>
    /// Управляет топором игрока: следует за контроллером или рукой (Hand Tracking),
    /// позволяет перехватывать топор между руками, измеряет скорость замаха и проверяет попадания по зверькам.
    /// </summary>
    public class AxeController : MonoBehaviour
    {
        Transform holder;
        Transform headTip;
        Transform eye;

        Vector3 prevHead;
        Vector3 prevShaft;
        Vector3 prevRel;
        bool hasPrev;
        float speed;
        float peakSpeed;
        float peakTime;
        float nextWeakHint;
        float nextSwingSound;
        float nextSwitch;

        XRNode activeNode = XRNode.RightHand;
        bool usingHandPose;
        bool otherGripWasDown;
        bool otherGrabWasDown;

        GameObject leftControllerVisual;
        GameObject rightControllerVisual;
        bool visualsSearched;

        readonly Collider[] hitBuffer = new Collider[32];
        XRHandSubsystem handSubsystem;
        float nextHandSearch;

        public bool CombatActive { get; set; }
        public bool Tracked { get; private set; }
        public XRNode ActiveNode { get { return activeNode; } }
        public float HeadSpeed { get { return speed; } }

        public static AxeController Create(Transform trackingSpace)
        {
            GameObject go = new GameObject("Axe");
            go.transform.SetParent(trackingSpace, false);
            AxeController axe = go.AddComponent<AxeController>();
            axe.Build();
            return axe;
        }

        void Build()
        {
            holder = new GameObject("AxeModel").transform;
            holder.SetParent(transform, false);

            headTip = new GameObject("HeadTip").transform;
            headTip.SetParent(transform, false);

            GameObject prefab = Resources.Load<GameObject>("Axe/Axe");
            if (prefab == null)
            {
                BuildFallbackAxe();
                return;
            }

            GameObject model = Instantiate(prefab, holder);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;
            foreach (Collider c in model.GetComponentsInChildren<Collider>()) Destroy(c);

            ApplyMaterial(model);
            AlignAxeModel(model);
        }

        void ApplyMaterial(GameObject model)
        {
            Material mat = Resources.Load<Material>("Axe/AxeMaterial");
            if (mat == null)
            {
                mat = GameUtil.NewLit(Color.white, 0.5f);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.6f);

                Texture2D baseTex = Resources.Load<Texture2D>("Axe/Axe_BaseColor");
                if (baseTex != null)
                {
                    mat.SetTexture("_BaseMap", baseTex);
                    mat.SetTexture("_MainTex", baseTex);
                }
                Texture2D normal = Resources.Load<Texture2D>("Axe/Axe_Normal");
                if (normal != null && mat.HasProperty("_BumpMap"))
                {
                    mat.SetTexture("_BumpMap", normal);
                    mat.EnableKeyword("_NORMALMAP");
                }
                Texture2D ao = Resources.Load<Texture2D>("Axe/Axe_AO");
                if (ao != null && mat.HasProperty("_OcclusionMap"))
                {
                    mat.SetTexture("_OcclusionMap", ao);
                    mat.EnableKeyword("_OCCLUSIONMAP");
                }
            }

            foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
            {
                Material[] mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // Выравнивает 3D-модель топора: рукоять вертикально (+Y), острие лезвия вперёд (+Z).
        void AlignAxeModel(GameObject model)
        {
            List<Vector3> verts = CollectVertices(model);
            if (verts.Count < 8)
            {
                Destroy(model);
                BuildFallbackAxe();
                return;
            }

            Bounds bounds = new Bounds(verts[0], Vector3.zero);
            for (int i = 1; i < verts.Count; i++) bounds.Encapsulate(verts[i]);

            // Находим самую длинную ось — вдоль неё идёт рукоять топора.
            int longAxis = 0;
            if (bounds.size.y > bounds.size[longAxis]) longAxis = 1;
            if (bounds.size.z > bounds.size[longAxis]) longAxis = 2;

            int sideA = (longAxis + 1) % 3;
            int sideB = (longAxis + 2) % 3;
            float minLong = bounds.min[longAxis];
            float maxLong = bounds.max[longAxis];
            float length = Mathf.Max(maxLong - minLong, 0.0001f);

            // Сравниваем толщину на двух концах модели: где шире — там обух и лезвие.
            Bounds lowEnd = MeasureSlice(verts, longAxis, minLong, length, 0f, 0.25f);
            Bounds highEnd = MeasureSlice(verts, longAxis, minLong, length, 0.75f, 1f);
            Bounds midPart = MeasureSlice(verts, longAxis, minLong, length, 0.4f, 0.6f);

            float lowWidth = Mathf.Max(lowEnd.size[sideA], lowEnd.size[sideB]);
            float highWidth = Mathf.Max(highEnd.size[sideA], highEnd.size[sideB]);
            bool headAtHighEnd = highWidth >= lowWidth;
            Bounds headPart = headAtHighEnd ? highEnd : lowEnd;

            // Определяем, в какую сторону торчит лезвие от центра рукояти.
            int bladeAxis = headPart.size[sideA] >= headPart.size[sideB] ? sideA : sideB;
            float midCenter = midPart.center[bladeAxis];
            bool bladePositive = (headPart.max[bladeAxis] - midCenter) >= (midCenter - headPart.min[bladeAxis]);

            Vector3 handleDir = Vector3.zero;
            handleDir[longAxis] = headAtHighEnd ? 1f : -1f;

            Vector3 bladeDir = Vector3.zero;
            bladeDir[bladeAxis] = bladePositive ? 1f : -1f;

            Quaternion alignRot = Quaternion.Inverse(Quaternion.LookRotation(bladeDir, handleDir));
            float scale = GameConfig.AxeLength / length;

            Vector3 gripPoint = midPart.center;
            gripPoint[longAxis] = headAtHighEnd
                ? minLong + GameConfig.AxeGripFraction * length
                : maxLong - GameConfig.AxeGripFraction * length;

            holder.localScale = Vector3.one * scale;
            holder.localRotation = alignRot;
            holder.localPosition = -(alignRot * (gripPoint * scale)) + new Vector3(0f, -0.02f, 0.01f);
            headTip.localPosition = holder.localPosition + alignRot * (headPart.center * scale);
        }

        List<Vector3> CollectVertices(GameObject model)
        {
            List<Vector3> verts = new List<Vector3>();
            foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>())
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;
                Matrix4x4 toHolder = holder.worldToLocalMatrix * mf.transform.localToWorldMatrix;

                if (mesh.isReadable)
                {
                    foreach (Vector3 v in mesh.vertices) verts.Add(toHolder.MultiplyPoint3x4(v));
                }
                else
                {
                    Bounds b = mesh.bounds;
                    for (int x = -1; x <= 1; x += 2)
                        for (int y = -1; y <= 1; y += 2)
                            for (int z = -1; z <= 1; z += 2)
                                verts.Add(toHolder.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3(x, y, z))));
                }
            }
            return verts;
        }

        static Bounds MeasureSlice(List<Vector3> verts, int axis, float minVal, float length, float from, float to)
        {
            Bounds result = new Bounds();
            bool hasAny = false;
            for (int i = 0; i < verts.Count; i++)
            {
                float t = (verts[i][axis] - minVal) / length;
                if (t < from || t > to) continue;
                if (!hasAny) { result = new Bounds(verts[i], Vector3.zero); hasAny = true; }
                else result.Encapsulate(verts[i]);
            }
            return result;
        }

        void BuildFallbackAxe()
        {
            GameObject handle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(handle.GetComponent<Collider>());
            handle.transform.SetParent(holder, false);
            handle.transform.localScale = new Vector3(0.03f, 0.28f, 0.03f);
            handle.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            handle.GetComponent<Renderer>().sharedMaterial = GameUtil.Lit(new Color(0.45f, 0.28f, 0.15f));

            GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(blade.GetComponent<Collider>());
            blade.transform.SetParent(holder, false);
            blade.transform.localScale = new Vector3(0.035f, 0.14f, 0.12f);
            blade.transform.localPosition = new Vector3(0f, 0.45f, 0.05f);
            blade.GetComponent<Renderer>().sharedMaterial = GameUtil.Lit(new Color(0.7f, 0.72f, 0.78f), 0.7f);

            headTip.localPosition = new Vector3(0f, 0.45f, 0.05f);
        }

        void Update()
        {
            if (eye == null && Camera.main != null) eye = Camera.main.transform;

            if (!CombatActive)
            {
                if (holder != null && holder.gameObject.activeSelf) holder.gameObject.SetActive(false);
                UpdateControllerVisuals(false);
                hasPrev = false;
                speed = 0f;
                peakSpeed = 0f;
                return;
            }

            if (XRSettings.isDeviceActive) CheckHandSwitch();

            Vector3 pos;
            Quaternion rot;
            bool ok = TryGetPose(out pos, out rot);
#if UNITY_EDITOR
            if (!ok) ok = TryEditorMouse(out pos, out rot);
#endif
            Tracked = ok;

            if (holder != null && holder.gameObject.activeSelf != ok) holder.gameObject.SetActive(ok);
            UpdateControllerVisuals(ok && !usingHandPose);
            if (!ok)
            {
                hasPrev = false;
                speed = 0f;
                return;
            }

            transform.localPosition = pos;
            float forwardTilt = usingHandPose ? 22f : GameConfig.AxeForwardTiltDegrees;
            transform.localRotation = rot * Quaternion.Euler(forwardTilt, 0f, 0f);

            UpdateSwingAndHits();
        }

        void UpdateSwingAndHits()
        {
            Vector3 head = headTip.position;
            Vector3 shaft = Vector3.Lerp(head, transform.position, 0.4f);
            Vector3 rel = eye != null ? head - eye.position : head;
            float dt = Time.deltaTime;

            if (hasPrev && dt > 0.0001f)
            {
                float instantSpeed = (rel - prevRel).magnitude / dt;
                if (instantSpeed < 15f)
                {
                    speed = Mathf.Lerp(speed, instantSpeed, 0.6f);

                    float now = Time.time;
                    if (instantSpeed >= peakSpeed || now - peakTime > GameConfig.SwingMemory)
                    {
                        peakSpeed = instantSpeed;
                        peakTime = now;
                    }
                    float effective = Mathf.Max(instantSpeed, speed, peakSpeed * GameConfig.SwingMemoryFactor);

                    if (instantSpeed >= GameConfig.SwingSoundSpeed && now >= nextSwingSound)
                    {
                        nextSwingSound = now + 0.38f;
                        Sfx.Play(Sfx.Swing, head, 0.65f);
                    }

                    bool canHit = true;
#if UNITY_EDITOR
                    if (EditorMode) canHit = Time.time - swingStart < SwingDuration;
#endif
                    if (canHit)
                    {
                        float hitRadius = GameConfig.AxeHitRadius + Progress.HandleBonus;
                        DetectHits(prevHead, head, effective, instantSpeed, hitRadius);
                        DetectHits(prevShaft, shaft, effective, instantSpeed, hitRadius * 0.8f);
                    }
                }
                else
                {
                    peakSpeed = 0f;
                }
            }

            prevHead = head;
            prevShaft = shaft;
            prevRel = rel;
            hasPrev = true;
        }

        // Прячет 3D-модель контроллера на руке с топором в бою и возвращает в меню/паузе.
        void UpdateControllerVisuals(bool hideActiveController)
        {
            if (!visualsSearched)
            {
                visualsSearched = true;
                foreach (Transform tf in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (tf == null) continue;
                    if (tf.name == "Left Controller Visual") leftControllerVisual = tf.gameObject;
                    else if (tf.name == "Right Controller Visual") rightControllerVisual = tf.gameObject;
                }
            }

            bool showLeft = !hideActiveController || activeNode != XRNode.LeftHand;
            bool showRight = !hideActiveController || activeNode != XRNode.RightHand;

            if (leftControllerVisual != null && leftControllerVisual.activeSelf != showLeft)
                leftControllerVisual.SetActive(showLeft);
            if (rightControllerVisual != null && rightControllerVisual.activeSelf != showRight)
                rightControllerVisual.SetActive(showRight);
        }

        void OnDestroy()
        {
            UpdateControllerVisuals(false);
        }

        // Перехват топора в другую руку: Grip на контроллере или сжатие свободной руки в кулак.
        void CheckHandSwitch()
        {
            XRNode other = activeNode == XRNode.RightHand ? XRNode.LeftHand : XRNode.RightHand;

            InputDevice dev = InputDevices.GetDeviceAtXRNode(other);
            bool gripNow = false;
            if (dev.isValid) dev.TryGetFeatureValue(CommonUsages.gripButton, out gripNow);
            if (gripNow && !otherGripWasDown && Time.time >= nextSwitch)
            {
                otherGripWasDown = true;
                SwitchToNode(other);
                return;
            }
            otherGripWasDown = gripNow;

            if (!usingHandPose || handSubsystem == null || !handSubsystem.running)
            {
                otherGrabWasDown = false;
                return;
            }

            XRHand otherHand = other == XRNode.LeftHand ? handSubsystem.leftHand : handSubsystem.rightHand;
            if (!otherHand.isTracked)
            {
                otherGrabWasDown = false;
                return;
            }

            bool grabbing = IsHandClosed(otherHand, out Vector3 otherPalm);
            if (!grabbing && Vector3.Distance(otherPalm, transform.localPosition) < 0.22f)
                grabbing = IsHandPinching(otherHand);

            if (grabbing && !otherGrabWasDown && Time.time >= nextSwitch && !UiPointer.AnyButtonHovered)
            {
                otherGrabWasDown = true;
                SwitchToNode(other);
                return;
            }
            otherGrabWasDown = grabbing;
        }

        void SwitchToNode(XRNode newNode)
        {
            activeNode = newNode;
            nextSwitch = Time.time + 0.65f;
            hasPrev = false;
            peakSpeed = 0f;
            Haptic(0.4f, 0.1f);
            Sfx.Play(Sfx.Swing, transform.position, 0.35f);
        }

        static bool IsHandClosed(XRHand hand, out Vector3 palmPos)
        {
            palmPos = Vector3.zero;
            Pose palm, middleTip, ringTip;
            if (!hand.GetJoint(XRHandJointID.Palm).TryGetPose(out palm)) return false;
            palmPos = palm.position;

            if (!hand.GetJoint(XRHandJointID.MiddleTip).TryGetPose(out middleTip)
                || !hand.GetJoint(XRHandJointID.RingTip).TryGetPose(out ringTip))
                return false;

            return Vector3.Distance(middleTip.position, palm.position) < 0.068f
                && Vector3.Distance(ringTip.position, palm.position) < 0.068f;
        }

        static bool IsHandPinching(XRHand hand)
        {
            Pose indexTip, thumbTip;
            if (!hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out indexTip)
                || !hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out thumbTip))
                return false;
            return Vector3.Distance(indexTip.position, thumbTip.position) < 0.036f;
        }

        void DetectHits(Vector3 from, Vector3 to, float currentSpeed, float instantSpeed, float radius)
        {
            int count = Physics.OverlapCapsuleNonAlloc(from, to, radius, hitBuffer, ~0, QueryTriggerInteraction.Collide);
            IHittable bestTarget = null;
            float bestDist = float.MaxValue;
            Vector3 bestPoint = to;
            bool weakHit = false;
            Vector3 weakPoint = to;

            Vector3 moveDir = (to - from).sqrMagnitude > 1e-8f ? (to - from).normalized : Vector3.zero;

            for (int i = 0; i < count; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null) continue;
                IHittable target = col.GetComponentInParent<IHittable>();
                if (target == null || !target.CanBeHit) continue;

                Vector3 hitPos = col.ClosestPoint(to);
                Vector3 toTarget = hitPos - from;
                if (moveDir != Vector3.zero && toTarget.sqrMagnitude > 0.0025f && Vector3.Dot(moveDir, toTarget.normalized) < -0.25f)
                    continue;

                if (currentSpeed < target.MinHitSpeed)
                {
                    weakHit = true;
                    weakPoint = hitPos;
                    continue;
                }

                float d = (hitPos - to).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    bestTarget = target;
                    bestPoint = hitPos;
                }
            }

            if (bestTarget != null)
            {
                bestTarget.OnAxeHit(bestPoint, currentSpeed);
                Haptic(0.8f, 0.12f);
            }
            else if (weakHit && instantSpeed > 0.4f && Time.time >= nextWeakHint)
            {
                nextWeakHint = Time.time + 2.5f;
                Haptic(0.2f, 0.04f);
                FloatingText.Spawn(weakPoint + Vector3.up * 0.2f, "ЗАМАХНИСЬ!", new Color(1f, 0.85f, 0.4f), 0.55f, 0.9f);
            }
        }

#if UNITY_EDITOR
        float swingStart = -10f;
        const float SwingDuration = 0.3f;

        public bool EditorMode { get; private set; }

        public void EditorSwing()
        {
            swingStart = Time.time;
            Sfx.Play(Sfx.Swing, transform.position, 0.6f);
        }

        bool TryEditorMouse(out Vector3 pos, out Quaternion rot)
        {
            pos = Vector3.zero;
            rot = Quaternion.identity;
            EditorMode = false;
            if (XRSettings.isDeviceActive) return false;

            Camera cam = Camera.main;
            if (cam == null || transform.parent == null) return false;

            var mouse = UnityEngine.InputSystem.Mouse.current;
            Vector2 sp = mouse != null ? mouse.position.ReadValue() : new Vector2(Screen.width * 0.7f, Screen.height * 0.35f);
            Ray ray = cam.ScreenPointToRay(sp);

            Vector3 world = ray.origin + ray.direction * 0.72f + cam.transform.right * 0.18f - cam.transform.up * 0.22f;
            float k = Mathf.Clamp01((Time.time - swingStart) / SwingDuration);
            float pitch = Mathf.Lerp(-8f, 68f, Mathf.Sin(k * Mathf.PI));
            Quaternion worldRot = Quaternion.LookRotation(ray.direction, cam.transform.up) * Quaternion.Euler(pitch, 0f, 0f);

            Transform parent = transform.parent;
            pos = parent.InverseTransformPoint(world);
            rot = Quaternion.Inverse(parent.rotation) * worldRot * Quaternion.Inverse(Quaternion.Euler(GameConfig.AxeForwardTiltDegrees, 0f, 0f));
            EditorMode = true;
            return true;
        }
#endif

        public void Haptic(float amplitude, float duration)
        {
            InputDevice d = InputDevices.GetDeviceAtXRNode(activeNode);
            if (d.isValid) d.SendHapticImpulse(0, amplitude, duration);
        }

        bool TryGetPose(out Vector3 pos, out Quaternion rot)
        {
            usingHandPose = false;
            if (TryController(activeNode, out pos, out rot)) return true;

            XRNode other = activeNode == XRNode.RightHand ? XRNode.LeftHand : XRNode.RightHand;
            if (TryController(other, out pos, out rot))
            {
                activeNode = other;
                return true;
            }

            if (TryHand(out pos, out rot))
            {
                usingHandPose = true;
                return true;
            }
            return false;
        }

        static bool TryController(XRNode node, out Vector3 pos, out Quaternion rot)
        {
            pos = Vector3.zero;
            rot = Quaternion.identity;
            InputDevice d = InputDevices.GetDeviceAtXRNode(node);
            if (!d.isValid) return false;

            bool tracked;
            if (d.TryGetFeatureValue(CommonUsages.isTracked, out tracked) && !tracked) return false;

            return d.TryGetFeatureValue(CommonUsages.devicePosition, out pos)
                && d.TryGetFeatureValue(CommonUsages.deviceRotation, out rot);
        }

        bool TryHand(out Vector3 pos, out Quaternion rot)
        {
            pos = Vector3.zero;
            rot = Quaternion.identity;

            if (handSubsystem == null || !handSubsystem.running)
            {
                if (Time.unscaledTime < nextHandSearch) return false;
                nextHandSearch = Time.unscaledTime + 1f;
                List<XRHandSubsystem> list = new List<XRHandSubsystem>();
                SubsystemManager.GetSubsystems(list);
                handSubsystem = null;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].running) { handSubsystem = list[i]; break; }
                }
                if (handSubsystem == null) return false;
            }

            bool isLeft = activeNode == XRNode.LeftHand;
            XRHand hand = isLeft ? handSubsystem.leftHand : handSubsystem.rightHand;
            if (!hand.isTracked)
            {
                if (handSubsystem.rightHand.isTracked) { hand = handSubsystem.rightHand; isLeft = false; }
                else if (handSubsystem.leftHand.isTracked) { hand = handSubsystem.leftHand; isLeft = true; }
                else return false;
            }

            Pose palm;
            if (!hand.GetJoint(XRHandJointID.Palm).TryGetPose(out palm)) return false;

            // Ставим рукоять строго вдоль кулака (от мизинца к указательному) и смещаем внутрь ладони.
            Vector3 handleUp = isLeft ? palm.right : -palm.right;
            Vector3 gripPos = palm.position - palm.up * 0.032f;

            Pose indexProx, littleProx, wrist;
            if (hand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out indexProx)
                && hand.GetJoint(XRHandJointID.LittleProximal).TryGetPose(out littleProx))
            {
                Vector3 across = indexProx.position - littleProx.position;
                if (across.sqrMagnitude > 0.00001f) handleUp = across.normalized;
                Vector3 knucklesMid = (indexProx.position + littleProx.position) * 0.5f;
                gripPos = Vector3.Lerp(palm.position, knucklesMid, 0.45f) - palm.up * 0.032f;
            }

            Vector3 forward = palm.forward;
            if (hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out wrist))
            {
                Vector3 wristToPalm = palm.position - wrist.position;
                if (wristToPalm.sqrMagnitude > 0.0001f) forward = wristToPalm.normalized;
            }

            Vector3 bladeForward = Vector3.ProjectOnPlane(forward, handleUp);
            if (bladeForward.sqrMagnitude < 0.0001f) bladeForward = palm.forward;

            pos = gripPos;
            rot = Quaternion.LookRotation(bladeForward.normalized, handleUp);
            return true;
        }
    }
}
