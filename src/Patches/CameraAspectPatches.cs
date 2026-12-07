using System;
using System.Collections.Generic;
using GUISystemModule;
using HarmonyLib;
using UnityEngine;

namespace HollywoodAnimalWidescreenFix.Patches;

internal static class CameraAspectPatches
{
    private static readonly AccessTools.FieldRef<GUISystem, RenderTexture> AppZoomRtRef =
        AccessTools.FieldRefAccess<GUISystem, RenderTexture>("appZoomRenderTextureLink");

    // Fixed-size offscreen utility render textures that should NOT be resized or forced to screen aspect
    private static readonly HashSet<string> ExcludedRtNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "TextEffects",
        "CaptureTexture"
    };

    private static readonly Dictionary<int, (int Width, int Height)> OriginalRtSizes = new Dictionary<int, (int, int)>();

    private static int _lastSyncedWidth = -1;
    private static int _lastSyncedHeight = -1;
    private static float _nextDriftSyncUnscaledTime;
    private static GUISystem _cachedGui;

    internal static void SyncAllCameraAspects(string trigger)
    {
        if (!PluginConfig.FixCameraAspectSync.Value)
            return;

        if (Screen.width <= 0 || Screen.height <= 0)
            return;

        float screenAspect = (float)Screen.width / Screen.height;
        int syncedCount = 0;
        int resizedRtCount = 0;

        try
        {
            // 1. Resize GUISystem's AppZoom render texture BEFORE the camera loop (and never while actively zoomed!)
            if (_cachedGui == null)
            {
                _cachedGui = UnityEngine.Object.FindObjectOfType<GUISystem>();
            }
            if (_cachedGui != null && !_cachedGui.IsAppZoomed)
            {
                RenderTexture zoomRt = AppZoomRtRef(_cachedGui);
                if (zoomRt != null && SyncRenderTextureAspect(zoomRt, screenAspect))
                {
                    resizedRtCount++;
                }
            }

            // 2. Sync all scene cameras
            Camera[] allCameras = Resources.FindObjectsOfTypeAll<Camera>();
            for (int i = 0; i < allCameras.Length; i++)
            {
                Camera cam = allCameras[i];
                if (cam == null || !cam.gameObject.scene.IsValid())
                    continue;

                if (cam.name.IndexOf("SVG", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                // Skip sub-viewport cameras (non-fullscreen rect)
                Rect camRect = cam.rect;
                if (camRect.width < 0.99f || camRect.height < 0.99f)
                    continue;

                RenderTexture rt = cam.targetTexture;
                if (rt != null)
                {
                    if (!string.IsNullOrEmpty(rt.name) && ExcludedRtNames.Contains(rt.name))
                        continue;

                    // LightTexture is authored at 3840x2160 (not in ScreenSettings RT lists).
                    // Match screen aspect on ultrawide, and restore authored 3840x2160 when returning to 16:9.
                    if (string.Equals(rt.name, "LightTexture", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(cam.name, "LightCamera", StringComparison.OrdinalIgnoreCase))
                    {
                        if (SyncRenderTextureAspect(rt, screenAspect))
                        {
                            resizedRtCount++;
                        }
                    }

                    // Only touch RT cameras whose RT aspect matches the current screen aspect
                    float rtAspect = rt.height > 0 ? (float)rt.width / rt.height : 0f;
                    if (Mathf.Abs(rtAspect - screenAspect) > 0.05f)
                        continue;

                    // Re-assign targetTexture so Unity invalidates cached viewport/aspect after in-place RT resize
                    if (Mathf.Abs(cam.aspect - screenAspect) > 0.002f)
                    {
                        cam.targetTexture = null;
                        cam.targetTexture = rt;
                    }
                }

                float beforeAspect = cam.aspect;
                if (Mathf.Abs(beforeAspect - screenAspect) > 0.002f)
                {
                    cam.ResetAspect();
                    // Only apply explicit aspect fallback if ResetAspect() still left a fullscreen/matching-RT camera stale
                    if (Mathf.Abs(cam.aspect - screenAspect) > 0.002f)
                    {
                        cam.aspect = screenAspect;
                    }

                    syncedCount++;
                    if (PluginConfig.VerboseLogging.Value)
                    {
                        Plugin.Log.LogInfo(
                            $"[CameraAspect] Synced '{cam.name}' ({(cam.isActiveAndEnabled ? "ON" : "OFF")}): {beforeAspect:F4} -> {cam.aspect:F4} (RT={(rt != null ? $"{rt.name} {rt.width}x{rt.height}" : "screen")})");
                    }
                }
            }

            _lastSyncedWidth = Screen.width;
            _lastSyncedHeight = Screen.height;

            if (PluginConfig.VerboseLogging.Value && (syncedCount > 0 || resizedRtCount > 0))
            {
                Plugin.Log.LogInfo(
                    $"[CameraAspect] Sync ({trigger}) complete at {Screen.width}x{Screen.height} (aspect={screenAspect:F4}): synced {syncedCount} cameras, resized {resizedRtCount} RTs.");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[CameraAspect] Sync failed ({trigger}): {ex.Message}");
        }
    }

    internal static void CheckAndSyncIfNeeded()
    {
        if (!PluginConfig.FixCameraAspectSync.Value || Screen.width <= 0 || Screen.height <= 0)
            return;

        try
        {
            bool screenChanged = Screen.width != _lastSyncedWidth || Screen.height != _lastSyncedHeight;
            if (screenChanged)
            {
                SyncAllCameraAspects("ScreenSizeChange");
                return;
            }

            if (Time.unscaledTime < _nextDriftSyncUnscaledTime)
                return;

            float screenAspect = (float)Screen.width / Screen.height;
            Camera mapCam = global::Map.MapSystem.MapCameraGlobal;
            if (mapCam != null && Mathf.Abs(mapCam.aspect - screenAspect) > 0.002f)
            {
                _nextDriftSyncUnscaledTime = Time.unscaledTime + 0.5f;
                SyncAllCameraAspects("MapCameraDrift");
            }
        }
        catch (Exception ex)
        {
            _nextDriftSyncUnscaledTime = Time.unscaledTime + 2f;
            Plugin.Log.LogWarning($"[CameraAspect] CheckAndSyncIfNeeded error: {ex.Message}");
        }
    }

    private static bool SyncRenderTextureAspect(RenderTexture rt, float screenAspect)
    {
        if (rt == null || Screen.width <= 0 || Screen.height <= 0)
            return false;

        int id = rt.GetInstanceID();
        if (!OriginalRtSizes.TryGetValue(id, out var orig))
        {
            orig = (rt.width, rt.height);
            OriginalRtSizes[id] = orig;
        }

        float origAspect = orig.Height > 0 ? (float)orig.Width / orig.Height : (16f / 9f);
        int targetW;
        int targetH;

        if (Mathf.Abs(screenAspect - origAspect) < 0.02f)
        {
            // Back at authored 16:9 aspect: restore original dimensions (e.g. 3840x2160)
            targetW = orig.Width;
            targetH = orig.Height;
        }
        else
        {
            targetW = Screen.width;
            targetH = Screen.height;
        }

        if (rt.width == targetW && rt.height == targetH)
            return false;

        int oldW = rt.width;
        int oldH = rt.height;
        rt.Release();
        rt.width = targetW;
        rt.height = targetH;
        rt.Create();

        if (PluginConfig.VerboseLogging.Value)
        {
            Plugin.Log.LogInfo($"[CameraAspect] Resized RenderTexture '{rt.name}': {oldW}x{oldH} -> {targetW}x{targetH}");
        }
        return true;
    }
}
