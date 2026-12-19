using UnityEngine;
using UnityEngine.XR;

namespace NeDayImUyti
{
    /// <summary>
    /// Передвижение игрока.
    ///  - В Unity без шлема: W A S D (или стрелки) - идти, Shift - быстрее, правая кнопка мыши + движение - осмотреться.
    ///  - В шлеме в режиме "АРЕНА": левый стик - идти, правый стик - поворот рывками (по 45 градусов).
    ///  - В режиме "КОМНАТА" в шлеме не двигается (ходишь ногами: так зверьки остаются на реальных поверхностях).
    /// Двигается вся точка отсчёта (XR Origin), а не камера, поэтому отслеживание шлема не ломается.
    /// </summary>
    public class PlayerMover : MonoBehaviour
    {
        public bool Active;
        public Vector3 Center;
        public float Radius = 4f;
        public float Speed = 1.6f;

        Transform head;
        Transform origin;
        Transform trackingSpace;
        float snapCooldown;
        float pitch;

        public static PlayerMover Create(Transform head, Transform origin, Transform trackingSpace)
        {
            var go = new GameObject("PlayerMover");
            var m = go.AddComponent<PlayerMover>();
            m.head = head;
            m.origin = origin;
            m.trackingSpace = trackingSpace;
            return m;
        }

        /// <summary>Наклоняет камеру так, чтобы она смотрела на столько-то градусов вниз (нужно в Unity без шлема).</summary>
        public void SetPitch(float downDegrees)
        {
            if (trackingSpace == null || head == null) return;
            float current = -Mathf.Asin(Mathf.Clamp(head.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            trackingSpace.RotateAround(head.position, Vector3.Cross(Vector3.up, GameUtil.FlatForward(head)), downDegrees - current);
            pitch = 0f;
            LevelRoll();
        }

        /// <summary>Убирает наклон камеры вбок (крен), оставляя только взгляд вверх-вниз.</summary>
        void LevelRoll()
        {
            if (trackingSpace == null || head == null) return;
            float r = Mathf.Asin(Mathf.Clamp(head.right.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (Mathf.Abs(r) < 0.5f) return;
            Vector3 pivot = head.position;
            Vector3 axis = head.forward;
            trackingSpace.RotateAround(pivot, axis, r);
            float r2 = Mathf.Asin(Mathf.Clamp(head.right.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (Mathf.Abs(r2) > Mathf.Abs(r) * 0.5f) trackingSpace.RotateAround(pivot, axis, -2f * r);
        }

        void Update()
        {
            if (!Active || head == null || origin == null) return;

            float dt = Time.deltaTime;
            Vector2 move = Vector2.zero;
            float speed = Speed;

            if (XRSettings.isDeviceActive)
            {
                Vector2 a;
                var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                if (left.isValid && left.TryGetFeatureValue(CommonUsages.primary2DAxis, out a)) move = a;

                var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
                if (right.isValid && right.TryGetFeatureValue(CommonUsages.primary2DAxis, out a))
                {
                    if (snapCooldown <= 0f && Mathf.Abs(a.x) > 0.7f)
                    {
                        origin.RotateAround(head.position, Vector3.up, Mathf.Sign(a.x) * 45f);
                        snapCooldown = 0.35f;
                    }
                }
            }
#if UNITY_EDITOR
            else
            {
                EditorInput(ref move, ref speed);
            }
#endif
            snapCooldown -= dt;

            if (move.sqrMagnitude > 0.04f)
            {
                Vector3 f = GameUtil.FlatForward(head);
                Vector3 r = Vector3.Cross(Vector3.up, f);
                Vector3 dir = f * move.y + r * move.x;
                if (dir.sqrMagnitude > 1f) dir.Normalize();
                origin.position += dir * speed * dt;
            }

            // не уходим дальше края арены
            Vector3 off = head.position - Center;
            off.y = 0f;
            float d = off.magnitude;
            if (d > Radius) origin.position -= off / d * (d - Radius);
        }

#if UNITY_EDITOR
        void EditorInput(ref Vector2 move, ref float speed)
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;

            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;
                if (kb.leftShiftKey.isPressed) speed *= 2f;
            }

            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 d = mouse.delta.ReadValue();
                origin.RotateAround(head.position, Vector3.up, d.x * 0.12f);

                float np = Mathf.Clamp(pitch - d.y * 0.12f, -75f, 75f);
                float dp = np - pitch;
                pitch = np;
                if (Mathf.Abs(dp) > 0.0001f && trackingSpace != null)
                {
                    trackingSpace.RotateAround(head.position, Vector3.Cross(Vector3.up, GameUtil.FlatForward(head)), dp);
                    LevelRoll();
                }
            }
        }
#endif
    }
}
