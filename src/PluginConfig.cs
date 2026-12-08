using BepInEx.Configuration;
using UnityEngine;

namespace HollywoodAnimalWidescreenFix;

internal static class PluginConfig
{
    internal static ConfigEntry<bool> UnlockResolutions { get; private set; }
    internal static ConfigEntry<bool> ShowAllMonitorResolutions { get; private set; }
    internal static ConfigEntry<string> CustomResolutions { get; private set; }
    internal static ConfigEntry<bool> FixCameraAspectSync { get; private set; }
    internal static ConfigEntry<bool> FixCameraBoundsOscillation { get; private set; }
    internal static ConfigEntry<bool> FixBirdViewMapBorders { get; private set; }
    internal static ConfigEntry<bool> FixUiLayouts { get; private set; }
    internal static ConfigEntry<bool> FixFullscreenBackgrounds { get; private set; }
    internal static ConfigEntry<bool> FixBuildingsLeash { get; private set; }
    internal static ConfigEntry<bool> FixPerksTreeSlide { get; private set; }
    internal static ConfigEntry<bool> FixCustomScrollRect { get; private set; }
    internal static ConfigEntry<bool> FixOutlineBlurScaling { get; private set; }
    internal static ConfigEntry<bool> FixPosterPreRenderer { get; private set; }

    internal static ConfigEntry<bool> EnableDiagnostics { get; private set; }
    internal static ConfigEntry<KeyCode> DumpHotkey { get; private set; }
    internal static ConfigEntry<bool> LogOnResolutionChange { get; private set; }
    internal static ConfigEntry<bool> VerboseLogging { get; private set; }

    internal static void Bind(ConfigFile config)
    {
        UnlockResolutions = config.Bind(
            "1. Resolution",
            "UnlockResolutions",
            true,
            "Bypass the 16:9 clamp in ScreenSettings and populate real monitor resolutions (including 21:9/ultrawide) in the in-game Settings dropdown.");

        ShowAllMonitorResolutions = config.Bind(
            "1. Resolution",
            "ShowAllMonitorResolutions",
            false,
            "Include every OS-reported resolution (including legacy 720p/4:3/16:10 modes). Disabled by default because the in-game Settings dropdown has no scrollbar; when false, shows native + common 16:9/21:9/32:9 resolutions (>=1080p) highest-first.");

        CustomResolutions = config.Bind(
            "1. Resolution",
            "CustomResolutions",
            "",
            "Optional comma-separated extra resolutions to include in the Settings dropdown (e.g. '2560x1080,3440x1440').");

        FixCameraAspectSync = config.Bind(
            "2. Camera",
            "FixCameraAspectSync",
            true,
            "Sync aspect ratios of all map/UI/RenderTexture cameras (fixes MapCamera/PlacedBuildingCamera/OutlineCamera/LightCamera staying stuck at 16:9 after RT resize, which caused map UI and building previews to shift off-center).");

        FixCameraBoundsOscillation = config.Bind(
            "2. Camera",
            "FixCameraBoundsOscillation",
            true,
            "Prevent horizontal camera jitter in Map.GetCameraOutOfBoundsOffset when an ultrawide viewport is wider than cameraBounds.");

        FixBirdViewMapBorders = config.Bind(
            "2. Camera",
            "FixBirdViewMapBorders",
            true,
            "Extend MapBG with seamless mirrored side flanks and ensure MapCamera clears cleanly so Bird View (max zoom-out) shows continuous terrain instead of out-of-bounds artifacts on ultrawide.");

        FixUiLayouts = config.Bind(
            "3. UI",
            "FixUiLayouts",
            true,
            "Fix hardcoded 1920x1080 prefab anchors/containers (centers PauseMenuView, expands PerksView/Upgrade screen to full width, anchors MainMenu loading film strip to bottom-right, and anchors Dominion SideFading to right edge).");

        FixFullscreenBackgrounds = config.Bind(
            "3. UI",
            "FixFullscreenBackgrounds",
            true,
            "Fit 16:9-locked fullscreen background art to ultrawide without side gaps (uniform aspect-preserving cover scale on Negotiation/Movie Editor/Pollux/Popup backgrounds, and full-width frame expansion on StageResultsView).");

        FixBuildingsLeash = config.Bind(
            "3. UI",
            "FixBuildingsLeash",
            true,
            "Replace hardcoded 1920x1080 scaling in BuildingsLeash.UpdateAll with live canvas dimensions so Bird View / domain leashes align on ultrawide.");

        FixPerksTreeSlide = config.Bind(
            "3. UI",
            "FixPerksTreeSlide",
            true,
            "Scale PerksTreeView.slideDistance to the live canvas width so sliding perk trees fully clear ultrawide edges.");

        FixCustomScrollRect = config.Bind(
            "3. UI",
            "FixCustomScrollRect",
            true,
            "Fix middle-mouse scroll drag X scaling in CustomScrollRect (replaces hardcoded 1920/Screen.width with height-matched canvas scale).");

        FixOutlineBlurScaling = config.Bind(
            "4. Rendering",
            "FixOutlineBlurScaling",
            true,
            "Scale outline KawaseBlur offset by Screen.height/2160 instead of Screen.width/3840 so outlines match 16:9 thickness on ultrawide.");

        FixPosterPreRenderer = config.Bind(
            "4. Rendering",
            "FixPosterPreRenderer",
            true,
            "Sync CameraForPreRender's RenderTexture, aspect ratio, and Canvas layout before GetWorldCorners in ImagePreRenderer.TakeShot so dynamically rendered movie posters aren't cropped on ultrawide.");

        EnableDiagnostics = config.Bind(
            "5. Diagnostics",
            "EnableDiagnostics",
            true,
            "Enable the runtime diagnostics hotkey and dump file output (BepInEx/HollywoodAnimalWidescreen_Dump.txt).");

        DumpHotkey = config.Bind(
            "5. Diagnostics",
            "DumpHotkey",
            KeyCode.F9,
            "Hotkey to dump active resolution, cameras, canvases, map bounds, and visible UI hierarchy.");

        LogOnResolutionChange = config.Bind(
            "5. Diagnostics",
            "LogOnResolutionChange",
            true,
            "Automatically log resolution and canvas state when ScreenSettings updates resolution scale.");

        VerboseLogging = config.Bind(
            "5. Diagnostics",
            "VerboseLogging",
            false,
            "Log detailed patch triggers (resolution list generation, camera syncs, prefab adjustments) to BepInEx/LogOutput.log. Most feature toggles require a game restart to fully revert already-modified UI/cameras.");
    }
}
