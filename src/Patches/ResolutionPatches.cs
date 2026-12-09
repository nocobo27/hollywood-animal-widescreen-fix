using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Utils.Settings;

namespace HollywoodAnimalWidescreenFix.Patches;

[HarmonyPatch(typeof(ScreenSettings))]
internal static class ResolutionPatches
{
    private static readonly AccessTools.FieldRef<ScreenSettings, UniversalRendererData> MapRendererOutlineDataRef =
        AccessTools.FieldRefAccess<ScreenSettings, UniversalRendererData>("mapRendererOutlineData");

    // Added in 0.8.74EA; queried via reflection so the same binary remains compatible with 0.8.73EA.
    private static readonly FieldInfo KawaseResolutionIndependentField =
        AccessTools.Field(typeof(KawaseBlur.KawaseBlurSettings), "resolutionIndependent");

    private static readonly FieldInfo KawaseReferenceHeightField =
        AccessTools.Field(typeof(KawaseBlur.KawaseBlurSettings), "referenceHeight");

    private static readonly (int Width, int Height)[] StandardResolutions =
    {
        (1920, 1080),
        (2560, 1080),
        (2560, 1440),
        (3440, 1440),
        (3840, 1600),
        (3840, 2160),
        (5120, 1440)
    };

    private static string _lastLoggedResolutionList = string.Empty;

    [HarmonyPatch(nameof(ScreenSettings.GetCorrectScreenResolution))]
    [HarmonyPrefix]
    private static bool GetCorrectScreenResolution_Prefix(int width, int height, ref ScreenResolution __result)
    {
        if (!PluginConfig.UnlockResolutions.Value)
            return true;

        if (width > 0 && height > 0)
        {
            __result = new ScreenResolution(width, height);
            return false;
        }

        return true;
    }

    [HarmonyPatch(nameof(ScreenSettings.GetAllResolutions))]
    [HarmonyPrefix]
    private static bool GetAllResolutions_Prefix(bool fullscreen, ref List<ScreenResolution> __result)
    {
        if (!PluginConfig.UnlockResolutions.Value)
            return true;

        GetActiveDisplayBounds(out int maxWidth, out int maxHeight);
        bool showAll = PluginConfig.ShowAllMonitorResolutions.Value;

        var unique = new HashSet<(int Width, int Height)>();

        if (showAll)
        {
            // Every OS-reported mode that fits the active display
            foreach (Resolution r in Screen.resolutions)
            {
                if (r.width <= 0 || r.height <= 0)
                    continue;
                if (r.width > maxWidth || r.height > maxHeight)
                    continue;

                unique.Add((r.width, r.height));
            }
        }
        else
        {
            // Keep the non-scrolling Settings dropdown clean: curated 16:9 / 21:9 / 32:9 presets >= 1080p that fit
            foreach (var preset in StandardResolutions)
            {
                if (preset.Width <= maxWidth && preset.Height <= maxHeight)
                {
                    unique.Add(preset);
                }
            }
        }

        // Parse optional user-defined custom resolutions (e.g. "2560x1080,3440x1440")
        string customRaw = PluginConfig.CustomResolutions.Value;
        if (!string.IsNullOrWhiteSpace(customRaw))
        {
            foreach (string token in customRaw.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = token.Trim().ToLowerInvariant().Split('x');
                if (parts.Length == 2 &&
                    int.TryParse(parts[0], out int cw) &&
                    int.TryParse(parts[1], out int ch) &&
                    cw > 0 && ch > 0 && cw <= maxWidth && ch <= maxHeight)
                {
                    unique.Add((cw, ch));
                }
            }
        }

        // Always include the active display's native resolution and current window size
        if (maxWidth > 0 && maxHeight > 0)
            unique.Add((maxWidth, maxHeight));
        if (Screen.width > 0 && Screen.height > 0 && Screen.width <= maxWidth && Screen.height <= maxHeight)
            unique.Add((Screen.width, Screen.height));

        // Sort descending (highest / native resolution first) so top options are always visible in the non-scrolling dropdown
        var sorted = unique
            .OrderByDescending(r => r.Width)
            .ThenByDescending(r => r.Height)
            .Select(r => new ScreenResolution(r.Width, r.Height))
            .ToList();

        if (PluginConfig.VerboseLogging.Value)
        {
            string summary = $"{maxWidth}x{maxHeight} (fullscreenArg={fullscreen}, showAll={showAll}): " +
                             string.Join(", ", sorted.Select(r => r.ToPrefString()));
            if (summary != _lastLoggedResolutionList)
            {
                _lastLoggedResolutionList = summary;
                Plugin.Log.LogInfo($"[Resolution] Dropdown resolutions for active display {summary}");
            }
        }

        __result = sorted;
        return false;
    }

