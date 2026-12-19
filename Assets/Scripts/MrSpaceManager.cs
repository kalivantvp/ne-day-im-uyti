using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace NeDayImUyti
{
    /// <summary>
    /// Управляет MR-пространством: поверхностями комнаты (ARPlaneManager), мебелью (ARBoundingBoxManager)
    /// и пространственными якорями (ARAnchorManager), а также перекалибровкой сцены.
    /// </summary>
    public class MrSpaceManager : MonoBehaviour
    {
        const int MaxSurfaceAnchors = 6;
        const float MinPlaneArea = 0.12f;
        const float MinBoxArea = 0.08f;

        ARPlaneManager planeManager;
        ARBoundingBoxManager boundingBoxManager;
        ARAnchorManager anchorManager;

        ARAnchor sceneAnchor;
        Transform worldRoot;
        readonly List<ARAnchor> surfaceAnchors = new List<ARAnchor>();
        readonly List<GameObject> anchorMarks = new List<GameObject>();

        Transform headRef;
        float fallbackFloorY;
        float nextAutoSync;
        Vector3 lastCalibratedHeadPos;
        bool hasCalibrated;
        bool visualsVisible = true;

        public Transform WorldRoot { get { return worldRoot; } }
        public int PlaneCount { get; private set; }
        public int BoundingBoxCount { get; private set; }
        public int AnchorCount { get { return surfaceAnchors.Count + (sceneAnchor != null ? 1 : 0); } }
        public float DetectedFloorY { get; private set; }
        public bool HasDetectedFloor { get; private set; }

        public static MrSpaceManager Create(Transform head, float floorY)
        {
            GameObject go = new GameObject("MrSpaceManager");
            MrSpaceManager mgr = go.AddComponent<MrSpaceManager>();
            mgr.Init(head, floorY);
            return mgr;
        }

        void Init(Transform head, float floorY)
        {
            headRef = head;
            fallbackFloorY = floorY;
            DetectedFloorY = floorY;

            worldRoot = new GameObject("AnchoredSpaceRoot").transform;
            worldRoot.SetParent(transform, false);

            EnableTracking(true);
            Recalibrate(head, floorY);
        }

        void FindManagers()
        {
            if (planeManager == null) planeManager = FindFirstObjectByType<ARPlaneManager>(FindObjectsInactive.Include);
            if (boundingBoxManager == null) boundingBoxManager = FindFirstObjectByType<ARBoundingBoxManager>(FindObjectsInactive.Include);
            if (anchorManager == null) anchorManager = FindFirstObjectByType<ARAnchorManager>(FindObjectsInactive.Include);
        }

        public void EnableTracking(bool active)
        {
            FindManagers();
            if (planeManager != null) planeManager.enabled = active;
            if (boundingBoxManager != null) boundingBoxManager.enabled = active;
            if (anchorManager != null) anchorManager.enabled = active;
        }

        public void SetAnchorVisualsVisible(bool visible)
        {
            visualsVisible = visible;
            for (int i = 0; i < anchorMarks.Count; i++)
            {
                if (anchorMarks[i] != null) anchorMarks[i].SetActive(visible);
            }
        }

        void Update()
        {
            if (Time.unscaledTime < nextAutoSync) return;
            nextAutoSync = Time.unscaledTime + 1.5f;

            RefreshCountsAndFloor();

            // Синхронизируем корень сцены с якорем, чтобы объекты не дрейфовали.
            if (sceneAnchor != null && worldRoot != null)
            {
                worldRoot.position = sceneAnchor.transform.position;
                worldRoot.rotation = sceneAnchor.transform.rotation;
            }

            if (!XRSettings.isDeviceActive) return;

            // Достраиваем поверхностные якоря, когда комната досканировалась.
            if (surfaceAnchors.Count < 3 && (PlaneCount > 0 || BoundingBoxCount > 0))
            {
                RebuildSurfaceAnchors();
            }

            // Автоматически обновляем якорь, если игрок отошёл далеко (> 3.5 м).
            if (hasCalibrated && headRef != null)
            {
                Vector3 delta = headRef.position - lastCalibratedHeadPos;
                delta.y = 0f;
                if (delta.magnitude > 3.5f)
                {
                    CreateSceneAnchor(headRef);
                }
            }
        }

        // Подсчитывает найденные плоскости, мебель и самый низкий уровень пола.
        void RefreshCountsAndFloor()
        {
            FindManagers();

            int planes = 0;
            float lowestY = float.MaxValue;
            bool foundFloor = false;

            if (planeManager != null && planeManager.enabled)
            {
                foreach (ARPlane plane in planeManager.trackables)
                {
                    if (!IsValidPlane(plane)) continue;
                    planes++;
                    if (plane.transform.position.y < lowestY)
                    {
                        lowestY = plane.transform.position.y;
                        foundFloor = true;
                    }
                }
            }

            int boxes = 0;
            if (boundingBoxManager != null && boundingBoxManager.enabled)
            {
                foreach (ARBoundingBox box in boundingBoxManager.trackables)
                {
                    if (IsValidBox(box)) boxes++;
                }
            }

            PlaneCount = planes;
            BoundingBoxCount = boxes;

            if (foundFloor)
            {
                DetectedFloorY = lowestY;
                HasDetectedFloor = true;
            }
        }

        // Полная ручная перекалибровка MR-пространства и пересоздание якорей.
        public void Recalibrate(Transform head, float floorY)
        {
            headRef = head;
            fallbackFloorY = floorY;

            EnableTracking(true);
            ClearAllAnchors();
            RefreshCountsAndFloor();

            CreateSceneAnchor(head);
            RebuildSurfaceAnchors();

            if (head != null) lastCalibratedHeadPos = head.position;
            hasCalibrated = true;
        }

        void CreateSceneAnchor(Transform head)
        {
            if (head == null) return;

            Vector3 forward = GameUtil.FlatForward(head);
            float floorY = HasDetectedFloor ? DetectedFloorY : fallbackFloorY;
            Pose targetPose = new Pose(new Vector3(head.position.x, floorY, head.position.z), Quaternion.LookRotation(forward));

            if (worldRoot != null)
                worldRoot.SetPositionAndRotation(targetPose.position, targetPose.rotation);

            lastCalibratedHeadPos = head.position;

            if (anchorManager == null || !anchorManager.enabled || !XRSettings.isDeviceActive) return;

            if (sceneAnchor != null)
            {
                anchorManager.TryRemoveAnchor(sceneAnchor);
                sceneAnchor = null;
            }

            ARPlane floorPlane = FindClosestPlane(targetPose.position);
            if (floorPlane != null)
            {
                sceneAnchor = anchorManager.AttachAnchor(floorPlane, targetPose);
                if (sceneAnchor != null && worldRoot != null)
                    worldRoot.SetPositionAndRotation(sceneAnchor.transform.position, sceneAnchor.transform.rotation);
            }
            else
            {
                AddSceneAnchorAsync(targetPose);
            }
        }

        async void AddSceneAnchorAsync(Pose pose)
        {
            if (anchorManager == null || !anchorManager.enabled) return;
            var result = await anchorManager.TryAddAnchorAsync(pose);
            if (this == null || !result.status.IsSuccess() || result.value == null) return;

            if (sceneAnchor != null) anchorManager.TryRemoveAnchor(sceneAnchor);
            sceneAnchor = result.value;
            if (worldRoot != null)
                worldRoot.SetPositionAndRotation(sceneAnchor.transform.position, sceneAnchor.transform.rotation);
        }

        // Ставит якоря с метками на обнаруженную мебель и горизонтальные плоскости комнаты.
        void RebuildSurfaceAnchors()
        {
            ClearSurfaceAnchors();
            if (anchorManager == null || !anchorManager.enabled || !XRSettings.isDeviceActive) return;

            int created = 0;

            if (boundingBoxManager != null && boundingBoxManager.enabled)
            {
                foreach (ARBoundingBox box in boundingBoxManager.trackables)
                {
                    if (created >= MaxSurfaceAnchors) break;
                    if (!IsValidBox(box)) continue;

                    Vector3 top = box.transform.TransformPoint(new Vector3(0f, box.size.y * 0.5f, 0f));
                    AddSurfaceAnchorAsync(new Pose(top, Quaternion.identity), true);
                    created++;
                }
            }

            if (planeManager != null && planeManager.enabled)
            {
                foreach (ARPlane plane in planeManager.trackables)
                {
                    if (created >= MaxSurfaceAnchors) break;
                    if (!IsValidPlane(plane)) continue;

                    Vector3 center = plane.transform.TransformPoint(new Vector3(plane.center.x, 0f, plane.center.y));
                    ARAnchor anchor = anchorManager.AttachAnchor(plane, new Pose(center, Quaternion.identity));
                    if (anchor != null)
                    {
                        RegisterAnchor(anchor, false);
                        created++;
                    }
                }
            }
        }

        async void AddSurfaceAnchorAsync(Pose pose, bool isFurniture)
        {
            if (anchorManager == null || !anchorManager.enabled) return;
            var result = await anchorManager.TryAddAnchorAsync(pose);
            if (this == null || !result.status.IsSuccess() || result.value == null) return;
            RegisterAnchor(result.value, isFurniture);
        }

        void RegisterAnchor(ARAnchor anchor, bool isFurniture)
        {
            surfaceAnchors.Add(anchor);
            GameObject mark = CreateMarkVisual(anchor.transform, isFurniture);
            mark.SetActive(visualsVisible);
            anchorMarks.Add(mark);
        }

        static GameObject CreateMarkVisual(Transform parent, bool isFurniture)
        {
            GameObject root = new GameObject(isFurniture ? "FurnitureAnchorMark" : "SurfaceAnchorMark");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(0f, 0.008f, 0f);

            Color ringColor = isFurniture ? new Color(0.85f, 0.30f, 0.16f) : new Color(0.55f, 0.12f, 0.16f);
            MakeDisc(root.transform, 0.32f, 0f, ringColor);
            MakeDisc(root.transform, 0.24f, 0.002f, new Color(0.08f, 0.03f, 0.04f));
            return root;
        }

        static void MakeDisc(Transform parent, float diameter, float y, Color color)
        {
            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(parent, false);
            disc.transform.localPosition = new Vector3(0f, y, 0f);
            disc.transform.localScale = new Vector3(diameter, 0.004f, diameter);
            Renderer r = disc.GetComponent<Renderer>();
            r.sharedMaterial = GameUtil.Unlit(color);
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // Выбирает точку спавна зверька на реальной мебели, плоскости комнаты или у якоря.
        public bool TryPickRealSurfacePoint(Transform head, float minDist, float maxDist, out Vector3 worldPoint)
        {
            worldPoint = Vector3.zero;
            if (head == null) return false;
            FindManagers();

            // 1. Сначала пробуем поверхности мебели (ARBoundingBox).
            if (boundingBoxManager != null && boundingBoxManager.enabled && Random.value < 0.45f)
            {
                List<ARBoundingBox> boxes = new List<ARBoundingBox>();
                foreach (ARBoundingBox box in boundingBoxManager.trackables)
                    if (IsValidBox(box)) boxes.Add(box);

                for (int i = 0; i < 6 && boxes.Count > 0; i++)
                {
                    ARBoundingBox box = boxes[Random.Range(0, boxes.Count)];
                    Vector3 local = new Vector3(Random.Range(-0.35f, 0.35f) * box.size.x, box.size.y * 0.5f, Random.Range(-0.35f, 0.35f) * box.size.z);
                    Vector3 p = box.transform.TransformPoint(local);
                    if (InHorizontalRange(p, head.position, minDist, maxDist))
                    {
                        worldPoint = p;
                        return true;
                    }
                }
            }

            // 2. Горизонтальные плоскости комнаты (ARPlane).
            if (planeManager != null && planeManager.enabled)
            {
                List<ARPlane> planes = new List<ARPlane>();
                foreach (ARPlane plane in planeManager.trackables)
                    if (IsValidPlane(plane)) planes.Add(plane);

                for (int i = 0; i < 10 && planes.Count > 0; i++)
                {
                    ARPlane plane = planes[Random.Range(0, planes.Count)];
                    Vector3 local = new Vector3(plane.center.x + Random.Range(-0.4f, 0.4f) * plane.size.x, 0f,
                                                plane.center.y + Random.Range(-0.4f, 0.4f) * plane.size.y);
                    Vector3 p = plane.transform.TransformPoint(local);
                    if (InHorizontalRange(p, head.position, minDist, maxDist))
                    {
                        worldPoint = p;
                        return true;
                    }
                }
            }

            // 3. Резерв: любой активный якорь в зоне досягаемости.
            for (int i = 0; i < surfaceAnchors.Count; i++)
            {
                ARAnchor anchor = surfaceAnchors[i];
                if (anchor != null && InHorizontalRange(anchor.transform.position, head.position, minDist, maxDist))
                {
                    worldPoint = anchor.transform.position;
                    return true;
                }
            }

            return false;
        }

        // Проверяет, находится ли точка в пределах реального пола или мебели.
        public bool IsPointOnRealSurface(Vector3 point)
        {
            bool anySurface = false;

            if (planeManager != null && planeManager.enabled)
            {
                foreach (ARPlane plane in planeManager.trackables)
                {
                    if (!IsValidPlane(plane)) continue;
                    anySurface = true;
                    Vector3 local = plane.transform.InverseTransformPoint(point);
                    if (Mathf.Abs(local.x - plane.center.x) <= plane.size.x * 0.5f - 0.05f
                        && Mathf.Abs(local.z - plane.center.y) <= plane.size.y * 0.5f - 0.05f)
                        return true;
                }
            }

            if (boundingBoxManager != null && boundingBoxManager.enabled)
            {
                foreach (ARBoundingBox box in boundingBoxManager.trackables)
                {
                    if (!IsValidBox(box)) continue;
                    anySurface = true;
                    Vector3 local = box.transform.InverseTransformPoint(point);
                    if (Mathf.Abs(local.x) <= box.size.x * 0.5f + 0.05f
                        && Mathf.Abs(local.z) <= box.size.z * 0.5f + 0.05f)
                        return true;
                }
            }

            return !anySurface;
        }

        public string GetStatusLine()
        {
            RefreshCountsAndFloor();
            if (PlaneCount > 0 || BoundingBoxCount > 0)
            {
                return "Поверхностей: <b>" + PlaneCount + "</b>  ·  Мебели: <b>" + BoundingBoxCount
                    + "</b>  ·  Якорей: <b>" + AnchorCount + "</b>";
            }
            return "Поверхности комнаты ещё не найдены (якорей: " + AnchorCount + ")";
        }

        ARPlane FindClosestPlane(Vector3 worldPos)
        {
            if (planeManager == null || !planeManager.enabled) return null;
            ARPlane best = null;
            float bestDist = float.MaxValue;
            foreach (ARPlane plane in planeManager.trackables)
            {
                if (!IsValidPlane(plane)) continue;
                float dist = Vector3.Distance(plane.transform.position, worldPos);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = plane;
                }
            }
            return best;
        }

        static bool IsValidPlane(ARPlane plane)
        {
            return plane != null
                && plane.alignment == PlaneAlignment.HorizontalUp
                && plane.size.x * plane.size.y >= MinPlaneArea;
        }

        static bool IsValidBox(ARBoundingBox box)
        {
            return box != null && box.size.x * box.size.z >= MinBoxArea;
        }

        static bool InHorizontalRange(Vector3 point, Vector3 center, float minDist, float maxDist)
        {
            Vector3 diff = point - center;
            diff.y = 0f;
            float dist = diff.magnitude;
            return dist >= minDist && dist <= maxDist;
        }

        void ClearSurfaceAnchors()
        {
            for (int i = 0; i < anchorMarks.Count; i++)
                if (anchorMarks[i] != null) Destroy(anchorMarks[i]);
            anchorMarks.Clear();

            if (anchorManager != null)
            {
                for (int i = 0; i < surfaceAnchors.Count; i++)
                    if (surfaceAnchors[i] != null) anchorManager.TryRemoveAnchor(surfaceAnchors[i]);
            }
            surfaceAnchors.Clear();
        }

        void ClearAllAnchors()
        {
            ClearSurfaceAnchors();
            if (sceneAnchor != null && anchorManager != null)
            {
                anchorManager.TryRemoveAnchor(sceneAnchor);
                sceneAnchor = null;
            }
        }

        void OnDestroy()
        {
            ClearAllAnchors();
        }
    }
}
