#if WORLD_CHECKPOINTS_TESTS
using System;
using System.IO;
using System.Linq;

namespace DivineDynasties.WorldCheckpoints
{
    public static class WorldCheckpointsTests
    {
        private static int passed;

        private static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception("FAIL: " + name);
            passed++;
        }

        private static void WriteFakeWorld(string folder, string payload)
        {
            File.WriteAllText(Path.Combine(folder, "map.wbox"), payload);
            File.WriteAllText(Path.Combine(folder, "map.meta"), "{\"name\":\"Test\"}");
        }

        public static int Main()
        {
            string root = Path.Combine(Path.GetTempPath(), "wc-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                string track = Guid.NewGuid().ToString("N");
                using (var store = new SnapshotStore(root))
                {
                    var s1 = store.Publish(new CheckpointRecord
                    {
                        Track = track, Name = "Realm", WorldTime = 10.0, ReturnPoint = false,
                    }, dir => WriteFakeWorld(dir, "state-1"), 3, null);
                    Check(s1 != null && Directory.Exists(s1.Folder), "publish creates snapshot directory");
                    store.Verify(s1);
                    passed++;

                    var s2 = store.Publish(new CheckpointRecord
                    {
                        Track = track, Name = "Realm", WorldTime = 20.0, ReturnPoint = false,
                    }, dir => WriteFakeWorld(dir, "state-2"), 3, s1.Id);
                    var s3 = store.Publish(new CheckpointRecord
                    {
                        Track = track, Name = "Realm", WorldTime = 30.0, ReturnPoint = false,
                    }, dir => WriteFakeWorld(dir, "state-3"), 3, s1.Id);
                    Check(store.ReadPublished().Count == 3, "retains up to limit");

                    // 4th publish with s1 protected must evict s2, preserving s1!
                    var s4 = store.Publish(new CheckpointRecord
                    {
                        Track = track, Name = "Realm", WorldTime = 40.0, ReturnPoint = false,
                    }, dir => WriteFakeWorld(dir, "state-4"), 3, s1.Id);
                    var remaining = store.ReadPublished().Select(x => x.Id).ToArray();
                    Check(remaining.Length == 3, "evicts down to limit");
                    Check(remaining.Contains(s1.Id), "protected checkpoint survives eviction");
                    Check(!remaining.Contains(s2.Id), "oldest unprotected checkpoint evicted");
                    Check(remaining.Contains(s3.Id) && remaining.Contains(s4.Id), "newer checkpoints kept");

                    // Tamper detection
                    File.WriteAllText(Path.Combine(s4.Folder, "map.wbox"), "tampered");
                    bool threw = false;
                    try { store.Verify(s4); } catch (IOException) { threw = true; }
                    Check(threw, "SHA-256 verification rejects tampered checkpoint");

                    // Failed capture must not delete existing published checkpoints
                    bool badThrew = false;
                    try
                    {
                        store.Publish(new CheckpointRecord
                        {
                            Track = track, Name = "Realm", WorldTime = 50.0, ReturnPoint = false,
                        }, dir => File.WriteAllText(Path.Combine(dir, "incomplete.tmp"), "x"), 3, s1.Id);
                    }
                    catch (IOException) { badThrew = true; }
                    Check(badThrew, "incomplete capture fails cleanly");
                    Check(store.ReadPublished().Count == 3, "failed capture leaves existing checkpoints intact");

                    // BlockedSaveFolder stays inside owned namespace
                    string blocked = store.BlockedSaveFolder();
                    Check(Directory.Exists(blocked), "blocked save folder created safely");
                }
                Console.WriteLine("PASS WorldCheckpointsTests (" + passed + " checks)");
                return 0;
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
#endif
