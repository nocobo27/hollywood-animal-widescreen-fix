using System;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using HollywoodAnimalWidescreenFix.Diagnostics;
using UnityEngine;

namespace HollywoodAnimalWidescreenFix;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginGuid = "com.widescreenfix.hollywoodanimal";
    public const string PluginName = "Hollywood Animal Widescreen Fix";
    public const string PluginVersion = "0.5.0";

    internal static ManualLogSource Log { get; private set; }
    private static GameObject _runnerObject;
    private Harmony _harmony;

    private void Awake()
    {
        Log = Logger;
        PluginConfig.Bind(Config);

        _harmony = new Harmony(PluginGuid);
        ApplyAllPatchesIsolated();

        if (_runnerObject == null)
        {
            _runnerObject = new GameObject("HollywoodAnimalWidescreenFix_Runner");
            _runnerObject.hideFlags = HideFlags.HideAndDontSave;
            _runnerObject.AddComponent<WidescreenRunner>();
        }
    }

    private void ApplyAllPatchesIsolated()
    {
        var patchTypes = typeof(Plugin).Assembly.GetTypes()
            .Where(t => t.GetCustomAttributes(typeof(HarmonyPatch), inherit: false).Length > 0);

        int failedClasses = 0;
        foreach (var type in patchTypes)
        {
            try
            {
                _harmony.CreateClassProcessor(type).Patch();
            }
            catch (Exception ex)
            {
                failedClasses++;
                Log.LogError($"Failed to apply Harmony patch class '{type.FullName}': {ex}");
            }
        }

        int patchCount = 0;
        foreach (var method in _harmony.GetPatchedMethods())
        {
            patchCount++;
            if (PluginConfig.VerboseLogging.Value)
            {
                Log.LogInfo($"  Patched: {method.DeclaringType?.FullName}.{method.Name}");
            }
        }

        Log.LogInfo(
            $"{PluginName} v{PluginVersion} loaded! Applied {patchCount} Harmony patches" +
            (failedClasses > 0 ? $" ({failedClasses} patch class(es) failed — see errors above)." : "."));
    }

    private void OnDestroy()
    {
        // With BepInEx.cfg HideManagerGameObject = false, Unity destroys BepInEx_Manager during
        // initial scene load (UnloadTime). Keep Harmony patches and the HideAndDontSave runner active.
        if (PluginConfig.VerboseLogging.Value)
        {
            Log?.LogInfo("[Lifecycle] Plugin host GameObject destroyed by Unity scene load; keeping Harmony patches and runner active.");
        }
    }
}

internal sealed class WidescreenRunner : MonoBehaviour
{
    private bool _inputErrorLogged;

    private void Start()
    {
        if (PluginConfig.VerboseLogging.Value)
        {
            Plugin.Log?.LogInfo($"[Runner] Active (press {PluginConfig.DumpHotkey.Value} anytime to dump diagnostics).");
        }
    }

    private void LateUpdate()
    {
        Patches.CameraAspectPatches.CheckAndSyncIfNeeded();
    }

    private void Update()
    {
        if (!PluginConfig.EnableDiagnostics.Value)
            return;

        try
        {
            if (Input.GetKeyDown(PluginConfig.DumpHotkey.Value))
            {
                RuntimeInspector.DumpState($"Hotkey {PluginConfig.DumpHotkey.Value}");
            }
        }
        catch (Exception ex)
        {
            if (!_inputErrorLogged)
            {
                _inputErrorLogged = true;
                Plugin.Log.LogWarning($"[Diagnostics] Hotkey input check failed: {ex.Message}");
            }
        }
    }
}
