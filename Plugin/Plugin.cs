using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using DynamicMaps.Config;
using DynamicMaps.Patches;
using DynamicMaps.UI;
using DynamicMaps.UI.Components;
using DynamicMaps.UI.Controls;
using DynamicMaps.Utils;
using EFT.UI;
using EFT.UI.Map;
using Il2CppInterop.Runtime.Injection;
using System;
using System.Reflection;

namespace DynamicMaps
{
    [BepInPlugin("com.mpstark.dynamicmaps", "DynamicMaps", BuildInfo.Version)]
    [BepInDependency("com.sptushonka.custom")]
    [BepInDependency("com.SamSWAT.HeliCrash.ArysReloaded", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.fika.core", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.fika.headless", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.terkoiz.freecam", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInIncompatibility("com.blackhawk.dynamicmapsextended")]
    public class Plugin : BasePlugin
    {
        public const int TarkovVersion = 48982;
        public static Plugin Instance;
        public new static ManualLogSource Log
        {
            get => ((BasePlugin)Instance).Log;
        }
        public static readonly string Path = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);

        public ModdedMapScreen Map;

        public override void Load()
        {
            if (!VersionChecker.CheckEftVersion(base.Log, Config))
            {
                throw new Exception("Invalid EFT Version");
            }

            Instance = this;

            ExternalModSupport.ModDetection.CheckforMods();

            Settings.Init(Config);
            Config.SettingChanged += (x, y) => Map?.ReadConfig();
            
            ClassInjector.RegisterTypeInIl2Cpp<ModdedMapScreen>();
            ClassInjector.RegisterTypeInIl2Cpp<AbstractTextControl>();
            ClassInjector.RegisterTypeInIl2Cpp<PlayerPositionText>();
            ClassInjector.RegisterTypeInIl2Cpp<CursorPositionText>();
            ClassInjector.RegisterTypeInIl2Cpp<LevelSelectSlider>();
            ClassInjector.RegisterTypeInIl2Cpp<MapSelectDropdown>();
            ClassInjector.RegisterTypeInIl2Cpp<MapMarker>();
            ClassInjector.RegisterTypeInIl2Cpp<TransformMapMarker>();
            ClassInjector.RegisterTypeInIl2Cpp<PlayerMapMarker>();
            ClassInjector.RegisterTypeInIl2Cpp<MapLayer>();
            ClassInjector.RegisterTypeInIl2Cpp<SvgMeshGraphic>();
            ClassInjector.RegisterTypeInIl2Cpp<MapLabel>();
            ClassInjector.RegisterTypeInIl2Cpp<MapPeekComponent>();
            ClassInjector.RegisterTypeInIl2Cpp<MapView>();
            ClassInjector.RegisterTypeInIl2Cpp<MapScrollRect>();
            ClassInjector.RegisterTypeInIl2Cpp<CircleMaskImage>();
            ClassInjector.RegisterTypeInIl2Cpp<CircleMapOutline>();
            ClassInjector.RegisterTypeInIl2Cpp<MiniMapPositionInputNode>();
            ClassInjector.RegisterTypeInIl2Cpp<PlayerDotSpawner>();
            ClassInjector.RegisterTypeInIl2Cpp<AliveBotTextControl>();

            new BattleUIScreenShowPatch().Enable();
            new CommonUIAwakePatch().Enable();
            new MapScreenShowPatch().Enable();
            new MapScreenClosePatch().Enable();
            new GameStartedPatch().Enable();
            new GameWorldOnDestroyPatch().Enable();
            new GameWorldUnregisterPlayerPatch().Enable();
            new LootItemInitPatch().Enable();
            new GameWorldDestroyLootPatch().Enable();
            new AirdropBoxOnBoxLandPatch().Enable();
            new PlayerOnDeadPatch().Enable();
            new PlayerInventoryThrowItemPatch().Enable();
            new ShowViewButtonPatch().Enable();
            new MenuLoadPatch().Enable();
        }

        internal void TryAttachToMapScreen(MapScreen mapScreen)
        {
            if (Map != null || mapScreen == null) return;
            
            Log.LogInfo("Trying to attach to MapScreen");

            Map = ModdedMapScreen.Create(Singleton<CommonUI>.Instance.gameObject);
            Map.transform.SetParent(mapScreen.transform);
        }

        internal void TryAttachToRaidCanvas()
        {
            if (!GameUtils.HasActiveRaidDetails())
            {
                GameUtils.SetRaidDetails();
            }
            
            if (Map == null || !GameUtils.HasActiveRaidDetails())
            {
                return;
            }
            
            Map.TryAddPeekComponent();
        }
    }
}
