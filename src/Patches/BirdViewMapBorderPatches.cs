using System;
using HarmonyLib;
using UnityEngine;

namespace HollywoodAnimalWidescreenFix.Patches;

[HarmonyPatch(typeof(global::Map.Map))]
internal static class BirdViewMapBorderPatches
{
    private const string LeftFlankName = "WidescreenFix_MapBG_LeftFlank";
    private const string RightFlankName = "WidescreenFix_MapBG_RightFlank";
    private const float SeamOverlap = 0.05f;
    private const float DepthOffset = 0.02f;

    private static bool _hasSavedClearState;
    private static int _savedCameraId;
    private static CameraClearFlags _origClearFlags;
    private static Color _origBgColor;

    [HarmonyPatch("OnBirdView")]
    [HarmonyPrefix]
    private static void OnBirdView_Prefix(global::Map.Map __instance)
    {
        EnsureMapBordersSynced(__instance, "OnBirdView");
    }

    internal static void EnsureMapBordersSynced(string trigger)
    {
        var map = UnityEngine.Object.FindObjectOfType<global::Map.Map>();
        if (map != null)
        {
            EnsureMapBordersSynced(map, trigger);
        }
    }

    internal static void EnsureMapBordersSynced(global::Map.Map map, string trigger)
    {
        if (!PluginConfig.FixBirdViewMapBorders.Value || map == null || Screen.height <= 0)
            return;

        try
        {
            float aspect = (float)Screen.width / Screen.height;
            bool isUltrawide = aspect > (16f / 9f) + 0.02f;

            SyncMapCameraClearFlags(map.MapCamera, isUltrawide);
            SyncMapBgFlanks(map, isUltrawide, trigger);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[BirdView] Failed to sync map borders ({trigger}): {ex.Message}");
        }
    }

    private static void SyncMapCameraClearFlags(Camera mapCam, bool isUltrawide)
    {
        if (mapCam == null)
            return;

        int camId = mapCam.GetInstanceID();
        if (!_hasSavedClearState || _savedCameraId != camId)
        {
            _savedCameraId = camId;
            _origClearFlags = mapCam.clearFlags;
            _origBgColor = mapCam.backgroundColor;
            _hasSavedClearState = true;
        }

        if (isUltrawide)
        {
            if (mapCam.clearFlags == CameraClearFlags.Nothing || mapCam.clearFlags == CameraClearFlags.Depth)
            {
                mapCam.clearFlags = CameraClearFlags.SolidColor;
                mapCam.backgroundColor = new Color(0.05f, 0.045f, 0.045f, 1f);
                if (PluginConfig.VerboseLogging.Value)
                {
                    Plugin.Log.LogInfo($"[BirdView] Updated MapCamera clearFlags: {_origClearFlags} -> SolidColor");
                }
            }
        }
        else if (mapCam.clearFlags != _origClearFlags)
        {
            mapCam.clearFlags = _origClearFlags;
            mapCam.backgroundColor = _origBgColor;
        }
    }

