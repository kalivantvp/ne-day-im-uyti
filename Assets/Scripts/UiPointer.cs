using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

namespace NeDayImUyti
{
    /// <summary>
    /// Указатель для нажатия 3D-кнопок меню:
    /// работает щипком и касанием пальца на обеих руках (Hand Tracking), курком контроллеров или мышью в редакторе.
    /// На экране всегда рисуется один активный луч.
    /// </summary>
    public class UiPointer : MonoBehaviour
    {
        class HandPointer
        {
            public bool active;
            public bool isController;
            public bool clicked;
            public bool wasPressed;
            public bool hasSmooth;
            public Vector3 origin;
            public Vector3 direction = Vector3.forward;
            public ChopButton button;
            public Vector3 hitPoint;
        }

        public static bool AnyButtonHovered { get; private set; }
        public bool PointerVisible = true;
        public System.Action OnHandPauseGesture;

        Transform trackingSpace;
        Transform headCam;
        LineRenderer rayLine;
        Transform cursorDot;
        ChopButton hoveredButton;

        XRHandSubsystem handSubsystem;
        float nextHandSearch;
        float nextHandPauseTime;

        readonly HandPointer rightHand = new HandPointer();
        readonly HandPointer leftHand = new HandPointer();
        bool preferLeft;

        readonly Collider[] pokeBuffer = new Collider[8];
        readonly RaycastHit[] rayHits = new RaycastHit[24];

        const float PinchStartDist = 0.032f;
        const float PinchReleaseDist = 0.046f;
        const float MaxRayDist = 6f;

        public static UiPointer Create(Transform trackingSpace)
        {
            GameObject go = new GameObject("UiPointer");
            go.transform.SetParent(trackingSpace, false);
            UiPointer pointer = go.AddComponent<UiPointer>();
            pointer.trackingSpace = trackingSpace;
            pointer.BuildVisuals();
            return pointer;
        }

        void BuildVisuals()
        {
            GameObject lineGo = new GameObject("PointerRay");
            lineGo.transform.SetParent(transform, false);
            rayLine = lineGo.AddComponent<LineRenderer>();
            rayLine.positionCount = 2;
            rayLine.startWidth = 0.0045f;
            rayLine.endWidth = 0.002f;
            rayLine.useWorldSpace = true;
            rayLine.shadowCastingMode = ShadowCastingMode.Off;
            rayLine.receiveShadows = false;
            rayLine.sharedMaterial = GameUtil.Unlit(new Color(0.95f, 0.95f, 1f, 0.85f));
            rayLine.enabled = false;

            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(dot.GetComponent<Collider>());
            dot.name = "PointerCursor";
            dot.transform.SetParent(transform, false);
            dot.transform.localScale = Vector3.one * 0.018f;
            Renderer r = dot.GetComponent<Renderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.sharedMaterial = GameUtil.Unlit(new Color(1f, 0.35f, 0.3f));
            cursorDot = dot.transform;
            cursorDot.gameObject.SetActive(false);
        }

        void Update()
        {
            if (XRSettings.isDeviceActive)
            {
                UpdateXrPointer();
            }
            else
            {
                HideVisuals();
#if UNITY_EDITOR
                UpdateEditorMouseUi();
#endif
            }
        }

        void UpdateXrPointer()
        {
            if (headCam == null && Camera.main != null) headCam = Camera.main.transform;
            FindHandSubsystem();

            UpdateSide(rightHand, XRNode.RightHand, false);
            UpdateSide(leftHand, XRNode.LeftHand, true);

            // Жест паузы руками: повернуть любую ладонь к лицу и сделать щипок.
            if (!PointerVisible && OnHandPauseGesture != null && Time.unscaledTime >= nextHandPauseTime)
            {
                if (CheckHandPause(leftHand, true) || CheckHandPause(rightHand, false))
                {
                    nextHandPauseTime = Time.unscaledTime + 1f;
                    OnHandPauseGesture();
                    return;
                }
            }

            if (!rightHand.active && !leftHand.active)
            {
                ClearHover();
                HideVisuals();
                return;
            }

            if (leftHand.active && leftHand.clicked) preferLeft = true;
            else if (rightHand.active && rightHand.clicked) preferLeft = false;

            // Клик с любой руки или контроллера, который наведён на кнопку.
            if (!TryTriggerClick(leftHand, XRNode.LeftHand))
                TryTriggerClick(rightHand, XRNode.RightHand);

            HandPointer active = ChooseVisibleHand();
            bool showRay = PointerVisible || active.button != null;
            if (showRay)
            {
                rayLine.enabled = true;
                rayLine.SetPosition(0, active.origin);
                rayLine.SetPosition(1, active.hitPoint);
                cursorDot.gameObject.SetActive(active.button != null);
                if (active.button != null)
                    cursorDot.position = active.hitPoint - active.direction * 0.005f;
            }
            else
            {
                HideVisuals();
            }

            SetHover(active.button);
        }

