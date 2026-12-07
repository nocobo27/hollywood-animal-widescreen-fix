using System;
using HarmonyLib;
using UnityEngine;

namespace HollywoodAnimalWidescreenFix.Patches;

[HarmonyPatch(typeof(global::Map.Map))]
internal static class CameraBoundsPatches
{
    [HarmonyPatch("GetCameraOutOfBoundsOffset", new Type[0])]
    [HarmonyPrefix]
    private static bool GetCameraOutOfBoundsOffset_Prefix(global::Map.Map __instance, ref Vector2 __result)
    {
        if (!PluginConfig.FixCameraBoundsOscillation.Value)
            return true;

        Vector2 topRight = __instance.ViewportToWorldPoint(new Vector3(1f, 1f, 0f));
        Vector2 topLeft = __instance.ViewportToWorldPoint(new Vector3(0f, 1f, 0f));
        Vector2 bottomRight = __instance.ViewportToWorldPoint(new Vector3(1f, 0f, 0f));
        Rect bounds = __instance.cameraBounds;

        Vector2 offset = Vector2.zero;

        bool overLeft = bounds.xMin > topLeft.x;
        bool overRight = bounds.xMax < topRight.x;
        if (overLeft && overRight)
        {
            // Frustum is wider than cameraBounds: center smoothly in one step instead of oscillating by 2x error
            offset.x = ((bounds.xMin + bounds.xMax) - (topLeft.x + topRight.x)) * 0.5f;
        }
        else if (overLeft)
        {
            offset.x = bounds.xMin - topLeft.x;
        }
        else if (overRight)
        {
            offset.x = bounds.xMax - topRight.x;
        }

        bool overBottom = bounds.yMin > bottomRight.y;
        bool overTop = bounds.yMax < topRight.y;
        if (overBottom && overTop)
        {
            offset.y = ((bounds.yMin + bounds.yMax) - (bottomRight.y + topRight.y)) * 0.5f;
        }
        else if (overBottom)
        {
            offset.y = bounds.yMin - bottomRight.y;
        }
        else if (overTop)
        {
            offset.y = bounds.yMax - topRight.y;
        }

        __result = offset;
        return false;
    }
}
