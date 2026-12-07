using System;
using System.Collections.Generic;
using GUISystemModule;
using HarmonyLib;
using UI.Views;
using UnityEngine;
using UnityEngine.UI;

namespace HollywoodAnimalWidescreenFix.Patches;

internal static class UiLayoutPatches
{
    private struct OriginalRectState
    {
        public Vector2 SizeDelta;
        public bool HasImage;
        public bool PreserveAspect;
    }

    private static readonly Dictionary<int, OriginalRectState> OriginalStates = new Dictionary<int, OriginalRectState>();
    private static readonly HashSet<int> ProcessedViewIds = new HashSet<int>();
    private static int _processedWidth = -1;
    private static int _processedHeight = -1;

    private static readonly string[] BackgroundWithMaskPaths =
    {
        "BackgroundWithMask",
        "Container/BackgroundWithMask",
        "ContainerForSlide/BackgroundWithMask",
        "Pausable/BackgroundWithMask"
    };

    private static readonly string[] BackgroundWithMaskViewPrefixes =
    {
        "NegotiationView",
        "MovieScriptEditorView",
        "PreproductionEditorView",
        "PostProductionEditorView",
        "ReleaseEditorView",
        "PolluxCeremonyView"
    };

    private static readonly string[] CoverBackdropViewPrefixes =
    {
        "CharacterMessagePopupView",
        "SecurityAssignNewAgentView",
        "PrisonersView"
    };

    internal static float GetCurrentCanvasWidth()
    {
        // All root UI canvases in Hollywood Animal use ScaleWithScreenSize (ref=1920x1080, matchWidthOrHeight=1.0).
        // Direct math avoids expensive UnityEngine.Object.FindObjectOfType<GUISystem>() scene scans on every menu open.
        if (Screen.height > 0)
        {
            return 1080f * ((float)Screen.width / Screen.height);
        }
        return 1920f;
    }

    internal static void InvalidateCacheIfResolutionChanged()
    {
        if (Screen.width != _processedWidth || Screen.height != _processedHeight)
        {
            ProcessedViewIds.Clear();
            _processedWidth = Screen.width;
            _processedHeight = Screen.height;
        }
    }