        HandPointer ChooseVisibleHand()
        {
            if (leftHand.active && !rightHand.active) return leftHand;
            if (rightHand.active && !leftHand.active) return rightHand;
            if (leftHand.button != null && rightHand.button == null) return leftHand;
            if (rightHand.button != null && leftHand.button == null) return rightHand;
            return preferLeft ? leftHand : rightHand;
        }

        bool TryTriggerClick(HandPointer hand, XRNode node)
        {
            if (!hand.active || !hand.clicked || hand.button == null || !hand.button.CanClick)
                return false;

            if (hand.isController)
            {
                InputDevice device = InputDevices.GetDeviceAtXRNode(node);
                if (device.isValid) device.SendHapticImpulse(0, 0.35f, 0.05f);
            }

            hand.button.Click(hand.hitPoint);
            return true;
        }

        bool CheckHandPause(HandPointer hand, bool isLeft)
        {
            return hand.active && !hand.isController && hand.clicked && hand.button == null && IsPalmFacingHead(isLeft);
        }

        void UpdateSide(HandPointer side, XRNode node, bool isLeft)
        {
            Vector3 origin;
            Vector3 dir;
            bool clicked;
            bool isController;

            if (ReadController(node, ref side.wasPressed, out origin, out dir, out clicked))
            {
                isController = true;
            }
            else if (ReadHand(isLeft, ref side.wasPressed, out origin, out dir, out clicked))
            {
                isController = false;
            }
            else
            {
                side.active = false;
                side.clicked = false;
                side.button = null;
                side.hasSmooth = false;
                return;
            }

            if (!side.hasSmooth || side.isController != isController)
            {
                side.origin = origin;
                side.direction = dir;
                side.hasSmooth = true;
            }
            else
            {
                float smooth = 1f - Mathf.Exp(-24f * Time.unscaledDeltaTime);
                side.origin = Vector3.Lerp(side.origin, origin, smooth);
                side.direction = Vector3.Slerp(side.direction, dir, smooth).normalized;
            }

            side.active = true;
            side.isController = isController;
            side.clicked = clicked;
            side.button = FindButtonOnRay(side.origin, side.direction, out side.hitPoint);
        }

        // Ищет ближайшую кнопку на луче (игнорируя невидимые плоскости AR) + мягкий SphereCast.
        ChopButton FindButtonOnRay(Vector3 origin, Vector3 dir, out Vector3 hitPoint)
        {
            hitPoint = origin + dir * 1.8f;

            int count = Physics.RaycastNonAlloc(origin, dir, rayHits, MaxRayDist, ~0, QueryTriggerInteraction.Collide);
            ChopButton btn = PickClosestButton(count, ref hitPoint);
            if (btn != null) return btn;

            count = Physics.SphereCastNonAlloc(origin, 0.032f, dir, rayHits, MaxRayDist, ~0, QueryTriggerInteraction.Collide);
            return PickClosestButton(count, ref hitPoint);
        }

        ChopButton PickClosestButton(int hitCount, ref Vector3 hitPoint)
        {
            ChopButton best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = rayHits[i];
                if (h.collider == null) continue;
                ChopButton btn = h.collider.GetComponentInParent<ChopButton>();
                if (btn != null && h.distance < bestDist)
                {
                    bestDist = h.distance;
                    best = btn;
                    hitPoint = h.point;
                }
            }
            return best;
        }

