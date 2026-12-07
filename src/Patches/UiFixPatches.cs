using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GUISystemModule;
using HarmonyLib;
using Map;
using PP.UI;
using UI.Common.Animations;
using UI.Views.Perks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HollywoodAnimalWidescreenFix.Patches;

[HarmonyPatch(typeof(BuildingsLeash))]
internal static class BuildingsLeashPatches
{
    private static readonly AccessTools.FieldRef<BuildingsLeash, List<(BuildingView buildingView, Image dot, Image line, BuildingView domenion)>> ActiveObjectsRef =
        AccessTools.FieldRefAccess<BuildingsLeash, List<(BuildingView, Image, Image, BuildingView)>>("activeObjects");

    private static readonly AccessTools.FieldRef<BuildingsLeash, MapSystem> MapSystemRef =
        AccessTools.FieldRefAccess<BuildingsLeash, MapSystem>("mapSystem");

    private static readonly AccessTools.FieldRef<BuildingsLeash, GUISystem> GuiSystemRef =
        AccessTools.FieldRefAccess<BuildingsLeash, GUISystem>("guiSystem");

    private static readonly AccessTools.FieldRef<BuildingsLeash, BuildingView> BlockedBuildingViewRef =
        AccessTools.FieldRefAccess<BuildingsLeash, BuildingView>("blockedBuildingView");

    private static readonly AccessTools.FieldRef<BuildingsLeash, float> OffsetRef =
        AccessTools.FieldRefAccess<BuildingsLeash, float>("offset");

    private static readonly int HeightProp = Shader.PropertyToID("_Height");
    private static readonly int OffsetProp = Shader.PropertyToID("_Offset");

    [HarmonyPatch("UpdateAll")]
    [HarmonyPrefix]
    private static bool UpdateAll_Prefix(BuildingsLeash __instance)
    {
        if (!PluginConfig.FixBuildingsLeash.Value)
            return true;

        var activeObjects = ActiveObjectsRef(__instance);
        var mapSystem = MapSystemRef(__instance);
        if (activeObjects == null || mapSystem == null || mapSystem.MapCamera == null)
            return true;

        var guiSystem = GuiSystemRef(__instance);
        Vector3 scale;
        if (guiSystem != null)
        {
            Vector2 canvasSize = guiSystem.CanvasSize;
            scale = new Vector3(canvasSize.x, canvasSize.y, 0f);
        }
        else
        {
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : (16f / 9f);
            scale = new Vector3(1080f * aspect, 1080f, 0f);
        }

        Vector3 centerShift = new Vector3(-0.5f, -0.5f, 0f);
        BuildingView blocked = BlockedBuildingViewRef(__instance);
        float offsetVal = OffsetRef(__instance);
        Camera mapCam = mapSystem.MapCamera;

        for (int i = 0; i < activeObjects.Count; i++)
        {
            var (buildingView, dot, line, domenion) = activeObjects[i];
            if (buildingView == null || dot == null)
                continue;

            Vector3 dotPos = mapCam.WorldToViewportPoint(buildingView.transform.position) + centerShift;
            dotPos.Scale(scale);
            dot.rectTransform.anchoredPosition = dotPos;

            if (domenion != null && line != null)
            {
                Vector3 domPos = mapCam.WorldToViewportPoint(domenion.transform.position) + centerShift;
                domPos.Scale(scale);
                line.rectTransform.anchoredPosition = domPos;

                Vector3 delta = dotPos - domPos;
                float magnitude = delta.magnitude;
                Vector2 sd = line.rectTransform.sizeDelta;
                line.rectTransform.sizeDelta = new Vector2(sd.x, magnitude);
                line.transform.localRotation = Quaternion.Euler(0f, 0f, Vector2.SignedAngle(Vector2.up, new Vector2(delta.x, delta.y)));
                line.materialForRendering.SetFloat(HeightProp, magnitude);
                line.materialForRendering.SetFloat(OffsetProp, offsetVal);

                if (buildingView == blocked)
                {
                    line.gameObject.SetActive(false);
                }
                else if (!line.gameObject.activeSelf)
                {
                    line.gameObject.SetActive(true);
                }
            }
        }

        return false;
    }
}

[HarmonyPatch(typeof(PerksTreeView))]
internal static class PerksTreeViewPatches
{
    private static readonly AccessTools.FieldRef<PerksTreeView, float> SlideDistanceRef =
        AccessTools.FieldRefAccess<PerksTreeView, float>("slideDistance");

    private static void SyncSlideDistance(PerksTreeView instance)
    {
        if (!PluginConfig.FixPerksTreeSlide.Value || instance == null)
            return;

        float targetWidth = Mathf.Max(1920f, UiLayoutPatches.GetCurrentCanvasWidth());
        Canvas rootCanvas = instance.GetComponentInParent<Canvas>();
        if (rootCanvas != null && rootCanvas.rootCanvas != null)
        {
            RectTransform rt = rootCanvas.rootCanvas.GetComponent<RectTransform>();
            if (rt != null && rt.rect.width > targetWidth)
            {
                targetWidth = rt.rect.width;
            }
        }

        SlideDistanceRef(instance) = targetWidth;
    }

    [HarmonyPatch("SlideLeft")]
    [HarmonyPrefix]
    private static void SlideLeft_Prefix(PerksTreeView __instance) => SyncSlideDistance(__instance);

    [HarmonyPatch("SlideRight")]
    [HarmonyPrefix]
    private static void SlideRight_Prefix(PerksTreeView __instance) => SyncSlideDistance(__instance);
}

[HarmonyPatch]
internal static class CustomScrollRectPatches
{
    private static MethodBase _cachedTarget;

    private static bool Prepare()
    {
        _cachedTarget = AccessTools.GetDeclaredMethods(typeof(CustomScrollRect))
            .FirstOrDefault(m => m.Name.Contains("GetEventData"));
        if (_cachedTarget == null)
        {
            Plugin.Log?.LogWarning("[UiFix] Could not locate CustomScrollRect.GetEventData; skipping middle-mouse drag patch.");
            return false;
        }
        return true;
    }

    private static MethodBase TargetMethod() => _cachedTarget;

    private static void Postfix(ref PointerEventData __result)
    {
        if (!PluginConfig.FixCustomScrollRect.Value || __result == null || Screen.height <= 0)
            return;

        // Height-matched 1080p canvas: both X and Y scale by 1080 / Screen.height (not 1920 / Screen.width)
        float uiScale = 1080f / Screen.height;
        Vector3 mouse = Input.mousePosition;
        __result.position = new Vector2(mouse.x * uiScale, mouse.y * uiScale);
    }
}
