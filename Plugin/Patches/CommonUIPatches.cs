using System.Reflection;
using SPTushonka.Reflection.Patching;
using EFT.UI;
using HarmonyLib;

namespace DynamicMaps.Patches
{
    internal class CommonUIAwakePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(CommonUI), nameof(CommonUI.Awake));
        }

        [PatchPostfix]
        public static void PatchPostfix(CommonUI __instance)
        {
            var mapScreen = __instance.InventoryScreen._mapScreen;
            
            Plugin.Instance.TryAttachToMapScreen(mapScreen);
        }
    }
}
