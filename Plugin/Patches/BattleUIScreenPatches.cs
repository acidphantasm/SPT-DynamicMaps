using System.Reflection;
using DynamicMaps.Utils;
using SPTushonka.Reflection.Patching;
using EFT.UI;
using HarmonyLib;

namespace DynamicMaps.Patches
{
    internal class BattleUIScreenShowPatch : ModulePatch
    {
        public static bool IsAttached = false;
        
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(EftBattleUIScreen.RaidBattleUIScreenController),
                nameof(EftBattleUIScreen.RaidBattleUIScreenController.ShowAction));
        }

        [PatchPostfix]
        public static void PatchPostfix()
        {
            IsAttached = GameUtils.ShouldShowMapInRaid();
            if (!IsAttached) 
                return;
            
            Plugin.Instance.TryAttachToRaidCanvas();
        }
    }
}
