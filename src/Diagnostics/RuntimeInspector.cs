using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using GUISystemModule;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Utils.Settings;

namespace HollywoodAnimalWidescreenFix.Diagnostics;

internal static class RuntimeInspector
{
    private static readonly AccessTools.FieldRef<ScreenSettings, List<RenderTexture>> MapRTsRef =
        AccessTools.FieldRefAccess<ScreenSettings, List<RenderTexture>>("mapRenderTextures");

    private static readonly AccessTools.FieldRef<ScreenSettings, List<RenderTexture>> MapHalfRTsRef =
        AccessTools.FieldRefAccess<ScreenSettings, List<RenderTexture>>("mapHalfRenderTextures");

    private static readonly AccessTools.FieldRef<ScreenSettings, List<RenderTexture>> FullscreenRTsRef =
        AccessTools.FieldRefAccess<ScreenSettings, List<RenderTexture>>("fullscreenRenderTextures");

    internal static string DumpPath => Path.Combine(Paths.BepInExRootPath, "HollywoodAnimalWidescreen_Dump.txt");

    internal static void DumpState(string reason)
    {
        var sb = new StringBuilder(8192);
        sb.AppendLine("========================================================================");
        sb.AppendLine($"HOLLYWOOD ANIMAL WIDESCREEN DIAGNOSTIC DUMP ({reason})");
        sb.AppendLine($"Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Active Scene: {SceneManager.GetActiveScene().name}");
        sb.AppendLine("========================================================================");

        DumpScreenAndDisplay(sb);
        DumpScreenSettings(sb);
        DumpCameras(sb);
        DumpCanvases(sb);
        DumpMapState(sb);
        DumpGuiAndOverlays(sb);
        DumpTargetedViewsAnd1920Audit(sb);

        string report = sb.ToString();
        try
        {
            File.WriteAllText(DumpPath, report, Encoding.UTF8);
            Plugin.Log.LogInfo($"[Diagnostics] Wrote state dump ({report.Length} chars) to: {DumpPath}");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[Diagnostics] Failed to write dump file: {ex}");
        }

        // Also emit a concise summary to LogOutput.log
        Plugin.Log.LogInfo(
            $"[Diagnostics] Screen={Screen.width}x{Screen.height} (aspect={(Screen.height > 0 ? (float)Screen.width / Screen.height : 0f):F4}), mode={Screen.fullScreenMode}, dump saved -> {DumpPath}");
    }

    private static void DumpScreenAndDisplay(StringBuilder sb)
    {
        float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 0f;
        sb.AppendLine();
        sb.AppendLine("--- 1. SCREEN & DISPLAY ---");
        sb.AppendLine($"Screen: {Screen.width}x{Screen.height} | aspect={aspect:F4} | fullScreen={Screen.fullScreen} | mode={Screen.fullScreenMode}");
        try
        {
            DisplayInfo info = Screen.mainWindowDisplayInfo;
            sb.AppendLine($"MainWindowDisplayInfo: '{info.name}' {info.width}x{info.height} @ {info.refreshRate.value:F2}Hz | workArea={info.workArea}");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"MainWindowDisplayInfo: <error: {ex.Message}>");
        }

        if (Display.main != null)
        {
            sb.AppendLine($"Display.main: system={Display.main.systemWidth}x{Display.main.systemHeight}, rendering={Display.main.renderingWidth}x{Display.main.renderingHeight}");
        }

