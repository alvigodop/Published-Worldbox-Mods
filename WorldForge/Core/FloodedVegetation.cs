using System;
using HarmonyLib;

namespace WorldForge.Core
{
    internal static class FloodedVegetation
    {
        private static readonly AccessTools.FieldRef<Building, BuildingAsset> Asset =
            AccessTools.FieldRefAccess<Building, BuildingAsset>("asset");
        private static readonly Action<Building> BeginRemoval = AccessTools.MethodDelegate<Action<Building>>(
            AccessTools.DeclaredMethod(typeof(Building), "startRemove"));
        private static readonly Action<Building> FinalizeRemoval = AccessTools.MethodDelegate<Action<Building>>(
            AccessTools.DeclaredMethod(typeof(Building), "removeBuildingFinal"));

        internal static bool CanRemove(Building building)
        {
            BuildingAsset asset = Asset(building);
            return asset != null && asset.is_vegetation && !asset.city_building &&
                !asset.can_be_placed_on_liquid && !building.isOnRemove();
        }

        internal static void Remove(Building building)
        {
            // Finish the same native removal sequence before a paused world can be saved.
            BeginRemoval(building);
            FinalizeRemoval(building);
        }
    }
}
