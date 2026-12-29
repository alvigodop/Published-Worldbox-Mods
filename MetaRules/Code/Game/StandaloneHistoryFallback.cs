using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
#if !STANDALONE_HISTORY_TESTS
using HarmonyLib;
#endif

namespace MetaRules.Game
{
    /// <summary>
    /// Bounded per-world historical membership store used by MetaRules ONLY when
    /// no external compatible archive (e.g. Living Lineage with DeadRecords) is
    /// loaded. Prevents competing history stores while keeping At Death and
    /// Former (session) functional for standalone MIT installs.
    /// </summary>
    internal sealed class StandaloneHistoryStore
    {
        internal const int MaxRows = 16000;
        internal const int MaxDepartures = 4096;

        internal sealed class DeathRecord
        {
            internal long Id;
            internal string Name;
            internal int Age;
            internal int Year;
            internal ArchiveRank.Kind Rank;
            internal Dictionary<string, long> MetaIds;
        }

        internal sealed class CityTransferRecord
        {
            internal long Sequence;
            internal long ActorId;
            internal long FromCityId;
            internal long ToCityId;
            internal WeakReference<object> ActorRef;
            internal WeakReference<object> ActorDataRef;
            internal WeakReference<object> FromCityRef;
            internal WeakReference<object> FromCityDataRef;
            internal WeakReference<object> ToCityRef;
            internal WeakReference<object> ToCityDataRef;
        }

        private readonly object _sync = new object();
        private object _epoch;
        private readonly Dictionary<long, DeathRecord> _deaths = new Dictionary<long, DeathRecord>();
        private readonly Queue<long> _deathOrder = new Queue<long>();
        private bool _deathsTruncated;

        private readonly CityTransferRecord[] _transfers = new CityTransferRecord[MaxDepartures];
        private long _transferSeq;

        internal object Epoch
        {
            get { lock (_sync) return _epoch; }
        }

        internal int DeathCount
        {
            get { lock (_sync) return _deaths.Count; }
        }

        internal int TransferCount
        {
            get { lock (_sync) return (int)Math.Min(_transferSeq, MaxDepartures); }
        }

        internal void EnsureEpoch(object epoch)
        {
            lock (_sync)
            {
                if (ReferenceEquals(_epoch, epoch)) return;
                ResetLocked(epoch);
            }
        }

        internal void Reset(object nextEpoch = null)
        {
            lock (_sync) ResetLocked(nextEpoch);
        }

        private void ResetLocked(object nextEpoch)
        {
            _epoch = nextEpoch;
            _deaths.Clear();
            _deathOrder.Clear();
            _deathsTruncated = false;
            Array.Clear(_transfers, 0, _transfers.Length);
            _transferSeq = 0;
        }

        internal bool RecordDeath(object epoch, long id, string name, int age, int year,
            ArchiveRank.Kind rank, Dictionary<string, long> metaIds)
        {
            if (epoch == null || id <= 0 || metaIds == null || metaIds.Count == 0) return false;
            lock (_sync)
            {
                if (!ReferenceEquals(_epoch, epoch)) ResetLocked(epoch);
                if (_deaths.ContainsKey(id)) return false;
                if (_deaths.Count >= MaxRows)
                {
                    _deathsTruncated = true;
                    long oldest = _deathOrder.Dequeue();
                    _deaths.Remove(oldest);
                }
                _deaths[id] = new DeathRecord
                {
                    Id = id,
                    Name = SanitizeName(name),
                    Age = age,
                    Year = year,
                    Rank = rank,
                    MetaIds = new Dictionary<string, long>(metaIds, StringComparer.Ordinal),
                };
                _deathOrder.Enqueue(id);
                return true;
            }
        }

        internal List<DeathRecord> QueryDeaths(object epoch, string kind, long groupId,
            Func<long, bool> isLiving, out bool partial)
        {
            partial = false;
            if (epoch == null || string.IsNullOrEmpty(kind) || groupId <= 0) return null;
            lock (_sync)
            {
                if (!ReferenceEquals(_epoch, epoch)) return new List<DeathRecord>();
                partial = _deathsTruncated;
                var list = new List<DeathRecord>();
                foreach (var rec in _deaths.Values)
                {
                    long recordedId;
                    if (!rec.MetaIds.TryGetValue(kind, out recordedId) || recordedId != groupId) continue;
                    if (isLiving != null && isLiving(rec.Id)) continue;
                    list.Add(rec);
                }
                return list;
            }
        }