    [HarmonyPatch(nameof(ScreenSettings.Apply))]
    [HarmonyPrefix]
    private static void Apply_Prefix(ScreenSettings __instance)
    {
        if (!PluginConfig.VerboseLogging.Value)
            return;

        Plugin.Log.LogInfo(
            $"[Resolution] ScreenSettings.Apply: Current={__instance.CurrentResolution} ({__instance.CurrentFullscreen}) -> Target={__instance.ResolutionTemp} ({__instance.FullscreenTemp})");
    }

    [HarmonyPatch("FixResolution")]
    [HarmonyPrefix]
    private static void FixResolution_Prefix()
    {
        if (!PluginConfig.VerboseLogging.Value)
            return;

        Plugin.Log.LogInfo(
            $"[Resolution] ScreenSettings.FixResolution called at Screen={Screen.width}x{Screen.height}, fullScreen={Screen.fullScreen}, mode={Screen.fullScreenMode}");
    }

    [HarmonyPatch("UpdateResolutionScale")]
    [HarmonyPostfix]
    private static void UpdateResolutionScale_Postfix(ScreenSettings __instance)
    {
        try
        {
            if (PluginConfig.FixOutlineBlurScaling.Value)
            {
                UniversalRendererData outlineData = MapRendererOutlineDataRef(__instance);
                if (outlineData != null && outlineData.rendererFeatures != null && outlineData.rendererFeatures.Count > 0)
                {
                    if (outlineData.rendererFeatures[0] is KawaseBlur blur && blur.settings != null)
                    {
                        bool hasNativeHeightScaling =
                            KawaseResolutionIndependentField != null &&
                            KawaseReferenceHeightField != null &&
                            KawaseResolutionIndependentField.GetValue(blur.settings) is true &&
                            KawaseReferenceHeightField.GetValue(blur.settings) is int refH &&
                            refH > 0;

                        // 0.8.74EA+ KawaseBlur scales offset by (cameraTargetHeight / referenceHeight) internally when
                        // resolutionIndependent is enabled; reset offset to 0.6f to cancel ScreenSettings' width-based
                        // scaling without double-scaling. Older builds scale explicitly by Screen.height / 2160f.
                        float oldOffset = blur.settings.offset;
                        float newOffset = hasNativeHeightScaling
                            ? 0.6f
                            : 0.6f * ((float)Screen.height / 2160f);

                        if (Mathf.Abs(oldOffset - newOffset) > 0.0005f)
                        {
                            blur.settings.offset = newOffset;
                            blur.Create(); // Refresh live CustomRenderPass copy of settings.offset
                            if (PluginConfig.VerboseLogging.Value)
                            {
                                Plugin.Log.LogInfo(
                                    $"[Rendering] Outline KawaseBlur offset adjusted: {oldOffset:F4} -> {newOffset:F4} " +
                                    $"(nativeHeightScaling={hasNativeHeightScaling} at {Screen.width}x{Screen.height})");
                            }
                        }
                    }
                }
            }

            CameraAspectPatches.SyncAllCameraAspects("UpdateResolutionScale");
            UiLayoutPatches.ApplyAllPreloadedViewFixes("UpdateResolutionScale");
            BirdViewMapBorderPatches.EnsureMapBordersSynced("UpdateResolutionScale");

            if (PluginConfig.LogOnResolutionChange.Value)
            {
                float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 0f;
                string displayDesc = "unknown";
                try
                {
                    DisplayInfo info = Screen.mainWindowDisplayInfo;
                    displayDesc = $"{info.name} ({info.width}x{info.height})";
                }
                catch { }

                Plugin.Log.LogInfo(
                    $"[Resolution] UpdateResolutionScale complete: {Screen.width}x{Screen.height} (aspect {aspect:F4}), mode={Screen.fullScreenMode}, display={displayDesc}");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[Resolution] UpdateResolutionScale postfix error: {ex.Message}");
        }
    }

    private static void GetActiveDisplayBounds(out int maxWidth, out int maxHeight)
    {
        try
        {
            DisplayInfo info = Screen.mainWindowDisplayInfo;
            if (info.width > 0 && info.height > 0)
            {
                maxWidth = info.width;
                maxHeight = info.height;
                return;
            }
        }
        catch
        {
            // Fall back to Display.main below
        }

        if (Display.main != null && Display.main.systemWidth > 0 && Display.main.systemHeight > 0)
        {
            maxWidth = Display.main.systemWidth;
            maxHeight = Display.main.systemHeight;
            return;
        }

        maxWidth = Math.Max(Screen.width, 1920);
        maxHeight = Math.Max(Screen.height, 1080);
    }
}