    private static void SyncMapBgFlanks(global::Map.Map map, bool isUltrawide, string trigger)
    {
        Transform mapBg = map.transform.Find("MapBG/MapBG");
        if (mapBg == null)
        {
            var go = GameObject.Find("Map/MapBG/MapBG");
            if (go != null)
                mapBg = go.transform;
        }

        if (mapBg == null || mapBg.parent == null)
            return;

        Transform parent = mapBg.parent;
        Transform existingLeft = parent.Find(LeftFlankName);
        Transform existingRight = parent.Find(RightFlankName);

        if (!isUltrawide)
        {
            if (existingLeft != null && existingLeft.gameObject.activeSelf)
                existingLeft.gameObject.SetActive(false);
            if (existingRight != null && existingRight.gameObject.activeSelf)
                existingRight.gameObject.SetActive(false);
            return;
        }

        var srcFilter = mapBg.GetComponent<MeshFilter>();
        var srcRenderer = mapBg.GetComponent<MeshRenderer>();
        if (srcFilter == null || srcRenderer == null || srcFilter.sharedMesh == null)
            return;

        Mesh srcMesh = srcFilter.sharedMesh;
        Bounds localBounds = srcMesh.bounds;
        Vector3 srcPos = mapBg.localPosition;
        Quaternion srcRot = mapBg.localRotation;
        Vector3 srcScale = mapBg.localScale;

        float minLocalX = srcScale.x >= 0f ? localBounds.min.x : localBounds.max.x;
        float maxLocalX = srcScale.x >= 0f ? localBounds.max.x : localBounds.min.x;

        // Mirror around the exact left/right local edges so textures & terrain contours meet C0-continuously,
        // overlapping slightly inward and sitting +0.02 behind MapBG in Z so original MapBG always wins at the seam.
        Vector3 leftLocalPos = srcPos + srcRot * new Vector3(2f * srcScale.x * minLocalX + SeamOverlap, 0f, DepthOffset);
        Vector3 rightLocalPos = srcPos + srcRot * new Vector3(2f * srcScale.x * maxLocalX - SeamOverlap, 0f, DepthOffset);
        Vector3 mirroredScale = new Vector3(-srcScale.x, srcScale.y, srcScale.z);

        MeshRenderer leftMr = CreateOrUpdateFlank(parent, existingLeft, LeftFlankName, srcFilter, srcRenderer, leftLocalPos, srcRot, mirroredScale);
        MeshRenderer rightMr = CreateOrUpdateFlank(parent, existingRight, RightFlankName, srcFilter, srcRenderer, rightLocalPos, srcRot, mirroredScale);

        if (PluginConfig.VerboseLogging.Value && (existingLeft == null || existingRight == null))
        {
            Bounds sb = srcRenderer.bounds;
            Bounds lb = leftMr.bounds;
            Bounds rb = rightMr.bounds;
            string shaderName = srcRenderer.sharedMaterial?.shader?.name ?? "<null>";
            Plugin.Log.LogInfo(
                $"[BirdView] Created mirrored MapBG flanks ({trigger}, shader='{shaderName}', verts={srcMesh.vertexCount}, readable={srcMesh.isReadable}): " +
                $"Left x=[{lb.min.x:F1}..{lb.max.x:F1}], Center x=[{sb.min.x:F1}..{sb.max.x:F1}], Right x=[{rb.min.x:F1}..{rb.max.x:F1}]");
        }
    }

    private static MeshRenderer CreateOrUpdateFlank(
        Transform parent,
        Transform existing,
        string name,
        MeshFilter srcFilter,
        MeshRenderer srcRenderer,
        Vector3 localPos,
        Quaternion localRot,
        Vector3 localScale)
    {
        GameObject go;
        MeshFilter mf;
        MeshRenderer mr;

        if (existing == null)
        {
            go = new GameObject(name);
            go.layer = srcRenderer.gameObject.layer;
            go.transform.SetParent(parent, false);
            mf = go.AddComponent<MeshFilter>();
            mr = go.AddComponent<MeshRenderer>();
        }
        else
        {
            go = existing.gameObject;
            mf = go.GetComponent<MeshFilter>() ?? go.AddComponent<MeshFilter>();
            mr = go.GetComponent<MeshRenderer>() ?? go.AddComponent<MeshRenderer>();
        }

        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = localScale;

        mf.sharedMesh = srcFilter.sharedMesh;
        mr.sharedMaterials = srcRenderer.sharedMaterials;
        mr.sortingLayerID = srcRenderer.sortingLayerID;
        mr.sortingOrder = srcRenderer.sortingOrder;
        mr.shadowCastingMode = srcRenderer.shadowCastingMode;
        mr.receiveShadows = srcRenderer.receiveShadows;
        mr.lightProbeUsage = srcRenderer.lightProbeUsage;
        mr.reflectionProbeUsage = srcRenderer.reflectionProbeUsage;
        mr.renderingLayerMask = srcRenderer.renderingLayerMask;

        if (!go.activeSelf)
            go.SetActive(true);

        return mr;
    }
}