    internal static void ApplyAllPreloadedViewFixes(string trigger)
    {
        if (!PluginConfig.FixUiLayouts.Value && !PluginConfig.FixFullscreenBackgrounds.Value)
            return;

        InvalidateCacheIfResolutionChanged();

        try
        {
            int fixedCount = 0;
            float canvasWidth = GetCurrentCanvasWidth();

            var gui = UnityEngine.Object.FindObjectOfType<GUISystem>();
            if (gui != null)
            {
                if (PluginConfig.FixUiLayouts.Value)
                {
                    Transform mainCanvasSideFade = gui.transform.Find("Canvas/SideFading");
                    if (FixSideFadingRect(mainCanvasSideFade))
                        fixedCount++;
                }

                Transform allViews = gui.transform.Find("AllViewsContainer");
                if (allViews != null)
                {
                    for (int i = 0; i < allViews.childCount; i++)
                    {
                        Transform view = allViews.GetChild(i);
                        if (view == null)
                            continue;

                        if (PluginConfig.FixUiLayouts.Value)
                        {
                            if (view.name.StartsWith("PauseMenuView", StringComparison.OrdinalIgnoreCase))
                            {
                                if (FixPauseMenuLayout(view)) fixedCount++;
                            }
                            else if (view.name.StartsWith("PerksView", StringComparison.OrdinalIgnoreCase))
                            {
                                if (FixPerksViewLayout(view)) fixedCount++;
                            }
                            else if (view.name.StartsWith("MainMenuView", StringComparison.OrdinalIgnoreCase))
                            {
                                if (FixMainMenuLoadingBar(view)) fixedCount++;
                            }

                            Transform sideFade = view.Find("SideFading");
                            if (FixSideFadingRect(sideFade))
                                fixedCount++;
                        }

                        if (PluginConfig.FixFullscreenBackgrounds.Value)
                        {
                            if (view.name.StartsWith("StageResultsView", StringComparison.OrdinalIgnoreCase))
                            {
                                if (FixStageResultsViewBackgrounds(view, canvasWidth)) fixedCount++;
                            }
                            else
                            {
                                if (FixBackgroundWithMask(view, canvasWidth)) fixedCount++;
                                if (FixSimpleFullscreenBackdrop(view, canvasWidth)) fixedCount++;
                            }
                        }
                    }
                }
            }

            if (PluginConfig.VerboseLogging.Value && fixedCount > 0)
            {
                Plugin.Log.LogInfo($"[UiLayout] Applied {fixedCount} prefab layout/background fixes ({trigger}, canvasWidth={canvasWidth:F1}).");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[UiLayout] Failed during preloaded layout fix pass ({trigger}): {ex.Message}");
        }
    }

    internal static void ApplyFixesToView(Transform view, float canvasWidth)
    {
        if (view == null)
            return;

        InvalidateCacheIfResolutionChanged();
        int id = view.GetInstanceID();
        if (!ProcessedViewIds.Add(id))
            return;

        string name = view.name;

        if (PluginConfig.FixUiLayouts.Value)
        {
            if (name.StartsWith("PauseMenuView", StringComparison.OrdinalIgnoreCase))
            {
                FixPauseMenuLayout(view);
            }
            else if (name.StartsWith("PerksView", StringComparison.OrdinalIgnoreCase))
            {
                FixPerksViewLayout(view);
            }
            else if (name.StartsWith("MainMenuView", StringComparison.OrdinalIgnoreCase))
            {
                FixMainMenuLoadingBar(view);
            }
            else if (name.IndexOf("DomenionView", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     name.IndexOf("DominionView", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     name.StartsWith("MainBuildingView", StringComparison.OrdinalIgnoreCase))
            {
                FixSideFadingRect(view.Find("SideFading"));
            }
        }

        if (PluginConfig.FixFullscreenBackgrounds.Value)
        {
            if (name.StartsWith("StageResultsView", StringComparison.OrdinalIgnoreCase))
            {
                FixStageResultsViewBackgrounds(view, canvasWidth);
            }
            else
            {
                for (int i = 0; i < BackgroundWithMaskViewPrefixes.Length; i++)
                {
                    if (name.StartsWith(BackgroundWithMaskViewPrefixes[i], StringComparison.OrdinalIgnoreCase))
                    {
                        FixBackgroundWithMask(view, canvasWidth);
                        return;
                    }
                }

                FixSimpleFullscreenBackdrop(view, canvasWidth);
            }
        }
    }

    private static OriginalRectState GetOrCacheOriginalState(RectTransform rt, Image img)
    {
        int id = rt.GetInstanceID();
        if (!OriginalStates.TryGetValue(id, out OriginalRectState state))
        {
            state = new OriginalRectState
            {
                SizeDelta = rt.sizeDelta,
                HasImage = img != null,
                PreserveAspect = img != null && img.preserveAspect
            };
            OriginalStates[id] = state;
        }
        return state;
    }

    internal static bool FixStageResultsViewBackgrounds(Transform stageResultsRoot, float canvasWidth)
    {
        if (stageResultsRoot == null)
            return false;

        bool isUltrawide = canvasWidth > 1925f;
        bool changed = false;
        string[] widthPaths =
        {
            "Backgrounds/Script",
            "Backgrounds/Script/Frame",
            "Backgrounds/PreProduction/Frame",
            "Backgrounds/PostProduction/Frame",
            "Backgrounds/PostProduction/Frame/img",
            "Backgrounds/Release/Frame",
            "Foregrounds/PostProduction/Panel",
            "Foregrounds/PostProduction/Panel/frames"
        };

        for (int i = 0; i < widthPaths.Length; i++)
        {
            Transform t = stageResultsRoot.Find(widthPaths[i]);
            if (t is not RectTransform rt)
                continue;

            var img = t.GetComponent<Image>();
            OriginalRectState orig = GetOrCacheOriginalState(rt, img);

            if (!isUltrawide)
            {
                // Restore original 16:9 width and preserveAspect when switching back from 21:9 -> 16:9
                if (Vector2.Distance(rt.sizeDelta, orig.SizeDelta) > 0.5f)
                {
                    rt.sizeDelta = orig.SizeDelta;
                    changed = true;
                }
                if (img != null && img.preserveAspect != orig.PreserveAspect)
                {
                    img.preserveAspect = orig.PreserveAspect;
                    changed = true;
                }
                continue;
            }

            if (Mathf.Abs(rt.anchorMax.x - rt.anchorMin.x) < 0.05f &&
                orig.SizeDelta.x >= 1915f &&
                Mathf.Abs(rt.sizeDelta.x - canvasWidth) > 2f)
            {
                rt.sizeDelta = new Vector2(canvasWidth, orig.SizeDelta.y);
                changed = true;
            }

            // Unity Image.preserveAspect=true pillarboxes the 16:9 sprite inside the expanded RectTransform
            if (img != null && img.preserveAspect)
            {
                img.preserveAspect = false;
                changed = true;
            }
        }

        // Release theater seats: right-anchored (2137.8 wide + 121 right overhang), pivot.y == 0, preserveAspect == true.
        // Compute exact vanilla drawn height from cached original size so switching between 21:9/16:9 is always exact & reversible!
        Transform seats = stageResultsRoot.Find("Foregrounds/Release/Seats");
        if (seats is RectTransform seatsRt)
        {
            var seatsImg = seats.GetComponent<Image>();
            OriginalRectState origSeats = GetOrCacheOriginalState(seatsRt, seatsImg);

            if (!isUltrawide)
            {
                if (Vector2.Distance(seatsRt.sizeDelta, origSeats.SizeDelta) > 0.5f)
                {
                    seatsRt.sizeDelta = origSeats.SizeDelta;
                    changed = true;
                }
                if (seatsImg != null && seatsImg.preserveAspect != origSeats.PreserveAspect)
                {
                    seatsImg.preserveAspect = origSeats.PreserveAspect;
                    changed = true;
                }
            }
            else
            {
                float targetSeatsWidth = Mathf.Max(origSeats.SizeDelta.x, canvasWidth + 240f);
                float targetSeatsHeight = origSeats.SizeDelta.y;
                if (seatsImg != null && origSeats.PreserveAspect && seatsImg.sprite != null && seatsImg.sprite.rect.height > 0f)
                {
                    float spriteAspect = seatsImg.sprite.rect.width / seatsImg.sprite.rect.height;
                    targetSeatsHeight = Mathf.Min(origSeats.SizeDelta.y, origSeats.SizeDelta.x / spriteAspect);
                }

                Vector2 targetSize = new Vector2(targetSeatsWidth, targetSeatsHeight);
                if (Vector2.Distance(seatsRt.sizeDelta, targetSize) > 1f)
                {
                    seatsRt.sizeDelta = targetSize;
                    changed = true;

                    if (PluginConfig.VerboseLogging.Value)
                    {
                        Plugin.Log.LogInfo($"[UiLayout] Adjusted Release/Seats: {origSeats.SizeDelta.x:F1}x{origSeats.SizeDelta.y:F1} -> {targetSize.x:F1}x{targetSize.y:F1}");
                    }
                }

                if (seatsImg != null && seatsImg.preserveAspect)
                {
                    seatsImg.preserveAspect = false;
                    changed = true;
                }
            }
        }

        // Render StageResultsView/Foregrounds (seats, abacus, desk props) behind Container so painted props never cover the menu card or buttons
        Transform container = stageResultsRoot.Find("Container");
        Transform foregrounds = stageResultsRoot.Find("Foregrounds");
        if (container != null && foregrounds != null && foregrounds.GetSiblingIndex() > container.GetSiblingIndex())
        {
            foregrounds.SetSiblingIndex(container.GetSiblingIndex());
            changed = true;

            if (PluginConfig.VerboseLogging.Value)
            {
                Plugin.Log.LogInfo("[UiLayout] Moved StageResultsView/Foregrounds behind Container so props never overlap the menu");
            }
        }

        if (changed && PluginConfig.VerboseLogging.Value)
        {
            Plugin.Log.LogInfo($"[UiLayout] Updated StageResultsView backgrounds for canvasWidth={canvasWidth:F1} (ultrawide={isUltrawide})");
        }
        return changed;
    }

    internal static bool FixBackgroundWithMask(Transform viewRoot, float canvasWidth)
    {
        if (viewRoot == null)
            return false;

        float coverScale = Mathf.Max(1f, canvasWidth / 1920f);
        bool changed = false;

        for (int i = 0; i < BackgroundWithMaskPaths.Length; i++)
        {
            Transform bgWithMask = viewRoot.Find(BackgroundWithMaskPaths[i]);
            if (bgWithMask == null)
                continue;

            // Only widen BackgroundWithMask if its parent is a fixed 1920-wide container (e.g., PolluxCeremonyView/Pausable),
            // setting absolute delta from 1920 (never additive +=, which would compound across resolution switches!).
            if (bgWithMask is RectTransform bgRt && bgRt.parent is RectTransform parentRt)
            {
                bool parentIsFixed1920 =
                    Mathf.Abs(parentRt.anchorMax.x - parentRt.anchorMin.x) < 0.05f &&
                    Mathf.Abs(parentRt.sizeDelta.x - 1920f) < 5f;

                if (parentIsFixed1920 && Mathf.Abs(bgRt.anchorMax.x - bgRt.anchorMin.x) > 0.9f)
                {
                    float targetExtra = Mathf.Max(0f, canvasWidth - 1920f);
                    if (Mathf.Abs(bgRt.sizeDelta.x - targetExtra) > 1f)
                    {
                        bgRt.sizeDelta = new Vector2(targetExtra, bgRt.sizeDelta.y);
                        changed = true;
                    }
                }
            }

            Transform container = bgWithMask.Find("Mask/Container");
            if (container is RectTransform containerRt)
            {
                // Uniform aspect-preserving "cover" scale so painted 16:9 room scenes fill 21:9 edge-to-edge without distortion
                if (Mathf.Abs(containerRt.sizeDelta.x - 1920f) < 5f &&
                    Mathf.Abs(containerRt.localScale.x - coverScale) > 0.005f)
                {
                    containerRt.localScale = new Vector3(coverScale, coverScale, 1f);
                    changed = true;

                    if (PluginConfig.VerboseLogging.Value)
                    {
                        Plugin.Log.LogInfo($"[UiLayout] Cover-scaled '{viewRoot.name}/{BackgroundWithMaskPaths[i]}/Mask/Container' to {coverScale:F4}x");
                    }
                }
            }
        }

        return changed;
    }

    internal static bool FixSimpleFullscreenBackdrop(Transform viewRoot, float canvasWidth)
    {
        if (viewRoot == null)
            return false;

        float coverScale = Mathf.Max(1f, canvasWidth / 1920f);
        bool changed = false;

        for (int i = 0; i < CoverBackdropViewPrefixes.Length; i++)
        {
            if (viewRoot.name.StartsWith(CoverBackdropViewPrefixes[i], StringComparison.OrdinalIgnoreCase))
            {
                changed |= ApplyCoverScaleTo1920Image(viewRoot.Find("Image"), viewRoot.name, coverScale);
                return changed;
            }
        }

        if (viewRoot.name.StartsWith("CharacterMessageWidePopupView", StringComparison.OrdinalIgnoreCase))
        {
            changed |= ApplyCoverScaleTo1920Image(viewRoot.Find("Container/Wrapper/CharacterMessagePopupView/Image"), viewRoot.name, coverScale);
        }
        else if (viewRoot.name.StartsWith("TutorialView", StringComparison.OrdinalIgnoreCase))
        {
            changed |= ApplyCoverScaleTo1920Image(viewRoot.Find("BGforChosenMovie"), viewRoot.name, coverScale);
        }

        return changed;
    }

    private static bool ApplyCoverScaleTo1920Image(Transform t, string viewName, float coverScale)
    {
        if (t is not RectTransform rt)
            return false;

        if (Mathf.Abs(rt.sizeDelta.x - 1920f) < 5f &&
            Mathf.Abs(rt.localScale.x - coverScale) > 0.005f)
        {
            rt.localScale = new Vector3(coverScale, coverScale, 1f);
            if (PluginConfig.VerboseLogging.Value)
            {
                Plugin.Log.LogInfo($"[UiLayout] Cover-scaled '{viewName}/{rt.name}' to {coverScale:F4}x");
            }
            return true;
        }
        return false;
    }

    internal static bool FixPauseMenuLayout(Transform pauseMenuRoot)
    {
        if (pauseMenuRoot == null)
            return false;

        bool changed = false;
        changed |= CenterLeftTopAnchoredPanel(pauseMenuRoot.Find("Content/MainButtonsSubPanel"));
        changed |= CenterLeftTopAnchoredPanel(pauseMenuRoot.Find("Content/SettingsSubpanel"));
        return changed;
    }

    private static bool CenterLeftTopAnchoredPanel(Transform t)
    {
        if (t is not RectTransform rt)
            return false;

        // Vanilla prefab has anc=(0,1)-(0,1), piv=(0.5,0.5), pos=(960,-540) (center of 1920x1080)
        bool isHardcoded1920Center =
            rt.anchorMin.x < 0.05f && rt.anchorMax.x < 0.05f &&
            Mathf.Abs(rt.anchoredPosition.x - 960f) < 5f;

        if (!isHardcoded1920Center)
            return false;

        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;

        if (PluginConfig.VerboseLogging.Value)
        {
            Plugin.Log.LogInfo($"[UiLayout] Centered PauseMenu panel '{rt.name}' -> anc=(0.5,0.5), pos=(0,0)");
        }
        return true;
    }

    internal static bool FixPerksViewLayout(Transform perksViewRoot)
    {
        if (perksViewRoot == null)
            return false;

        bool changed = false;

        // 1. Expand MainContainer from fixed 1920x1080 centered to full-canvas stretch (eliminates 16:9 vignette/mask seams & anchors edge UI properly)
        if (perksViewRoot.Find("MainContainer") is RectTransform mainContainer)
        {
            if (Mathf.Abs(mainContainer.anchorMax.x - mainContainer.anchorMin.x) < 0.5f &&
                Mathf.Abs(mainContainer.sizeDelta.x - 1920f) < 5f)
            {
                mainContainer.anchorMin = Vector2.zero;
                mainContainer.anchorMax = Vector2.one;
                mainContainer.offsetMin = Vector2.zero;
                mainContainer.offsetMax = Vector2.zero;
                changed = true;

                if (PluginConfig.VerboseLogging.Value)
                {
                    Plugin.Log.LogInfo("[UiLayout] Expanded PerksView/MainContainer to full-canvas stretch (0,0)-(1,1)");
                }
            }

            // 2. Expand Tree/ScrollRect from fixed 1920x1080 centered to full-canvas stretch so the full ultrawide viewport is interactive
            if (mainContainer.Find("Container/Tree/ScrollRect") is RectTransform scrollRect)
            {
                if (Mathf.Abs(scrollRect.anchorMax.x - scrollRect.anchorMin.x) < 0.5f &&
                    Mathf.Abs(scrollRect.sizeDelta.x - 1920f) < 5f)
                {
                    scrollRect.anchorMin = Vector2.zero;
                    scrollRect.anchorMax = Vector2.one;
                    scrollRect.offsetMin = Vector2.zero;
                    scrollRect.offsetMax = Vector2.zero;
                    changed = true;

                    if (PluginConfig.VerboseLogging.Value)
                    {
                        Plugin.Log.LogInfo("[UiLayout] Expanded PerksView/MainContainer/Container/Tree/ScrollRect to full-canvas stretch");
                    }
                }
            }

            if (changed)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(mainContainer);
            }
        }

        return changed;
    }

    internal static bool FixMainMenuLoadingBar(Transform mainMenuRoot)
    {
        if (mainMenuRoot == null)
            return false;

        if (mainMenuRoot.Find("BGContainer/LoadingBar") is not RectTransform loadingBar)
            return false;

        // Vanilla prefab has anc=(0.5,0.5)-(0.5,0.5), pos=(912,-461) -> 48px from right edge, 79px from bottom edge on 1920x1080
        bool isCenterAnchoredRightCorner =
            Mathf.Abs(loadingBar.anchorMin.x - 0.5f) < 0.05f &&
            Mathf.Abs(loadingBar.anchorMax.x - 0.5f) < 0.05f &&
            loadingBar.anchoredPosition.x > 800f;

        if (!isCenterAnchoredRightCorner)
            return false;

        float offsetFromRight = loadingBar.anchoredPosition.x - 960f;   // -48
        float offsetFromBottom = loadingBar.anchoredPosition.y + 540f;  // +79

        loadingBar.anchorMin = new Vector2(1f, 0f);
        loadingBar.anchorMax = new Vector2(1f, 0f);
        loadingBar.anchoredPosition = new Vector2(offsetFromRight, offsetFromBottom);

        if (PluginConfig.VerboseLogging.Value)
        {
            Plugin.Log.LogInfo($"[UiLayout] Re-anchored MainMenu/BGContainer/LoadingBar to bottom-right anc=(1,0), pos=({offsetFromRight:F1},{offsetFromBottom:F1})");
        }
        return true;
    }

    internal static bool FixSideFadingRect(Transform sideFadeTransform)
    {
        if (sideFadeTransform is not RectTransform rt)
            return false;

        // Vanilla SideFading: width=870, anc=(0.5,0)-(0.5,1), pos=(525,0) -> right edge at 525 + 435 = 960 (16:9 edge)
        bool isCenterAnchoredRightFade =
            Mathf.Abs(rt.anchorMin.x - 0.5f) < 0.05f &&
            Mathf.Abs(rt.anchorMax.x - 0.5f) < 0.05f &&
            rt.anchoredPosition.x > 400f;

        if (!isCenterAnchoredRightFade)
            return false;

        float offsetFromRight = rt.anchoredPosition.x - 960f; // 525 - 960 = -435
        rt.anchorMin = new Vector2(1f, rt.anchorMin.y);
        rt.anchorMax = new Vector2(1f, rt.anchorMax.y);
        rt.anchoredPosition = new Vector2(offsetFromRight, rt.anchoredPosition.y);

        if (PluginConfig.VerboseLogging.Value)
        {
            Plugin.Log.LogInfo($"[UiLayout] Re-anchored '{rt.parent?.name}/{rt.name}' to right edge anc=(1,0)-(1,1), pos=({offsetFromRight:F1},{rt.anchoredPosition.y:F1})");
        }
        return true;
    }
}

[HarmonyPatch(typeof(PauseMenuView), nameof(PauseMenuView.OnGuiShown))]
internal static class PauseMenuViewLayoutPatch
{
    private static void Prefix(PauseMenuView __instance)
    {
        if (PluginConfig.FixUiLayouts.Value && __instance != null)
        {
            UiLayoutPatches.FixPauseMenuLayout(__instance.transform);
        }
    }
}

[HarmonyPatch(typeof(PerksView), nameof(PerksView.OnGuiShown))]
internal static class PerksViewLayoutPatch
{
    private static void Prefix(PerksView __instance)
    {
        if (PluginConfig.FixUiLayouts.Value && __instance != null)
        {
            // Run in Prefix so treeViewportRect.rect.size is already 2580x1080 when ZoomScaleRect computes min scale!
            UiLayoutPatches.FixPerksViewLayout(__instance.transform);
        }
    }
}

[HarmonyPatch(typeof(MainMenuView), nameof(MainMenuView.OnGuiShown))]
internal static class MainMenuViewLayoutPatch
{
    private static void Prefix(MainMenuView __instance)
    {
        if (PluginConfig.FixUiLayouts.Value && __instance != null)
        {
            UiLayoutPatches.FixMainMenuLoadingBar(__instance.transform);
        }
    }
}

[HarmonyPatch(typeof(DomenionViewBase), nameof(DomenionViewBase.OnGuiShown))]
internal static class DomenionViewLayoutPatch
{
    private static void Prefix(DomenionViewBase __instance)
    {
        if (PluginConfig.FixUiLayouts.Value && __instance != null)
        {
            UiLayoutPatches.FixSideFadingRect(__instance.transform.Find("SideFading"));
        }
    }
}

[HarmonyPatch(typeof(StageResultsView), nameof(StageResultsView.OnGuiShown))]
internal static class StageResultsViewLayoutPatch
{
    private static void Prefix(StageResultsView __instance)
    {
        if (PluginConfig.FixFullscreenBackgrounds.Value && __instance != null)
        {
            UiLayoutPatches.FixStageResultsViewBackgrounds(__instance.transform, UiLayoutPatches.GetCurrentCanvasWidth());
        }
    }
}

[HarmonyPatch(typeof(NegotiationView), nameof(NegotiationView.OnGuiShown))]
internal static class NegotiationViewLayoutPatch
{
    private static void Prefix(NegotiationView __instance)
    {
        if (PluginConfig.FixFullscreenBackgrounds.Value && __instance != null)
        {
            UiLayoutPatches.FixBackgroundWithMask(__instance.transform, UiLayoutPatches.GetCurrentCanvasWidth());
        }
    }
}

[HarmonyPatch(typeof(GUILayer), "AddViewInternal")]
internal static class GuiLayerAddViewLayoutPatch
{
    private static void Prefix(GUIBaseView view)
    {
        if (view != null && (PluginConfig.FixUiLayouts.Value || PluginConfig.FixFullscreenBackgrounds.Value))
        {
            UiLayoutPatches.ApplyFixesToView(view.transform, UiLayoutPatches.GetCurrentCanvasWidth());
        }
    }
}
