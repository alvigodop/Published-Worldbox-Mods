using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
#if !WORLD_CHECKPOINTS_TESTS
using Newtonsoft.Json;
#endif

namespace DivineDynasties.WorldCheckpoints
{
    internal sealed class CheckpointRecord
    {
        public int Schema = 1;
        public string Id;
        public string Track;
        public string Name;
        public double WorldTime;
        public long Created;
        public bool ReturnPoint;
        public SortedDictionary<string, string> Files;
#if !WORLD_CHECKPOINTS_TESTS
        [JsonIgnore]
#endif
        public string Folder;
    }

    internal sealed class SnapshotStore : IDisposable
    {
        internal const long ByteLimit = 768L * 1024 * 1024;
        const long CandidateLimit = ByteLimit / 2;
        const string Manifest = "world-checkpoint.json";
        readonly string root;
        readonly FileStream lease;

        internal SnapshotStore(string path)
        {
            root = Path.GetFullPath(path);
            RejectReparseAncestors(root);
            Directory.CreateDirectory(root);
            string lockPath = Path.Combine(root, "writer.lock");
            RejectReparseAncestors(lockPath);
            lease = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try
            {
                foreach (string prefix in new[] { "p-", "d-" })
                    foreach (string folder in Directory.GetDirectories(root, prefix + "*"))
                        if (StorageId(Path.GetFileName(folder), prefix)) DeleteCapture(folder, prefix);
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }

        public void Dispose() { lease.Dispose(); }

        static bool StorageId(string name, string prefix)
        {
            Guid parsed;
            return name.StartsWith(prefix, StringComparison.Ordinal) &&
                Guid.TryParseExact(name.Substring(prefix.Length), "N", out parsed);
        }

        static bool ValidId(string value)
        {
            Guid parsed;
            return value != null && Guid.TryParseExact(value, "N", out parsed);
        }

        static void RejectReparseAncestors(string path)
        {
            string full = Path.GetFullPath(path);
            while (!string.IsNullOrEmpty(full))
            {
                if ((Directory.Exists(full) || File.Exists(full)) &&
                    (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Checkpoint storage contains a reparse point.");
                full = Path.GetDirectoryName(full);
            }
        }

        string OwnedFolder(string path, string prefix)
        {
            string full = Path.GetFullPath(path);
            if (!string.Equals(Path.GetDirectoryName(full), root, StringComparison.OrdinalIgnoreCase) ||
                !StorageId(Path.GetFileName(full), prefix))
                throw new IOException("Checkpoint storage path is outside its owned namespace.");
            RejectReparseAncestors(full);
            return full;
        }

        static FileInfo[] PlainFiles(string folder)
        {
            var entries = new DirectoryInfo(folder).GetFileSystemInfos();
            if (entries.Length > 32 || entries.Any(entry =>
                (entry.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0))
                throw new IOException("Checkpoint capture contains an unexpected entry.");
            return entries.Cast<FileInfo>().ToArray();
        }

        void DeleteCapture(string path, string prefix)
        {
            string folder = OwnedFolder(path, prefix);
            foreach (FileInfo entry in PlainFiles(folder)) entry.Delete();
            Directory.Delete(folder);
        }

        internal IReadOnlyList<CheckpointRecord> ReadPublished()
        {
            var snapshots = new List<CheckpointRecord>();
            foreach (string path in Directory.GetDirectories(root, "s-*"))
            {
                if (!StorageId(Path.GetFileName(path), "s-")) continue;
                try
                {
                    string folder = OwnedFolder(path, "s-");
                    var entry = PlainFiles(folder).SingleOrDefault(f => f.Name == Manifest);
                    if (entry == null || entry.Length > 32768) continue;
                    var snapshot = DeserializeRecord(File.ReadAllText(entry.FullName));
                    if (snapshot == null || snapshot.Schema != 1 || !ValidId(snapshot.Track) ||
                        Path.GetFileName(folder) != "s-" + snapshot.Id || snapshot.Files == null ||
                        string.IsNullOrEmpty(snapshot.Name) || double.IsNaN(snapshot.WorldTime) ||
                        double.IsInfinity(snapshot.WorldTime)) continue;
                    snapshot.Folder = folder;
                    snapshots.Add(snapshot);
                }
                catch (IOException) { }
#if !WORLD_CHECKPOINTS_TESTS
                catch (JsonException) { }
#else
                catch (FormatException) { }
#endif
            }
            return snapshots.OrderBy(s => s.Created).ThenBy(s => s.Id).ToArray();
        }

        internal static string Digest(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
        }

        static SortedDictionary<string, string> Inventory(string folder)
        {
            var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (FileInfo entry in PlainFiles(folder))
            {
                if (entry.Name == Manifest) continue;
                if ((entry.Length == 0 && !entry.Name.EndsWith(".txt", StringComparison.Ordinal)) ||
                    entry.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Checkpoint capture contains an unfinished file: " + entry.Name);
                files.Add(entry.Name, Digest(entry.FullName));
            }

            if (!(files.ContainsKey("map.wbox") ^ files.ContainsKey("map.wbax")) || !files.ContainsKey("map.meta"))
                throw new IOException("Native map or metadata is incomplete.");
            return files;
        }

        internal void Verify(CheckpointRecord snapshot)
        {
            string folder = OwnedFolder(snapshot.Folder, "s-");
            var actual = Inventory(folder);
            if (snapshot.Files == null || !actual.SequenceEqual(snapshot.Files.OrderBy(pair => pair.Key, StringComparer.Ordinal)))
                throw new IOException("Checkpoint failed its file integrity check.");
        }

        internal CheckpointRecord Publish(CheckpointRecord snapshot, Action<string> capture, int limit,
            string protectId)
        {
            long available = new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace;
            if (available <= CandidateLimit + 64L * 1024 * 1024)
                throw new IOException("Checkpoint storage requires at least 448 MiB free.");
            string id = Guid.NewGuid().ToString("N");
            string staging = OwnedFolder(Path.Combine(root, "p-" + id), "p-");
            string final = OwnedFolder(Path.Combine(root, "s-" + id), "s-");
            Directory.CreateDirectory(staging);
            try
            {
                capture(staging);
                if (PlainFiles(staging).Sum(f => f.Length) > CandidateLimit)
                    throw new IOException("This checkpoint exceeds the single-capture limit.");
                snapshot.Id = id;
                snapshot.Created = DateTime.UtcNow.Ticks;
                snapshot.Files = Inventory(staging);
                File.WriteAllText(Path.Combine(staging, Manifest), SerializeRecord(snapshot));
                var evictions = PlanEvictions(limit, protectId, PlainFiles(staging).Sum(f => f.Length));
                Directory.Move(staging, final);
                snapshot.Folder = final;
                foreach (var victim in evictions)
                {
                    string retired = OwnedFolder(Path.Combine(root, "d-" + victim.Id), "d-");
                    Directory.Move(OwnedFolder(victim.Folder, "s-"), retired);
                    DeleteCapture(retired, "d-");
                }
                return snapshot;
            }
            finally
            {
                if (Directory.Exists(staging)) DeleteCapture(staging, "p-");
            }
        }

        IReadOnlyList<CheckpointRecord> PlanEvictions(int maxCount, string protectId, long candidateBytes)
        {
            var published = ReadPublished();
            var sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var recognized = new HashSet<string>(published.Select(s => s.Folder), StringComparer.OrdinalIgnoreCase);
            long used = candidateBytes;
            foreach (string path in Directory.GetDirectories(root, "s-*"))
            {
                if (!StorageId(Path.GetFileName(path), "s-")) continue;
                string folder = OwnedFolder(path, "s-");
                if (!recognized.Contains(folder))
                    throw new IOException("Checkpoint storage contains a damaged checkpoint. Preserve it for review.");
                long size = PlainFiles(folder).Sum(f => f.Length);
                sizes.Add(folder, size);
                used += size;
            }

            int remaining = published.Count + 1;
            var evictions = new List<CheckpointRecord>();
            foreach (CheckpointRecord snapshot in published)
            {
                if (remaining <= maxCount && used <= ByteLimit) break;
                if (snapshot.Id == protectId) continue;
                used -= sizes[snapshot.Folder];
                evictions.Add(snapshot);
                remaining--;
            }
            if (remaining > maxCount || used > ByteLimit)
                throw new IOException("Checkpoint storage is full and its protected checkpoint is still needed.");
            return evictions;
        }

        internal string BlockedSaveFolder()
        {
            string folder = Path.Combine(root, "blocked-save");
            RejectReparseAncestors(folder);
            Directory.CreateDirectory(folder);
            PlainFiles(folder);
            return folder;
        }

        static string SerializeRecord(CheckpointRecord rec)
        {
#if !WORLD_CHECKPOINTS_TESTS
            return JsonConvert.SerializeObject(rec);
#else
            var lines = new List<string>
            {
                "SCHEMA=" + rec.Schema,
                "ID=" + rec.Id,
                "TRACK=" + rec.Track,
                "NAME=" + rec.Name,
                "TIME=" + rec.WorldTime.ToString("R"),
                "CREATED=" + rec.Created,
                "RETURN=" + (rec.ReturnPoint ? "1" : "0"),
            };
            foreach (var kv in rec.Files)
                lines.Add("FILE=" + kv.Key + "|" + kv.Value);
            return string.Join("\n", lines.ToArray());
#endif
        }

        static CheckpointRecord DeserializeRecord(string raw)
        {
#if !WORLD_CHECKPOINTS_TESTS
            return JsonConvert.DeserializeObject<CheckpointRecord>(raw);
#else
            var rec = new CheckpointRecord { Files = new SortedDictionary<string, string>(StringComparer.Ordinal) };
            foreach (var line in raw.Split('\n'))
            {
                int idx = line.IndexOf('=');
                if (idx <= 0) continue;
                string k = line.Substring(0, idx);
                string v = line.Substring(idx + 1).Trim();
                if (k == "SCHEMA") rec.Schema = int.Parse(v);
                else if (k == "ID") rec.Id = v;
                else if (k == "TRACK") rec.Track = v;
                else if (k == "NAME") rec.Name = v;
                else if (k == "TIME") rec.WorldTime = double.Parse(v);
                else if (k == "CREATED") rec.Created = long.Parse(v);
                else if (k == "RETURN") rec.ReturnPoint = v == "1";
                else if (k == "FILE")
                {
                    int bar = v.IndexOf('|');
                    if (bar > 0) rec.Files[v.Substring(0, bar)] = v.Substring(bar + 1);
                }
            }
            return rec;
#endif
        }
    }
}
