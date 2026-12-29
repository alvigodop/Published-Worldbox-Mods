using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MetaRules.Game
{
    // Observation only. Living Lineage remains the archive and the person-window owner.
    internal static class LineageMemberCounts
    {
        const int MaxRows = 16000;
        const int MaxCharacters = 1600000;
        const int MaxRecordLength = 24000;
        static readonly HashSet<string> CapturedKinds = new HashSet<string>(StringComparer.Ordinal)
        { "Kingdom", "City", "Clan", "Culture", "Religion", "Language", "Family", "Subspecies" };

        internal sealed class Entry
        {
            internal long Id;
            internal string Name;
            internal int Age, Year;
            internal ArchiveRank.Kind Rank;
            internal object Record;
            internal string History;
        }

        internal sealed class Roster
        {
            internal object Epoch, Group;
            internal long GroupId;
            internal string Kind;
            internal IDictionary Archive;
            internal MethodInfo Portrait, Open;
            internal PropertyInfo Records;
            internal RecordFields Fields;
            internal int Count;
            internal bool Partial;
            internal bool StandaloneFallback;
            internal readonly List<Entry> Entries = new List<Entry>();
        }

        internal sealed class RecordFields
        {
            internal readonly Type Type;
            internal readonly FieldInfo Id, Dead, Cause, History, Name, Age, Year;

            internal RecordFields(Type type)
            {
                Type = type;
                Id = Get("id", typeof(long));
                Dead = Get("dead", typeof(bool));
                Cause = Get("cause", typeof(string));
                History = Get("history", typeof(string));
                Name = Get("name", typeof(string));
                Age = Get("ageAtDeath", typeof(int));
                Year = Get("deathYear", typeof(int));
            }

            FieldInfo Get(string name, Type fieldType)
            {
                var field = Type.GetField(name, BindingFlags.Instance | BindingFlags.Public);
                return field != null && field.FieldType == fieldType ? field : null;
            }

            internal bool Valid { get { return Id != null && Dead != null && Cause != null && History != null; } }

            internal bool Witnessed(long id, object row)
            {
                return row != null && row.GetType() == Type && (long)Id.GetValue(row) == id &&
                    (bool)Dead.GetValue(row) && !string.IsNullOrWhiteSpace((string)Cause.GetValue(row));
            }
        }

        static bool SameWorld(object epoch)
        {
            return epoch != null && Config.game_loaded && !SmoothLoader.isLoading() &&
                ReferenceEquals(epoch, World.world == null ? null : World.world.map_stats);
        }

        static bool Unavailable(Exception error)
        {
            return error is ReflectionTypeLoadException || error is TargetInvocationException ||
                error is InvalidOperationException || error is ArgumentException ||
                error is MemberAccessException || error is TypeLoadException ||
                error is System.IO.FileNotFoundException || error is System.IO.FileLoadException ||
                error is AmbiguousMatchException || error is NotSupportedException;
        }

        internal static int? AtDeath(MetaHandle target, out bool partial)
        {
            var result = Read(target, includeRows: false);
            partial = result != null && result.Partial;
            return result == null ? (int?)null : result.Count;
        }

        internal static Roster Read(MetaHandle target, bool includeRows = true)
        {
            var epoch = World.world == null ? null : World.world.map_stats;
            var group = target == null ? null : target.Target as NanoObject;
            if (!SameWorld(epoch) || World.world.units == null || group == null || target.Id <= 0 ||
                group.getID() != target.Id) return null;
            string key = group.getMetaType().ToString();
            if (!CapturedKinds.Contains(key)) return null;

            try
            {
                var types = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("Lineage.LineageRegistry", false))
                    .Where(t => t != null).Take(2).ToArray();
                if (types.Length != 1) return StandaloneHistoryFallback.Read(target, includeRows);
                var registry = types[0];
                var sync = registry.GetMethod("EnsureCurrentWorld", BindingFlags.Static | BindingFlags.Public,
                                              null, Type.EmptyTypes, null);
                var rows = registry.GetProperty("DeadRecords", BindingFlags.Static | BindingFlags.Public);
                if (sync == null || sync.ReturnType != typeof(void) || rows == null ||
                    !typeof(IDictionary).IsAssignableFrom(rows.PropertyType)) return StandaloneHistoryFallback.Read(target, includeRows);
                sync.Invoke(null, null);
                var dead = rows.GetValue(null) as IDictionary;
                if (!SameWorld(epoch) || dead == null) return null;

                var personType = registry.Assembly.GetType("Lineage.Person", false);
                if (personType == null) return null;
                var fields = new RecordFields(personType);
                if (!fields.Valid) return null;
                var result = new Roster { Epoch=epoch, Group=group, GroupId=target.Id, Kind=key,
                    Archive=dead, Fields=fields, Records=rows };
                if (includeRows) ResolveViews(registry.Assembly, result);
                int seen=0, read=0;
                foreach (DictionaryEntry row in dead)
                {
                    if (++seen > MaxRows) { result.Partial = true; break; }
                    if (!(row.Key is long) || (long)row.Key <= 0 || row.Value == null) continue;
                    long id = (long)row.Key;
                    object person = row.Value;
                    if (!fields.Witnessed(id, person)) continue;
                    var serialized = fields.History.GetValue(person) as string;
                    if (string.IsNullOrEmpty(serialized)) { result.Partial = true; continue; }
                    if (serialized.Length > MaxRecordLength) { result.Partial = true; continue; }
                    if (read + serialized.Length > MaxCharacters) { result.Partial = true; break; }
                    read += serialized.Length;
                    try
                    {
                        var snapshot = JObject.Parse(serialized, new JsonLoadSettings
                            { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                        var groups = snapshot["MetaIds"] as JObject;
                        if (groups == null) { result.Partial = true; continue; }
                        var value = groups[key] as JValue;
                        // Other groups (or older snapshots with no positive ID) are not members.
                        if (groups[key] == null) continue;
                        if (value == null || value.Type != JTokenType.Integer)
                        { result.Partial = true; continue; }
                        if ((long)value != target.Id || Living(id)) continue;
                        result.Count++;
                        if (includeRows)
                            result.Entries.Add(new Entry { Id=id, Name=BoundedName(fields.Name?.GetValue(person) as string),
                                Age=IntField(person, fields.Age), Year=IntField(person, fields.Year), History=serialized,
                                Record=person, Rank=ArchiveRank.Read(snapshot) });
                    }
                    catch (JsonException) { result.Partial = true; }
                    catch (OverflowException) { result.Partial = true; }
                }
                return SameWorld(epoch) && ReferenceEquals(target.Target, group) && group.getID() == target.Id
                    ? result : null;
            }
            catch (Exception error) when (Unavailable(error)) { return null; }
        }

        static void ResolveViews(Assembly assembly, Roster result)
        {
            var person = assembly.GetType("Lineage.Person", false);
            var archiveUi = assembly.GetType("Lineage.ArchiveUi", false);
            var view = assembly.GetType("Lineage.HistoricalUnitWindow", false);
            var relation = assembly.GetType("Lineage.ArchiveRelation", false);
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            if (person != null && archiveUi != null)
            {
                var method = archiveUi.GetMethod("PortraitSprite", flags, null, new[] { person }, null);
                if (method != null && method.ReturnType == typeof(Sprite)) result.Portrait = method;
            }
            if (view != null && relation != null && relation.IsEnum)
            {
                var method = view.GetMethod("Open", flags, null,
                    new[] { typeof(long), typeof(bool), typeof(Nullable<>).MakeGenericType(relation) }, null);
                if (method != null && method.ReturnType == typeof(bool)) result.Open = method;
            }
        }

        internal static bool MatchesTarget(Roster roster, MetaHandle target)
        {
            if (roster == null || !SameWorld(roster.Epoch) || target == null ||
                !ReferenceEquals(roster.Group, target.Target) || roster.GroupId != target.Id) return false;
            var group = target.Target as NanoObject;
            return group != null && group.getID() == target.Id &&
                string.Equals(group.getMetaType().ToString(), roster.Kind, StringComparison.Ordinal);
        }

        static bool StillArchived(Roster roster, MetaHandle target, Entry entry)
        {
            return entry != null && !roster.StandaloneFallback && MatchesTarget(roster, target) && World.world.units != null &&
                !Living(entry.Id) && ReferenceEquals(roster.Records.GetValue(null), roster.Archive) &&
                ReferenceEquals(roster.Archive[entry.Id], entry.Record) && roster.Fields.Witnessed(entry.Id, entry.Record) &&
                string.Equals(roster.Fields.History.GetValue(entry.Record) as string, entry.History, StringComparison.Ordinal);
        }

        internal static Sprite Portrait(Roster roster, MetaHandle target, Entry entry)
        {
            try
            {
                return roster != null && roster.Portrait != null && StillArchived(roster, target, entry)
                    ? roster.Portrait.Invoke(null, new[] { entry.Record }) as Sprite : null;
            }
            catch (Exception error) when (Unavailable(error)) { return null; }
        }

        internal static bool Open(Roster roster, MetaHandle target, Entry entry)
        {
            try
            {
                return roster != null && roster.Open != null && StillArchived(roster, target, entry) &&
                    (bool)roster.Open.Invoke(null, new object[] { entry.Id, false, null });
            }
            catch (Exception error) when (Unavailable(error)) { return false; }
        }

        static bool Living(long id)
        {
            var actor = World.world.units.get(id);
            return actor != null && actor.isAlive();
        }

        static int IntField(object row, FieldInfo field)
        {
            return field == null ? -1 : (int)field.GetValue(row);
        }

        static string BoundedName(string name)
        {
            if (name == null) return "";
            if (name.Length > 120) name = name.Substring(0, 120);
            return new string(name.Select(c => char.IsControl(c) || c == '<' || c == '>' ? ' ' : c).ToArray()).Trim();
        }

    }
}
