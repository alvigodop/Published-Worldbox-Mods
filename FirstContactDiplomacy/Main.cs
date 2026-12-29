using System;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using NeoModLoader.api;

namespace DivineDynasties.FirstContact
{
    public sealed partial class Main : BasicMod<Main>
    {
        const string Owner = "driftai.worldbox.first-contact";
        static readonly Guid NativeModule = new Guid("3aa7d3da-1573-446f-8db1-3cd80acc5c24");
        static AccessTools.FieldRef<Actor, Boat> insideBoat;
        [ThreadStatic] static Kingdom choosingFor;

        protected override void OnModLoad()
        {
            if (typeof(Actor).Module.ModuleVersionId != NativeModule)
                throw new InvalidOperationException("First Contact requires the qualified Windows WorldBox build 719 module.");

            MethodInfo step = AccessTools.Method(typeof(Actor), "setCurrentTile", new[] { typeof(WorldTile) });
            MethodInfo target = AccessTools.Method(typeof(DiplomacyHelpers), "getWarTarget", new[] { typeof(Kingdom) });
            MethodInfo allianceTarget = AccessTools.Method(typeof(DiplomacyHelpers), "getAllianceTarget", new[] { typeof(Kingdom) });
            MethodInfo candidates = AccessTools.Method(typeof(WarManager), "getNeutralKingdoms",
                new[] { typeof(Kingdom), typeof(bool), typeof(bool) });
            MethodInfo landing = AccessTools.Method(typeof(Actor), "disembarkTo", new[] { typeof(Boat), typeof(WorldTile) });
            if (step == null || target == null || allianceTarget == null || candidates == null || landing == null ||
                !target.IsStatic || !allianceTarget.IsStatic || target.ReturnType != typeof(Kingdom) || allianceTarget.ReturnType != typeof(Kingdom))
                throw new InvalidOperationException("First Contact requires the qualified movement and war target methods.");

            insideBoat = AccessTools.FieldRefAccess<Actor, Boat>("inside_boat");
            var harmony = new Harmony(Owner);
            try
            {
                harmony.Patch(step, prefix: Hook(nameof(BeforeMovement)), postfix: Hook(nameof(ObserveArrival)));
                var begin = Hook(nameof(BeginChoosing));
                begin.priority = Priority.First;
                begin.before = new[] { "lapis0x0.diplomacy_overhaul" };
                harmony.Patch(landing, prefix: Hook(nameof(BeforeLanding)), postfix: Hook(nameof(ObserveLanding)));
                var end = Hook(nameof(FilterChosenTarget));
                end.priority = Priority.Last;
                end.after = new[] { "lapis0x0.diplomacy_overhaul" };
                harmony.Patch(target, prefix: begin, postfix: end, finalizer: Hook(nameof(EndChoosing)));
                harmony.Patch(allianceTarget, prefix: begin, postfix: end, finalizer: Hook(nameof(EndChoosing)));
                harmony.Patch(candidates, postfix: Hook(nameof(FilterWarCandidates)));
                InstallDiplomacyBoundaries(harmony);
            }
            catch
            {
                harmony.UnpatchSelf();
                throw;
            }
            // An observation hook may never change gameplay readiness checks.
            var chronicleHarmony = new Harmony(Owner + ".voyage-chronicle");
            try { VoyageChronicle.Install(chronicleHarmony); }
            catch (Exception error)
            {
                chronicleHarmony.UnpatchSelf();
                LogInfo("Optional voyage chronicle unavailable: " + error.GetType().Name);
            }
            var geopoliticsHarmony = new Harmony(Owner + ".strategic-diplomacy");
            try { StrategicDiplomacyHooks.Install(geopoliticsHarmony); }
            catch (Exception error)
            {
                geopoliticsHarmony.UnpatchSelf();
                LogInfo("Optional strategic diplomacy unavailable: " + error.GetType().Name);
            }
        }

        static HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(Main), name);

        static bool Civilization(Kingdom kingdom) => kingdom != null && kingdom.data != null &&
            kingdom.isAlive() && kingdom.isCiv();

        // Old dd.first_contact.* entries may come from passing territorial borders.
        // Do not turn them, alliance membership or war records into physical evidence.
        static string ContactKey(Kingdom kingdom) => "dd.first_contact.physical.v1." +
            kingdom.getID().ToString(CultureInfo.InvariantCulture);

        static bool ReadContact(Kingdom first, Kingdom second)
        {
            first.data.get(ContactKey(second), out bool value, false);
            return value;
        }