        internal bool RecordCityTransfer(object epoch, long actorId, object actor, object actorData,
            long fromCityId, object fromCity, object fromCityData,
            long toCityId, object toCity, object toCityData)
        {
            if (epoch == null || actorId <= 0 || fromCityId <= 0 || toCityId <= 0 || fromCityId == toCityId)
                return false;
            if (actor == null || actorData == null || fromCity == null || fromCityData == null ||
                toCity == null || toCityData == null || ReferenceEquals(fromCity, toCity))
                return false;
            lock (_sync)
            {
                if (!ReferenceEquals(_epoch, epoch)) ResetLocked(epoch);
                long seq = ++_transferSeq;
                _transfers[(int)((seq - 1) % MaxDepartures)] = new CityTransferRecord
                {
                    Sequence = seq,
                    ActorId = actorId,
                    FromCityId = fromCityId,
                    ToCityId = toCityId,
                    ActorRef = new WeakReference<object>(actor),
                    ActorDataRef = new WeakReference<object>(actorData),
                    FromCityRef = new WeakReference<object>(fromCity),
                    FromCityDataRef = new WeakReference<object>(fromCityData),
                    ToCityRef = new WeakReference<object>(toCity),
                    ToCityDataRef = new WeakReference<object>(toCityData),
                };
                return true;
            }
        }

        internal List<CityTransferRecord> QueryFormerCity(object epoch, long cityId, object cityObj, object cityData,
            int limit, Func<CityTransferRecord, bool> validator)
        {
            var result = new List<CityTransferRecord>();
            if (epoch == null || cityId <= 0 || cityObj == null || cityData == null || limit <= 0) return result;
            lock (_sync)
            {
                if (!ReferenceEquals(_epoch, epoch) || _transferSeq <= 0) return result;
                long oldest = Math.Max(1, _transferSeq - MaxDepartures + 1);
                var seen = new HashSet<long>();
                for (long seq = _transferSeq; seq >= oldest && result.Count < limit; seq--)
                {
                    var rec = _transfers[(int)((seq - 1) % MaxDepartures)];
                    if (rec == null || rec.Sequence != seq || rec.FromCityId != cityId) continue;
                    object prior, priorData;
                    if (!rec.FromCityRef.TryGetTarget(out prior) || !ReferenceEquals(prior, cityObj)) continue;
                    if (!rec.FromCityDataRef.TryGetTarget(out priorData) || !ReferenceEquals(priorData, cityData)) continue;
                    if (!seen.Add(rec.ActorId)) continue;
                    if (validator != null && !validator(rec)) continue;
                    result.Add(rec);
                }
                return result;
            }
        }

        internal static string SanitizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            if (name.Length > 120) name = name.Substring(0, 120);
            return new string(name.Select(c => char.IsControl(c) || c == '<' || c == '>' ? ' ' : c).ToArray()).Trim();
        }
    }

