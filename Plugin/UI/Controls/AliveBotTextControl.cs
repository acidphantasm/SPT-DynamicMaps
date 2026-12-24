using System;
using Comfort.Common;
using DynamicMaps.Config;
using DynamicMaps.Utils;
using EFT;
using UnityEngine;

namespace DynamicMaps.UI.Controls
{
    public class AliveBotTextControl : AbstractTextControl
    {
        public AliveBotTextControl(IntPtr pointer) : base(pointer)
        {
        }

        public static AliveBotTextControl Create(GameObject parent, float fontSize)
        {
            var text = Create<AliveBotTextControl>(parent, "AliveBotTextControl", fontSize);
            return text;
        }

        private void Update()
        {
            if (!Settings.ShowAliveBotCount.Value)
            {
                Text.text = string.Empty;
                return;
            }

            var gameWorld = Singleton<GameWorld>.Instance;
            if (gameWorld == null)
            {
                Text.text = string.Empty;
                return;
            }

            int scavs = 0, bosses = 0, pmcs = 0, nonVanilla = 0;

            foreach (var player in gameWorld.AllAlivePlayersList)
            {
                if (player.IsYourPlayer || player.IsHeadlessClient() || player.IsBtrShooter())
                {
                    continue;
                }

                // порядок как в OtherPlayersMarkerProvider, чтобы счётчики совпадали с маркерами
                if (player.IsGroupedWithMainPlayer())
                {
                    continue; // союзников не считаем как "ботов"
                }
                else if (player.IsNonVanillaBot())
                {
                    nonVanilla++;
                }
                else if (player.IsTrackedBoss())
                {
                    bosses++;
                }
                else if (player.IsPmc())
                {
                    pmcs++;
                }
                else if (player.IsScav())
                {
                    scavs++;
                }
            }

            var total = scavs + bosses + pmcs + nonVanilla;
            Text.text = $"Alive bots: {total} (Scav: {scavs}, Boss: {bosses}, PMC: {pmcs}, NV: {nonVanilla})";
        }
    }
}