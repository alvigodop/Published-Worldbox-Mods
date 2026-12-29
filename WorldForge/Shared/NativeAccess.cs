using System;
using System.Collections.Generic;
using HarmonyLib;

namespace WorldBoxMods.Shared
{
    /// <summary>
    /// Shared build-719 native access helpers used by WorldForge and OceanBox c13r1.
    /// </summary>
    public static class NativeAccess
    {
        private static readonly AccessTools.FieldRef<City, Kingdom> KingdomRef =
            AccessTools.FieldRefAccess<City, Kingdom>("kingdom");
        private static readonly AccessTools.FieldRef<City, List<TileZone>> ZonesRef =
            AccessTools.FieldRefAccess<City, List<TileZone>>("zones");
        private static readonly Action<Actor, WorldTile> SetCurrentTileDelegate =
            Bind<Action<Actor, WorldTile>>(typeof(Actor), "setCurrentTile", new[] { typeof(WorldTile) });
        private static readonly Action<BaseSimObject, float, bool, AttackType, BaseSimObject, bool, bool, bool> GetHitDelegate =
            Bind<Action<BaseSimObject, float, bool, AttackType, BaseSimObject, bool, bool, bool>>(
                typeof(BaseSimObject), "getHit",
                new[] { typeof(float), typeof(bool), typeof(AttackType), typeof(BaseSimObject), typeof(bool), typeof(bool), typeof(bool) });
        private static readonly Func<WorldTile, bool> IsOceanAroundDelegate =
            Bind<Func<WorldTile, bool>>(typeof(WorldTile), "IsOceanAround", Type.EmptyTypes);

        internal static T Bind<T>(Type owner, string name, Type[] signature) where T : Delegate
        {
            var method = AccessTools.DeclaredMethod(owner, name, signature) ?? AccessTools.Method(owner, name, signature);
            return method == null ? null : AccessTools.MethodDelegate<T>(method);
        }

        public static Kingdom CityKingdom(City city) => city == null ? null : KingdomRef(city);
        public static List<TileZone> CityZones(City city) => city == null ? null : ZonesRef(city);

        public static void SetCurrentTile(Actor actor, WorldTile tile)
        {
            if (actor == null || tile == null) return;
            SetCurrentTileDelegate(actor, tile);
        }

        public static void GetHit(BaseSimObject actor, float energy, bool a, AttackType type,
            BaseSimObject source, bool b, bool c, bool d)
        {
            if (actor == null) return;
            GetHitDelegate(actor, energy, a, type, source, b, c, d);
        }

        public static bool IsOceanAround(WorldTile tile)
        {
            return tile != null && IsOceanAroundDelegate(tile);
        }

        public static void ValidateOceanBindings()
        {
            if (KingdomRef == null || ZonesRef == null || SetCurrentTileDelegate == null ||
                GetHitDelegate == null || IsOceanAroundDelegate == null)
                throw new InvalidOperationException("WorldBox build-719 native maritime bindings are incomplete.");
        }
    }
}
