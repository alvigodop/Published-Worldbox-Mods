using System;
using System.Reflection;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Read-only adapter for the installed policy owner. No save, trait or mod-setting writes.
    public sealed class NativeObservation
    {
        private const string PolicyKey = "vd_pol_construction";
        private readonly MethodInfo readPolicy;

        public NativeObservation(Assembly diplomacy)
        {
            var policies = diplomacy?.GetType("DiplomacyOverhaul.Policies", false);
            readPolicy = policies?.GetMethod("Value", BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(Kingdom), typeof(string) }, null);
            if (readPolicy == null || readPolicy.ReturnType != typeof(int))
                throw new InvalidOperationException("Exact Parliament construction policy reader unavailable");
        }

        internal bool TryReadEnactedPolicy(City city, out int option)
        {
            option = -1;
            if (city == null || !city.isAlive() || city.kingdom == null || !city.kingdom.isAlive())
                return false;
            try
            {
                option = (int)readPolicy.Invoke(null, new object[] { city.kingdom, PolicyKey });
                return option >= 0 && option <= 5;
            }
            catch (TargetInvocationException) { return false; }
        }

        public Provider Observe(City city) =>
            TryReadEnactedPolicy(city, out int option) ? Ownership.RequestedBuilder(option) : Provider.None;

        // Bind both methods as a unit. Resolve only; no patches are registered by this build.
        // The callback arguments are confirmed to be native City; no mod assets are copied.
        public static MethodInfo[] InspectConstructionEntrypoints(Assembly frontiers, Assembly walls)
        {
            if (frontiers == null || walls == null || ReferenceEquals(frontiers, walls))
                throw new ArgumentException("Two distinct exact mod assemblies are required");
            var f = frontiers.GetType("Frontiers.Walls", false);
            var s = walls.GetType("HelloWorld.WallBuilder", false);
            MethodInfo a = f == null ? null : AccessTools.DeclaredMethod(f, "Visit", new[] { typeof(City) });
            MethodInfo b = s == null ? null : AccessTools.DeclaredMethod(s, "PostfixInner", new[] { typeof(City) });
            if (a == null || b == null || !a.IsStatic || !b.IsStatic ||
                a.ReturnType != typeof(void) || b.ReturnType != typeof(void))
                throw new InvalidOperationException("Construction entrypoint signature drift");
            return new[] { a, b };
        }
    }
}
