using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace AirportMicFix
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log { get; private set; }
        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            ModConfig.Init(Config);

            _harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            _harmony.PatchAll();

            var controller = new GameObject("AirportMicFix_Controller");
            DontDestroyOnLoad(controller);
            controller.hideFlags = HideFlags.HideAndDontSave;
            controller.AddComponent<MicFilterManager>();
            controller.AddComponent<MicFilterUI>();

            Log.LogInfo($"{MyPluginInfo.PLUGIN_NAME} v{MyPluginInfo.PLUGIN_VERSION} loaded! Press {ModConfig.ToggleMenuKey.Value} in-game to open the Mic Filter menu.");
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }
    }
}
