using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace NeDayImUyti.EditorTools
{
    /// <summary>
    /// Только для редактора Unity без шлема: на время Play поднимает разрешение рендера и включает сглаживание,
    /// чтобы картинка в Game view была чёткой (даже если Scale у окна больше 1x).
    /// После выхода из Play настройки возвращаются как были. Сборка для Quest этот файл не использует.
    /// </summary>
    [InitializeOnLoad]
    public static class EditorCrispness
    {
        const string KeyOn = "NDIU_crisp_on";
        const string KeyScale = "NDIU_crisp_scale";
        const string KeyMsaa = "NDIU_crisp_msaa";

        const float CrispScale = 1.6f;
        const int CrispMsaa = 4;

        static EditorCrispness()
        {
            EditorApplication.playModeStateChanged += OnState;
            // если Unity закрылся/упал во время Play - вернуть настройки
            if (!EditorApplication.isPlayingOrWillChangePlaymode) Restore();
        }

        static UniversalRenderPipelineAsset Asset
        {
            get { return GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset; }
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.EnteredPlayMode) Apply();
            else if (s == PlayModeStateChange.ExitingPlayMode || s == PlayModeStateChange.EnteredEditMode) Restore();
        }

        static void Apply()
        {
            if (XRSettings.isDeviceActive) return; // в шлеме (Link) ничего не трогаем
            var a = Asset;
            if (a == null) return;

            if (!SessionState.GetBool(KeyOn, false))
            {
                SessionState.SetFloat(KeyScale, a.renderScale);
                SessionState.SetInt(KeyMsaa, a.msaaSampleCount);
                SessionState.SetBool(KeyOn, true);
            }
            a.renderScale = CrispScale;
            a.msaaSampleCount = CrispMsaa;
        }

        static void Restore()
        {
            if (!SessionState.GetBool(KeyOn, false)) return;
            var a = Asset;
            if (a != null)
            {
                a.renderScale = SessionState.GetFloat(KeyScale, 1f);
                a.msaaSampleCount = SessionState.GetInt(KeyMsaa, 1);
            }
            SessionState.SetBool(KeyOn, false);
        }
    }
}
