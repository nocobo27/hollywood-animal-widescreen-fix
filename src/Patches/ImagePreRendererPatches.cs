using System;
using HarmonyLib;
using UI.Common.Renderers;
using UnityEngine;
using UnityEngine.UI;

namespace HollywoodAnimalWidescreenFix.Patches;

[HarmonyPatch(typeof(ImagePreRenderer))]
internal static class ImagePreRendererPatches
{
    private static readonly AccessTools.FieldRef<ImagePreRenderer, Camera> CamRef =
        AccessTools.FieldRefAccess<ImagePreRenderer, Camera>("cam");

    private static readonly AccessTools.FieldRef<ImagePreRenderer, float> ScaleRef =
        AccessTools.FieldRefAccess<ImagePreRenderer, float>("scale");

    [HarmonyPatch("TakeShot", new[] { typeof(RectTransform) })]
    [HarmonyPrefix]
    private static void TakeShot_RectTransform_Prefix(ImagePreRenderer __instance, RectTransform target)
    {
        if (!PluginConfig.FixPosterPreRenderer.Value || __instance == null || Screen.width <= 0 || Screen.height <= 0)
            return;

        try
        {
            Camera cam = CamRef(__instance);
            if (cam == null)
                return;

            float scale = ScaleRef(__instance);
            int targetW = Mathf.FloorToInt(Screen.width * scale);
            int targetH = Mathf.FloorToInt(Screen.height * scale);
            if (targetW <= 0 || targetH <= 0)
                return;

            bool rtChanged = false;
            RenderTexture rt = cam.targetTexture;
            if (rt == null || rt.width != targetW || rt.height != targetH || !rt.sRGB)
            {
                int oldW = rt != null ? rt.width : 0;
                int oldH = rt != null ? rt.height : 0;
                if (rt != null)
                {
                    rt.Release();
                }

                cam.targetTexture = new RenderTexture(targetW, targetH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                rtChanged = true;

                if (PluginConfig.VerboseLogging.Value)
                {
                    Plugin.Log.LogInfo($"[PreRender] Pre-synced '{cam.name}' RT before GetWorldCorners: {oldW}x{oldH} -> {targetW}x{targetH}");
                }
            }

            float targetAspect = (float)targetW / targetH;
            if (rtChanged || Mathf.Abs(cam.aspect - targetAspect) > 0.002f)
            {
                cam.ResetAspect();
                if (Mathf.Abs(cam.aspect - targetAspect) > 0.002f)
                {
                    cam.aspect = targetAspect;
                }
            }

            // Force ScreenSpaceCamera canvas (ImagePreRenderCanvas) to update its rect to the new aspect
            // BEFORE TakeShot calls target.GetWorldCorners(array) and WorldToScreenPoint(cam, ...).
            if (target != null)
            {
                Canvas.ForceUpdateCanvases();
                Canvas parentCanvas = target.GetComponentInParent<Canvas>();
                Canvas rootCanvas = parentCanvas != null ? parentCanvas.rootCanvas : null;
                if (rootCanvas != null && rootCanvas.transform is RectTransform rootRt)
                {
                    float expectedCanvasWidth = 1080f * targetAspect;
                    if (rtChanged || Mathf.Abs(rootRt.rect.width - expectedCanvasWidth) > 5f)
                    {
                        // A ScreenSpaceCamera canvas on a disabled camera may only refresh its viewport rect
                        // when the camera renders; warm-render once so GetWorldCorners matches ReadPixels exactly.
                        RenderTexture prevActive = RenderTexture.active;
                        RenderTexture.active = cam.targetTexture;
                        cam.Render();
                        RenderTexture.active = prevActive;

                        Canvas.ForceUpdateCanvases();
                        LayoutRebuilder.ForceRebuildLayoutImmediate(rootRt);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[PreRender] Pre-sync failed in ImagePreRenderer.TakeShot: {ex.Message}");
        }
    }
}