        var uniqueRes = Screen.resolutions
            .Select(r => $"{r.width}x{r.height}")
            .Distinct()
            .ToArray();
        sb.AppendLine($"Screen.resolutions (unique WxH, count={uniqueRes.Length}): {string.Join(", ", uniqueRes)}");
    }

    private static void DumpScreenSettings(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("--- 2. SCREEN SETTINGS & RENDER TEXTURES ---");
        var ss = UnityEngine.Object.FindObjectOfType<ScreenSettings>();
        if (ss == null)
        {
            sb.AppendLine("ScreenSettings: <not found>");
            return;
        }

        sb.AppendLine($"CurrentResolution={ss.CurrentResolution}, ResolutionTemp={ss.ResolutionTemp}, FullscreenTemp={ss.FullscreenTemp}, ResolutionScale={ss.ResolutionScale}");
        DumpRtList(sb, "mapRenderTextures", MapRTsRef(ss));
        DumpRtList(sb, "mapHalfRenderTextures", MapHalfRTsRef(ss));
        DumpRtList(sb, "fullscreenRenderTextures", FullscreenRTsRef(ss));
    }

    private static void DumpRtList(StringBuilder sb, string label, List<RenderTexture> rts)
    {
        if (rts == null)
        {
            sb.AppendLine($"  {label}: <null>");
            return;
        }

        sb.AppendLine($"  {label} ({rts.Count}):");
        foreach (var rt in rts)
        {
            if (rt == null) continue;
            sb.AppendLine($"    - {rt.name}: {rt.width}x{rt.height} (aspect={(rt.height > 0 ? (float)rt.width / rt.height : 0f):F4}, format={rt.format})");
        }
    }

    private static void DumpCameras(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("--- 3. CAMERAS ---");
        var cameras = Resources.FindObjectsOfTypeAll<Camera>()
            .Where(c => c != null && c.gameObject.scene.IsValid())
            .OrderBy(c => c.depth)
            .ThenBy(c => c.name);

        foreach (var cam in cameras)
        {
            string urpInfo = "";
            try
            {
                var urp = cam.GetComponent<UniversalAdditionalCameraData>();
                if (urp != null)
                {
                    int stackCount = urp.renderType == CameraRenderType.Base && urp.cameraStack != null ? urp.cameraStack.Count : 0;
                    urpInfo = $" | URP={urp.renderType}, stack={stackCount}, pp={urp.renderPostProcessing}";
                }
            }
            catch { }

            string rtInfo = cam.targetTexture != null
                ? $" | RT={cam.targetTexture.name}({cam.targetTexture.width}x{cam.targetTexture.height})"
                : "";

            sb.AppendLine(
                $"  [{(cam.isActiveAndEnabled ? "ON " : "OFF")}] {GetHierarchyPath(cam.transform)} | depth={cam.depth} | " +
                $"{(cam.orthographic ? $"Ortho(size={cam.orthographicSize:F2})" : $"Persp(fov={cam.fieldOfView:F2})")} | " +
                $"aspect={cam.aspect:F4} | phys={cam.usePhysicalProperties} | rect=({cam.rect.x:F2},{cam.rect.y:F2},{cam.rect.width:F2},{cam.rect.height:F2}) | " +
                $"px={cam.pixelWidth}x{cam.pixelHeight}{rtInfo}{urpInfo}");
        }
    }

    private static void DumpCanvases(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("--- 4. ROOT CANVASES & CANVAS SCALERS ---");
        var canvases = Resources.FindObjectsOfTypeAll<Canvas>()
            .Where(c => c != null && c.isRootCanvas && c.gameObject.scene.IsValid())
            .OrderBy(c => c.sortingOrder)
            .ThenBy(c => c.name);

        foreach (var canvas in canvases)
        {
            var rt = canvas.GetComponent<RectTransform>();
            var scaler = canvas.GetComponent<CanvasScaler>();
            string scalerInfo = scaler != null
                ? $" | Scaler({scaler.uiScaleMode}, ref={scaler.referenceResolution.x:F0}x{scaler.referenceResolution.y:F0}, matchMode={scaler.screenMatchMode}, matchWH={scaler.matchWidthOrHeight:F2})"
                : " | Scaler=<none>";

            string rtInfo = rt != null
                ? $" | rect={rt.rect.width:F1}x{rt.rect.height:F1}, sizeDelta={rt.sizeDelta.x:F1}x{rt.sizeDelta.y:F1}"
                : "";

            string camName = canvas.worldCamera != null ? canvas.worldCamera.name : "null";
            sb.AppendLine(
                $"  [{(canvas.isActiveAndEnabled ? "ON " : "OFF")}] {GetHierarchyPath(canvas.transform)} | mode={canvas.renderMode} | cam={camName} | scaleFactor={canvas.scaleFactor:F3}{rtInfo}{scalerInfo}");
        }
    }

    private static void DumpMapState(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("--- 5. STUDIO MAP & CAMERA BOUNDS ---");
        var map = UnityEngine.Object.FindObjectOfType<global::Map.Map>();
        if (map == null)
        {
            sb.AppendLine("Map: <not active in scene>");
            return;
        }

        Rect bounds = map.cameraBounds;
        sb.AppendLine($"cameraBounds: xMin={bounds.xMin:F2}, xMax={bounds.xMax:F2} (width={bounds.width:F2}) | yMin={bounds.yMin:F2}, yMax={bounds.yMax:F2} (height={bounds.height:F2})");
        sb.AppendLine($"zoomRange: min(out)={map.zoomRange.x:F2}, max(in)={map.zoomRange.y:F2} | currentZoom={map.Zoom:F2} (rel={map.ZoomRelative:F3})");
        sb.AppendLine($"BirdView config: birdPos={map.cameraBirdViewPosition}, birdRot={map.cameraBirdViewRotation}, regPos={map.cameraRegularViewPosition}, regRot={map.cameraRegularViewRotation}");

        var mapSystem = UnityEngine.Object.FindObjectOfType<global::Map.MapSystem>();
        if (mapSystem != null)
        {
            sb.AppendLine($"MapSystem: InBirdView={mapSystem.InBirdView}");
        }

        if (map.MapCamera != null)
        {
            sb.AppendLine($"MapCamera: pos={map.MapCamera.transform.position}, rot={map.MapCamera.transform.rotation.eulerAngles}, vFOV={map.VerticalFOV:F2}, hFOV={map.HorizontalFOV:F2}");
            try
            {
                Vector3 tl = map.ViewportToWorldPoint(new Vector3(0f, 1f, 0f));
                Vector3 tr = map.ViewportToWorldPoint(new Vector3(1f, 1f, 0f));
                Vector3 bl = map.ViewportToWorldPoint(new Vector3(0f, 0f, 0f));
                Vector3 br = map.ViewportToWorldPoint(new Vector3(1f, 0f, 0f));
                float topWidth = tr.x - tl.x;
                float botWidth = br.x - bl.x;
                sb.AppendLine($"Visible ground corners (z=0): TL=({tl.x:F2},{tl.y:F2}) TR=({tr.x:F2},{tr.y:F2}) BL=({bl.x:F2},{bl.y:F2}) BR=({br.x:F2},{br.y:F2})");
                sb.AppendLine($"Visible ground width: top={topWidth:F2}, bottom={botWidth:F2} vs cameraBounds.width={bounds.width:F2} (exceedsBounds={topWidth > bounds.width})");
            }
            catch (Exception ex)
            {
                sb.AppendLine($"ViewportToWorldPoint error: {ex.Message}");
            }
        }

        if (map.birdViewCanvasGroup != null)
        {
            sb.AppendLine($"birdViewCanvasGroup: {GetHierarchyPath(map.birdViewCanvasGroup.transform)} | active={map.birdViewCanvasGroup.gameObject.activeInHierarchy}, alpha={map.birdViewCanvasGroup.alpha:F2}");
            DumpTransformTree(sb, map.birdViewCanvasGroup.transform, 1, 4);
        }

        try
        {
            sb.AppendLine("Large / Edge Scene Renderers (size.x > 25 or |x| > 95):");
            var renderers = Resources.FindObjectsOfTypeAll<Renderer>()
                .Where(r => r != null && r.gameObject.scene.IsValid() && r.gameObject.activeInHierarchy && r.enabled)
                .Where(r => r.bounds.size.x > 25f || r.bounds.min.x < -95f || r.bounds.max.x > 95f)
                .OrderByDescending(r => r.bounds.size.x)
                .Take(40);

            foreach (var r in renderers)
            {
                Bounds b = r.bounds;
                Material mat = r.sharedMaterial;
                string matName = mat != null ? $"{mat.name} (shader={mat.shader?.name ?? "null"})" : "<null>";
                string texName = (mat != null && mat.mainTexture != null) ? $"{mat.mainTexture.name}({mat.mainTexture.width}x{mat.mainTexture.height},wrap={mat.mainTexture.wrapMode})" : "<none>";
                sb.AppendLine(
                    $"  - [{r.GetType().Name}] {GetHierarchyPath(r.transform)} | x=[{b.min.x:F1}..{b.max.x:F1}] (w={b.size.x:F1}) y=[{b.min.y:F1}..{b.max.y:F1}] (h={b.size.y:F1}) z={b.center.z:F1} | mat={matName} | tex={texName}");
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"Renderer audit error: {ex.Message}");
        }
    }

    private static void DumpGuiAndOverlays(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("--- 6. GUI SYSTEM & ACTIVE FULLSCREEN/OVERLAY CANDIDATES ---");
        var gui = UnityEngine.Object.FindObjectOfType<GUISystem>();
        if (gui != null)
        {
            sb.AppendLine($"GUISystem: CanvasSize={gui.CanvasSize.x:F1}x{gui.CanvasSize.y:F1}, ReferenceHeight={gui.ReferenceHeight:F1}, MapUIScale={gui.MapUIScale:F5}, InGame={GUISystem.InGame}");
        }

        // List active top-level children under active root canvases so Phase 4 can identify clipped panels/backgrounds quickly
        var rootCanvases = Resources.FindObjectsOfTypeAll<Canvas>()
            .Where(c => c != null && c.isRootCanvas && c.isActiveAndEnabled && c.gameObject.scene.IsValid());

        foreach (var canvas in rootCanvases)
        {
            sb.AppendLine($"  Active children under {canvas.name}:");
            for (int i = 0; i < canvas.transform.childCount; i++)
            {
                Transform child = canvas.transform.GetChild(i);
                if (!child.gameObject.activeInHierarchy)
                    continue;

                var rt = child as RectTransform;
                if (rt != null)
                {
                    sb.AppendLine(
                        $"    - {child.name} | rect={rt.rect.width:F1}x{rt.rect.height:F1} | anchors=({rt.anchorMin.x:F2},{rt.anchorMin.y:F2})-({rt.anchorMax.x:F2},{rt.anchorMax.y:F2}) | pos={rt.anchoredPosition.x:F1},{rt.anchoredPosition.y:F1}");
                }
                else
                {
                    sb.AppendLine($"    - {child.name} (Transform)");
                }
            }
        }
    }

    private static void DumpTargetedViewsAnd1920Audit(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("--- 7. TARGETED VIEW HIERARCHIES (PauseMenuView, PerksView, TechnologiesView + Active Views) ---");

        var allViewsContainer = GameObject.Find("GUISystem/AllViewsContainer")?.transform;
        if (allViewsContainer == null)
        {
            var gui = UnityEngine.Object.FindObjectOfType<GUISystem>();
            if (gui != null)
            {
                allViewsContainer = gui.transform.Find("AllViewsContainer");
            }
        }

        if (allViewsContainer == null)
        {
            sb.AppendLine("AllViewsContainer: <not found>");
            return;
        }

        string[] alwaysDump = { "PauseMenuView", "PerksView", "TechnologiesView", "MainMenuView", "SettingsView", "UIBirdView" };

        for (int i = 0; i < allViewsContainer.childCount; i++)
        {
            Transform view = allViewsContainer.GetChild(i);
            bool isBirdView = view.name.StartsWith("UIBirdView", StringComparison.OrdinalIgnoreCase);
            bool isTarget = alwaysDump.Any(n => view.name.StartsWith(n, StringComparison.OrdinalIgnoreCase));
            if (isTarget || view.gameObject.activeInHierarchy)
            {
                sb.AppendLine($"  [{(view.gameObject.activeInHierarchy ? "ON " : "OFF")}] VIEW: {view.name}");
                DumpTransformTree(sb, view, 1, isBirdView ? 6 : 4);
                if (isBirdView)
                {
                    DumpBirdViewDetails(sb, view);
                }
            }
        }

        sb.AppendLine();
        sb.AppendLine("--- 8. ALL-VIEWS 1920-WIDE / OFF-CENTER CONTAINER AUDIT ---");
        for (int i = 0; i < allViewsContainer.childCount; i++)
        {
            Transform view = allViewsContainer.GetChild(i);
            AuditChildrenFor1920(sb, view, view.name, 0, 3);
        }
    }

    private static void DumpTransformTree(StringBuilder sb, Transform t, int depth, int maxDepth)
    {
        if (depth > maxDepth)
            return;

        string indent = new string(' ', depth * 2 + 2);
        for (int i = 0; i < t.childCount; i++)
        {
            Transform child = t.GetChild(i);
            var rt = child as RectTransform;
            var comps = new List<string>();
            var img = child.GetComponent<Image>();
            if (img != null) comps.Add(img.preserveAspect ? "Image(pA)" : "Image");
            if (child.GetComponent<RawImage>() != null) comps.Add("RawImage");
            if (child.GetComponent<Mask>() != null) comps.Add("Mask");
            if (child.GetComponent<RectMask2D>() != null) comps.Add("RectMask2D");
            if (child.GetComponent<AspectRatioFitter>() != null) comps.Add("ARF");
            if (child.GetComponent<Canvas>() != null) comps.Add("Canvas");
            if (child.GetComponent<LayoutGroup>() != null) comps.Add("Layout");

            string compStr = comps.Count > 0 ? $" [{string.Join(",", comps)}]" : "";
            string state = child.gameObject.activeSelf ? "on" : "off";

            if (rt != null)
            {
                sb.AppendLine(
                    $"{indent}- ({state}) {child.name}{compStr} | rect={rt.rect.width:F1}x{rt.rect.height:F1} | sd={rt.sizeDelta.x:F1}x{rt.sizeDelta.y:F1} | anc=({rt.anchorMin.x:F2},{rt.anchorMin.y:F2})-({rt.anchorMax.x:F2},{rt.anchorMax.y:F2}) | piv=({rt.pivot.x:F2},{rt.pivot.y:F2}) | pos=({rt.anchoredPosition.x:F1},{rt.anchoredPosition.y:F1}) | scl=({rt.localScale.x:F2},{rt.localScale.y:F2})");
            }
            else
            {
                sb.AppendLine($"{indent}- ({state}) {child.name}{compStr} (Transform)");
            }

            if (depth < maxDepth && child.childCount > 0 && child.childCount <= 20)
            {
                DumpTransformTree(sb, child, depth + 1, maxDepth);
            }
        }
    }

    private static void AuditChildrenFor1920(StringBuilder sb, Transform t, string path, int depth, int maxDepth)
    {
        if (depth > maxDepth)
            return;

        for (int i = 0; i < t.childCount; i++)
        {
            Transform child = t.GetChild(i);
            var rt = child as RectTransform;
            string childPath = $"{path}/{child.name}";

            if (rt != null)
            {
                bool fixed1920SizeDelta = Mathf.Abs(rt.sizeDelta.x - 1920f) < 5f && Mathf.Abs(rt.anchorMax.x - rt.anchorMin.x) < 0.01f;
                bool fixed1920Rect = Mathf.Abs(rt.rect.width - 1920f) < 5f && Mathf.Abs(rt.anchorMax.x - rt.anchorMin.x) < 0.01f;
                bool suspiciousLeftCenter = rt.anchorMin.x < 0.05f && rt.anchorMax.x < 0.05f && Mathf.Abs(rt.anchoredPosition.x - 960f) < 60f;

                if (fixed1920SizeDelta || fixed1920Rect || suspiciousLeftCenter)
                {
                    sb.AppendLine(
                        $"  [AUDIT] {childPath} | rect={rt.rect.width:F1}x{rt.rect.height:F1} | sd={rt.sizeDelta.x:F1}x{rt.sizeDelta.y:F1} | anc=({rt.anchorMin.x:F2},{rt.anchorMin.y:F2})-({rt.anchorMax.x:F2},{rt.anchorMax.y:F2}) | pos=({rt.anchoredPosition.x:F1},{rt.anchoredPosition.y:F1})");
                }
            }

            if (depth < maxDepth && child.childCount > 0 && child.childCount <= 20)
            {
                AuditChildrenFor1920(sb, child, childPath, depth + 1, maxDepth);
            }
        }
    }

    private static void DumpBirdViewDetails(StringBuilder sb, Transform birdViewRoot)
    {
        try
        {
            var birdView = birdViewRoot.GetComponent<UI.Views.UIBirdView>();
            if (birdView == null)
                return;

            sb.AppendLine("    [UIBirdView Animators & Panels]");
            string[] animatorFields =
            {
                "vignetteShowAnimator",
                "leftPanelShowAnimator",
                "rightPanelShowAnimator",
                "topPanelShowAnimator",
                "bottomPanelShowAnimator"
            };

            foreach (string fieldName in animatorFields)
            {
                var fi = AccessTools.Field(typeof(UI.Views.UIBirdView), fieldName);
                var anim = fi?.GetValue(birdView) as Component;
                if (anim == null)
                {
                    sb.AppendLine($"      {fieldName}: <null>");
                    continue;
                }

                string extra = "";
                var fromField = AccessTools.Field(anim.GetType(), "slideFromOffset");
                var toField = AccessTools.Field(anim.GetType(), "slideToOffset");
                var origField = AccessTools.Field(anim.GetType(), "originalPosition");
                var absField = AccessTools.Field(anim.GetType(), "positionIsAbsolute");
                if (fromField != null || toField != null)
                {
                    extra = $" | from={fromField?.GetValue(anim)}, to={toField?.GetValue(anim)}, orig={origField?.GetValue(anim)}, abs={absField?.GetValue(anim)}";
                }
                sb.AppendLine($"      {fieldName}: [{anim.GetType().Name}] path={GetHierarchyPath(anim.transform)}{extra}");
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"    [UIBirdView Details Error: {ex.Message}]");
        }
    }

    private static string GetHierarchyPath(Transform t)
    {
        var parts = new Stack<string>();
        while (t != null)
        {
            parts.Push(t.name);
            t = t.parent;
        }
        return string.Join("/", parts);
    }
}