#if !STANDALONE_HISTORY_TESTS
    internal static class StandaloneHistoryFallback
    {
        internal static readonly StandaloneHistoryStore Store = new StandaloneHistoryStore();
        private static int _externalLineageState; // 0 = unknown, 1 = present, -1 = absent
        private static MethodInfo _dynasticRankLookup;
        private static bool _dynasticChecked;

        internal static bool HasExternalLineageArchive()
        {
            if (_externalLineageState != 0) return _externalLineageState > 0;
            try
            {
                var types = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("Lineage.LineageRegistry", false))
                    .Where(t => t != null).Take(2).ToArray();
                if (types.Length == 1)
                {
                    var registry = types[0];
                    var sync = registry.GetMethod("EnsureCurrentWorld", BindingFlags.Static | BindingFlags.Public,
                        null, Type.EmptyTypes, null);
                    var rows = registry.GetProperty("DeadRecords", BindingFlags.Static | BindingFlags.Public);
                    if (sync != null && sync.ReturnType == typeof(void) && rows != null &&
                        typeof(IDictionary).IsAssignableFrom(rows.PropertyType))
                    {
                        _externalLineageState = 1;
                        return true;
                    }
                }
            }
            catch { }
            _externalLineageState = -1;
            return false;
        }

        private static bool SameWorld(object epoch)
        {
            return epoch != null && Config.game_loaded && !SmoothLoader.isLoading() &&
                ReferenceEquals(epoch, World.world == null ? null : World.world.map_stats);
        }

        internal static void Reset()
        {
            Store.Reset(null);
        }

        internal static void CaptureDeath(Actor actor)
        {
            if (HasExternalLineageArchive()) return;
            var epoch = World.world == null ? null : World.world.map_stats;
            if (!SameWorld(epoch) || actor == null || !actor.isAlive() || actor.data == null) return;
            long id = actor.getID();
            if (id <= 0) return;

            var meta = new Dictionary<string, long>(8, StringComparer.Ordinal);
            AddMeta(meta, "Kingdom", actor.kingdom);
            AddMeta(meta, "City", actor.city);
            AddMeta(meta, "Clan", actor.clan);
            AddMeta(meta, "Culture", actor.culture);
            AddMeta(meta, "Religion", actor.religion);
            AddMeta(meta, "Language", actor.language);
            AddMeta(meta, "Family", actor.family);
            AddMeta(meta, "Subspecies", actor.subspecies);
            if (meta.Count == 0) return;

            ArchiveRank.Kind rank = ResolveRank(actor);
            int age = 0;
            int year = 0;
            try { age = actor.getAge(); } catch { age = -1; }
            try { year = Date.getCurrentYear(); } catch { year = -1; }
            string name = null;
            try { name = actor.getName(); } catch { }
            Store.RecordDeath(epoch, id, name, age, year, rank, meta);
        }

        private static void AddMeta(Dictionary<string, long> meta, string key, NanoObject obj)
        {
            if (obj == null) return;
            long id = obj.getID();
            if (id > 0) meta[key] = id;
        }

        private static ArchiveRank.Kind ResolveRank(Actor actor)
        {
            try
            {
                if (actor.isKing()) return ArchiveRank.Kind.King;
                if (actor.isCityLeader()) return ArchiveRank.Kind.Leader;
                if (actor.isArmyGroupLeader()) return ArchiveRank.Kind.Captain;
            }
            catch { }

            // Optional read-only reuse of existing MIT CivilianResponse leadership history.
            string role = QueryDynasticRole(actor.getID());
            if (role == "king") return ArchiveRank.Kind.King;
            if (role == "leader") return ArchiveRank.Kind.Leader;
            if (role == "captain") return ArchiveRank.Kind.Captain;
            return ArchiveRank.Kind.None;
        }

        private static string QueryDynasticRole(long actorId)
        {
            if (!_dynasticChecked)
            {
                _dynasticChecked = true;
                try
                {
                    var t = AccessTools.TypeByName("DivineDynasties.CivilianResponse.DynasticLeadership");
                    if (t != null)
                    {
                        var m = t.GetMethod("LatestRoleForActor", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                            null, new[] { typeof(long) }, null);
                        if (m != null && m.ReturnType == typeof(string)) _dynasticRankLookup = m;
                    }
                }
                catch { }
            }
            if (_dynasticRankLookup == null) return null;
            try { return _dynasticRankLookup.Invoke(null, new object[] { actorId }) as string; }
            catch { return null; }
        }

        internal static void CaptureCityTransfer(Actor actor, City nextCity)
        {
            var epoch = World.world == null ? null : World.world.map_stats;
            if (!SameWorld(epoch) || actor == null || !actor.isAlive() || actor.data == null) return;
            var prevCity = actor.city;
            if (prevCity == null || nextCity == null || ReferenceEquals(prevCity, nextCity)) return;
            if (prevCity.data == null || nextCity.data == null) return;
            long actorId = actor.getID();
            long fromId = prevCity.getID();
            long toId = nextCity.getID();
            Store.RecordCityTransfer(epoch, actorId, actor, actor.data,
                fromId, prevCity, prevCity.data, toId, nextCity, nextCity.data);
        }

        internal static LineageMemberCounts.Roster Read(MetaHandle target, bool includeRows)
        {
            if (HasExternalLineageArchive()) return null;
            var epoch = World.world == null ? null : World.world.map_stats;
            var group = target == null ? null : target.Target as NanoObject;
            if (!SameWorld(epoch) || World.world.units == null || group == null || target.Id <= 0 ||
                group.getID() != target.Id) return null;
            string kind = group.getMetaType().ToString();
            bool partial;
            var rows = Store.QueryDeaths(epoch, kind, target.Id, IsLiving, out partial);
            if (rows == null) return null;
            var roster = new LineageMemberCounts.Roster
            {
                Epoch = epoch,
                Group = group,
                GroupId = target.Id,
                Kind = kind,
                Count = rows.Count,
                Partial = partial,
                StandaloneFallback = true,
            };
            if (includeRows)
            {
                foreach (var rec in rows)
                {
                    roster.Entries.Add(new LineageMemberCounts.Entry
                    {
                        Id = rec.Id,
                        Name = rec.Name,
                        Age = rec.Age,
                        Year = rec.Year,
                        Rank = rec.Rank,
                    });
                }
            }
            return SameWorld(epoch) && ReferenceEquals(target.Target, group) && group.getID() == target.Id
                ? roster : null;
        }

        internal static Func<Actor>[] ReadFormerCityMembers(MapStats world, City city, int limit)
        {
            if (!SameWorld(world) || World.world.units == null || city == null || city.data == null) return null;
            long cityId = city.getID();
            if (cityId <= 0 || limit < 1) return null;
            var matches = Store.QueryFormerCity(world, cityId, city, city.data, limit,
                rec => ResolveTransfer(world, city, rec) != null);
            var epochRef = world;
            var cityWeak = new WeakReference<City>(city);
            var resolvers = new List<Func<Actor>>(matches.Count);
            foreach (var item in matches)
            {
                var captured = item;
                resolvers.Add(() =>
                {
                    City targetCity;
                    if (!SameWorld(epochRef) || !cityWeak.TryGetTarget(out targetCity)) return null;
                    return ResolveTransfer(epochRef, targetCity, captured);
                });
            }
            return resolvers.ToArray();
        }

        private static Actor ResolveTransfer(MapStats world, City city, StandaloneHistoryStore.CityTransferRecord rec)
        {
            if (!SameWorld(world) || World.world.units == null || city == null || city.data == null) return null;
            object actorObj, actorDataObj, toCityObj, toCityDataObj;
            if (!rec.ActorRef.TryGetTarget(out actorObj) || !rec.ActorDataRef.TryGetTarget(out actorDataObj)) return null;
            if (!rec.ToCityRef.TryGetTarget(out toCityObj) || !rec.ToCityDataRef.TryGetTarget(out toCityDataObj)) return null;
            var dest = toCityObj as City;
            if (dest == null || dest.data == null || !ReferenceEquals(dest.data, toCityDataObj)) return null;
            if (ReferenceEquals(dest, city) || dest.getID() != rec.ToCityId) return null;
            var live = World.world.units.get(rec.ActorId);
            if (live == null || !live.isAlive() || live.data == null) return null;
            if (!ReferenceEquals(live, actorObj) || !ReferenceEquals(live.data, actorDataObj)) return null;
            return ReferenceEquals(live.city, dest) ? live : null;
        }

        private static bool IsLiving(long id)
        {
            var actor = World.world.units.get(id);
            return actor != null && actor.isAlive();
        }

        [HarmonyPatch(typeof(Actor), nameof(Actor.die), new[] { typeof(bool), typeof(AttackType), typeof(bool), typeof(bool) })]
        private static class CaptureDeathPatch
        {
            private static void Prefix(Actor __instance)
            {
                try { CaptureDeath(__instance); } catch { }
            }
        }

        [HarmonyPatch(typeof(Actor), "setCity")]
        private static class CaptureCityTransferPatch
        {
            private static void Prefix(Actor __instance, City pCity)
            {
                try { CaptureCityTransfer(__instance, pCity); } catch { }
            }
        }

        [HarmonyPatch(typeof(MapBox), nameof(MapBox.clearWorld))]
        private static class ClearHistoryPatch
        {
            private static void Prefix()
            {
                try { Reset(); } catch { }
            }
        }
    }
#endif
}