        void FindHandSubsystem()
        {
            if (handSubsystem != null && handSubsystem.running) return;
            if (Time.unscaledTime < nextHandSearch) return;
            nextHandSearch = Time.unscaledTime + 1f;

            List<XRHandSubsystem> list = new List<XRHandSubsystem>();
            SubsystemManager.GetSubsystems(list);
            handSubsystem = null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].running)
                {
                    handSubsystem = list[i];
                    break;
                }
            }
        }

        bool ReadHand(bool isLeft, ref bool wasPinching, out Vector3 worldOrigin, out Vector3 worldDir, out bool clicked)
        {
            worldOrigin = Vector3.zero;
            worldDir = Vector3.forward;
            clicked = false;

            if (handSubsystem == null || !handSubsystem.running)
            {
                wasPinching = false;
                return false;
            }

            XRHand hand = isLeft ? handSubsystem.leftHand : handSubsystem.rightHand;
            if (!hand.isTracked)
            {
                wasPinching = false;
                return false;
            }

            Pose indexTip, thumbTip, palm, wrist, indexProx;
            if (!hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out indexTip)
                || !hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out thumbTip)
                || !hand.GetJoint(XRHandJointID.Palm).TryGetPose(out palm))
            {
                return false;
            }

            Vector3 localOrigin = (indexTip.position + thumbTip.position) * 0.5f;
            Vector3 localDir = palm.forward;
            if (hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out wrist)
                && hand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out indexProx))
            {
                Vector3 aim = indexProx.position - wrist.position;
                if (aim.sqrMagnitude > 0.0001f) localDir = aim.normalized;
            }

            worldOrigin = ToWorldPoint(localOrigin);
            worldDir = ToWorldDirection(localDir);

            // Прямое касание кнопки кончиком указательного пальца.
            Vector3 worldTip = ToWorldPoint(indexTip.position);
            int nearCount = Physics.OverlapSphereNonAlloc(worldTip, 0.03f, pokeBuffer, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < nearCount; i++)
            {
                ChopButton btn = pokeBuffer[i] != null ? pokeBuffer[i].GetComponentInParent<ChopButton>() : null;
                if (btn != null && btn.CanClick)
                {
                    btn.Click(worldTip);
                    return true;
                }
            }

            // Определение щипка (большой + указательный палец).
            float dist = Vector3.Distance(indexTip.position, thumbTip.position);
            if (!wasPinching && dist <= PinchStartDist)
            {
                wasPinching = true;
                clicked = true;
            }
            else if (wasPinching && dist >= PinchReleaseDist)
            {
                wasPinching = false;
            }

            return true;
        }

        bool ReadController(XRNode node, ref bool wasDown, out Vector3 worldOrigin, out Vector3 worldDir, out bool clicked)
        {
            worldOrigin = Vector3.zero;
            worldDir = Vector3.forward;
            clicked = false;

            InputDevice device = InputDevices.GetDeviceAtXRNode(node);
            if (!device.isValid)
            {
                wasDown = false;
                return false;
            }

            bool tracked;
            if (device.TryGetFeatureValue(CommonUsages.isTracked, out tracked) && !tracked)
            {
                wasDown = false;
                return false;
            }

            Vector3 localPos = Vector3.zero;
            Quaternion localRot = Quaternion.identity;
            bool hasPose = device.TryGetFeatureValue(new InputFeatureUsage<Vector3>("PointerPosition"), out localPos)
                && device.TryGetFeatureValue(new InputFeatureUsage<Quaternion>("PointerRotation"), out localRot);

            if (!hasPose)
            {
                if (!device.TryGetFeatureValue(CommonUsages.devicePosition, out localPos)
                    || !device.TryGetFeatureValue(CommonUsages.deviceRotation, out localRot))
                {
                    return false;
                }
            }

            worldOrigin = ToWorldPoint(localPos);
            worldDir = ToWorldDirection(localRot * Vector3.forward);

            bool triggerBtn = false;
            float triggerVal = 0f;
            bool primaryBtn = false;
            device.TryGetFeatureValue(CommonUsages.triggerButton, out triggerBtn);
            device.TryGetFeatureValue(CommonUsages.trigger, out triggerVal);
            device.TryGetFeatureValue(CommonUsages.primaryButton, out primaryBtn);

            bool down = triggerBtn || triggerVal > 0.55f || primaryBtn;
            if (down && !wasDown) clicked = true;
            wasDown = down;
            return true;
        }

        bool IsPalmFacingHead(bool isLeft)
        {
            if (handSubsystem == null || !handSubsystem.running || headCam == null) return false;
            XRHand hand = isLeft ? handSubsystem.leftHand : handSubsystem.rightHand;
            if (!hand.isTracked) return false;

            Pose palm;
            if (!hand.GetJoint(XRHandJointID.Palm).TryGetPose(out palm)) return false;

            Vector3 palmPos = ToWorldPoint(palm.position);
            Vector3 palmNormal = ToWorldDirection(-palm.up);
            Vector3 toHead = headCam.position - palmPos;
            float dist = toHead.magnitude;
            if (dist < 0.18f || dist > 0.80f) return false;

            return Vector3.Dot(palmNormal, toHead / dist) > 0.65f;
        }

        Vector3 ToWorldPoint(Vector3 local)
        {
            return trackingSpace != null ? trackingSpace.TransformPoint(local) : local;
        }

        Vector3 ToWorldDirection(Vector3 local)
        {
            return trackingSpace != null ? trackingSpace.TransformDirection(local).normalized : local.normalized;
        }

#if UNITY_EDITOR
        void UpdateEditorMouseUi()
        {
            Camera cam = Camera.main;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (cam == null || mouse == null) return;

            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            Vector3 hitPoint;
            ChopButton hitBtn = FindButtonOnRay(ray.origin, ray.direction, out hitPoint);

            SetHover(hitBtn);
            if (mouse.leftButton.wasPressedThisFrame && hoveredButton != null && hoveredButton.CanClick)
                hoveredButton.Click(hitPoint);
        }
#endif

        void SetHover(ChopButton next)
        {
            if (hoveredButton != next)
            {
                if (hoveredButton != null) hoveredButton.SetHovered(false);
                hoveredButton = next;
                if (hoveredButton != null) hoveredButton.SetHovered(true);
            }
            AnyButtonHovered = hoveredButton != null;
        }

        void ClearHover()
        {
            SetHover(null);
        }

        void HideVisuals()
        {
            if (rayLine != null) rayLine.enabled = false;
            if (cursorDot != null) cursorDot.gameObject.SetActive(false);
        }
    }
}
