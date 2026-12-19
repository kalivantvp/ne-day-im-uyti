using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NeDayImUyti.EditorTools
{
    /// <summary>
    /// Правила импорта для моделей и текстур игры:
    ///  - модели из Resources не тянут за собой анимации/камеры/свет;
    ///  - у топора разрешено читать вершины (так игра находит, где рукоять и где лезвие);
    ///  - текстуры топора ужимаются до 1024 (Quest не любит 4K) и получают правильный тип.
    /// </summary>
    public class GameAssetImportRules : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.Contains("/Resources/Axe/") && !assetPath.Contains("/Resources/Animals/")
                && !assetPath.Contains("/Resources/Props/")) return;

            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;

            if (assetPath.Contains("/Resources/Axe/")) importer.isReadable = true;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/Axe/") && !assetPath.Contains("/Resources/Props/")) return;

            var importer = (TextureImporter)assetImporter;
            importer.maxTextureSize = 1024;

            if (assetPath.Contains("_Normal."))
            {
                importer.textureType = TextureImporterType.NormalMap;
            }
            else if (!assetPath.Contains("_BaseColor."))
            {
                importer.sRGBTexture = false; // AO / Metallic / Roughness - это данные, а не цвет
            }
        }
    }

    /// <summary>
    /// Расставляет в открытой сцене топор и часть зверьков, чтобы их было видно в Scene view
    /// ещё до запуска игры. При запуске игры эти "превью" сами исчезают (компонент PreviewOnly).
    /// </summary>
    public static class ScenePreviewBuilder
    {
        const string RootName = "AssetPreview";
        const string MatPath = "Assets/Resources/Axe/AxeMaterial.mat";

        /// <summary>Готовый материал топора с текстурами. Игра берёт его из Resources.</summary>
        public static Material EnsureAxeMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (m != null) return m;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;

            m = new Material(shader);
            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Axe/Axe_BaseColor.png");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Axe/Axe_Normal.png");
            var ao = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Axe/Axe_AO.png");

            if (baseTex != null) m.SetTexture("_BaseMap", baseTex);
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.EnableKeyword("_NORMALMAP");
            }
            if (ao != null)
            {
                m.SetTexture("_OcclusionMap", ao);
                m.EnableKeyword("_OCCLUSIONMAP");
            }
            m.SetFloat("_Metallic", 0.6f);
            m.SetFloat("_Smoothness", 0.5f);

            AssetDatabase.CreateAsset(m, MatPath);
            AssetDatabase.SaveAssets();
            return m;
        }

        const string TreeMatPath = "Assets/Resources/Props/DeadTreeMaterial.mat";

        /// <summary>Готовый материал мёртвого дерева с текстурами. Игра берёт его из Resources.</summary>
        public static Material EnsureTreeMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(TreeMatPath);
            if (m != null) return m;

            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Props/DeadTree_BaseColor.jpg");
            if (baseTex == null) return null;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;

            m = new Material(shader);
            m.SetTexture("_BaseMap", baseTex);
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Props/DeadTree_Normal.jpg");
            var ao = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Props/DeadTree_AO.jpg");
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.EnableKeyword("_NORMALMAP");
            }
            if (ao != null)
            {
                m.SetTexture("_OcclusionMap", ao);
                m.EnableKeyword("_OCCLUSIONMAP");
            }
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 0.12f);

            AssetDatabase.CreateAsset(m, TreeMatPath);
            AssetDatabase.SaveAssets();
            return m;
        }

        [MenuItem("Не дай им уйти/Расставить арену и топор в сцене")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            Remove(false);

            var root = new GameObject(RootName);
            root.AddComponent<NeDayImUyti.PreviewOnly>();
            Undo.RegisterCreatedObjectUndo(root, "Превью ассетов");

            // где стоит игрок: перед ним и расставляем
            Vector3 origin = Vector3.zero;
            Vector3 fwd = Vector3.forward;
            float floorY = 0f;
            var cam = Camera.main != null ? Camera.main : Object.FindFirstObjectByType<Camera>();
            if (cam != null)
            {
                origin = cam.transform.position;
                fwd = cam.transform.forward;
                fwd.y = 0f;
                fwd = fwd.sqrMagnitude < 0.01f ? Vector3.forward : fwd.normalized;
                Transform top = cam.transform;
                while (top.parent != null) top = top.parent;
                floorY = top.position.y;
            }
            origin.y = floorY;

            // арена: пол, надгробия, свечи, мёртвые деревья (звери не расставляются, они появляются только в игре)
            EnsureTreeMaterial();
            var decor = new GameObject("Превью арены");
            decor.transform.SetParent(root.transform, false);
            decor.transform.position = origin;
            NeDayImUyti.Arena.BuildDecor(decor.transform);

            // топор: висит перед игроком на уровне груди, длина 0.7 м
            var axeAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Axe/Axe.fbx");
            if (axeAsset != null)
            {
                var axe = (GameObject)PrefabUtility.InstantiatePrefab(axeAsset, root.transform);
                axe.name = "Превью Топор";
                var mat = EnsureAxeMaterial();
                if (mat != null)
                {
                    foreach (var r in axe.GetComponentsInChildren<Renderer>())
                    {
                        var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                        for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                        r.sharedMaterials = mats;
                    }
                }
                Fit(axe, 0.7f, origin + fwd * 0.9f + Vector3.up * 1.1f, false);
            }

            Debug.Log("[NeDayImUyti] Scene preview updated.");
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }

        [MenuItem("Не дай им уйти/Убрать превью из сцены")]
        static void RemoveFromMenu()
        {
            Remove(true);
        }

        static void Remove(bool markDirty)
        {
            var existing = GameObject.Find(RootName);
            while (existing != null)
            {
                Object.DestroyImmediate(existing);
                existing = GameObject.Find(RootName);
            }
            if (markDirty) EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }

        /// <summary>Подгоняет размер по самой длинной стороне; если onGround - ставит "ногами" на точку.</summary>
        static void Fit(GameObject go, float targetSize, Vector3 position, bool onGround = true)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;

            go.transform.position = position;
            go.transform.localScale = Vector3.one;

            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            float m = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (m < 0.0001f) return;
            go.transform.localScale = Vector3.one * (targetSize / m);

            b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            float targetY = onGround ? position.y : position.y;
            Vector3 shift = new Vector3(position.x - b.center.x,
                onGround ? targetY - b.min.y : targetY - b.center.y,
                position.z - b.center.z);
            go.transform.position += shift;
        }
    }

    /// <summary>
    /// Один раз после добавления игры: переимпортирует ресурсы (чтобы правила импорта точно применились),
    /// создаёт материал топора и расставляет превью в открытой сцене.
    /// Повторить вручную: меню "Не дай им уйти".
    /// </summary>
    [InitializeOnLoad]
    public static class SetupOnce
    {
        static string Key { get { return "NDIU_setup_v3_" + Application.dataPath; } }

        static SetupOnce()
        {
            if (EditorPrefs.GetBool(Key, false)) return;
            EditorApplication.delayCall += Run;
        }

        static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += Run;
                return;
            }

            Reimport();
            ScenePreviewBuilder.EnsureAxeMaterial();
            ScenePreviewBuilder.EnsureTreeMaterial();
            ScenePreviewBuilder.Build();
            EditorPrefs.SetBool(Key, true);
        }

        [MenuItem("Не дай им уйти/Переимпортировать ресурсы")]
        static void Reimport()
        {
            if (AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.ImportAsset("Assets/Resources", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
        }
    }
}