        static bool ActiveWorld() => World.world != null && Config.game_loaded && !SmoothLoader.isLoading();

        public static string Knowledge(Kingdom first, Kingdom second)
        {
            if (!ActiveWorld() || !Civilization(first) || !Civilization(second) || first == second)
                return "unknown";
            return StrictContactPolicy.Known(ReadContact(first, second), ReadContact(second, first))
                ? "encounter" : "unknown";
        }

        public static bool Knows(Kingdom first, Kingdom second) => Knowledge(first, second) != "unknown";

        static void BeforeMovement(Actor __instance, out WorldTile __state) =>
            __state = __instance.current_tile;

        static void ObserveArrival(Actor __instance, WorldTile __0, WorldTile __state, bool __runOriginal)
        {
            var arrived = __instance.current_tile;
            if (__runOriginal && arrived == __0 && arrived != __state)
                VoyageChronicle.ShipMoved(__instance, arrived);
            if (!__runOriginal || arrived != __0 || __state == null || arrived == __state ||
                !Dry(arrived) || !StrictContactPolicy.Adjacent(__state.x, __state.y, arrived.x, arrived.y))
                return;
            RecordArrival(__instance, arrived);
        }

        static void BeforeLanding(Actor __instance, Boat __0, out bool __state) =>
            __state = __0 != null && insideBoat(__instance) == __0;

        static void ObserveLanding(Actor __instance, Boat __0, WorldTile __1, bool __state, bool __runOriginal)
        {
            if (__state && __runOriginal && __instance.current_tile == __1 && Dry(__1))
            {
                VoyageChronicle.Landed(__instance, __0, __1);
                RecordArrival(__instance, __1);
            }
        }

        static bool Dry(WorldTile tile) => tile != null && tile.Type != null && !tile.Type.liquid;
        static bool Citizen(Actor actor,WorldTile tile) => actor != null && actor.isAlive() &&
            actor.asset != null && !actor.asset.is_boat && !actor.isInsideSomething() &&
            actor.current_tile == tile && Civilization(actor.kingdom);

        static void RecordArrival(Actor actor, WorldTile arrived)
        {
            if (!ActiveWorld() || !Dry(arrived) || !Citizen(actor, arrived))
                return;
            var visitor = actor.kingdom;
            // Check the same tile and at most two connected dry cardinal steps.
            // Do not use admitted fixture landmasses or scan the whole population.
            void Check(WorldTile tile)
            {
                if (!tile.hasUnits()) return;
                tile.doUnits((Action<Actor>)(peer =>
                {
                    if (!Citizen(peer,tile) || peer.kingdom == visitor) return;
                    var host=peer.kingdom;
                    if (StrictContactPolicy.Known(ReadContact(visitor,host),ReadContact(host,visitor))) return;
                    visitor.data.set(ContactKey(host),true);
                    host.data.set(ContactKey(visitor),true);
                    VoyageChronicle.Contact(actor,arrived,host);
                }));
            }
            Check(arrived);
            if(arrived.neighbours==null) return;
            foreach(var adjacent in arrived.neighbours)
            {
                if(!Dry(adjacent) || !StrictContactPolicy.Adjacent(arrived.x,arrived.y,adjacent.x,adjacent.y)) continue;
                Check(adjacent);
                if(adjacent.neighbours==null) continue;
                foreach(var next in adjacent.neighbours)
                    if(Dry(next) && next!=arrived && StrictContactPolicy.Adjacent(adjacent.x,adjacent.y,next.x,next.y))
                        Check(next);
            }
        }

        static void FilterChosenTarget(Kingdom __0, ref Kingdom __result)
        {
            if(ActiveWorld() && Civilization(__0) && Civilization(__result) && __result!=__0 &&
               !Knows(__0,__result)) __result=null;
        }

        static void BeginChoosing(Kingdom __0, out Kingdom __state)
        {
            __state = choosingFor;
            choosingFor = __0;
        }

        static void EndChoosing(Kingdom __state) => choosingFor = __state;

        static void FilterWarCandidates(Kingdom __0, ListPool<Kingdom> __result)
        {
            if (!ActiveWorld() || !Civilization(__0) || choosingFor != __0 || __result == null)
                return;
            for (int i = __result.Count - 1; i >= 0; i--)
                if (Civilization(__result[i]) && __result[i] != __0 && !Knows(__0, __result[i])) __result.RemoveAt(i);
        }
    }
}
