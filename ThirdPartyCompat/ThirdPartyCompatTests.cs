#if THIRD_PARTY_COMPAT_TESTS
using System;
using System.IO;

namespace DivineDynasties.ThirdPartyCompat
{
    public static class ThirdPartyCompatTests
    {
        private static int passed;

        private static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception("FAIL: " + name);
            passed++;
        }

        public static int Main()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tpc-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                // 1. Legacy save without digest file is allowed
                File.WriteAllText(Path.Combine(dir, "map.wbox"), "world-alpha");
                File.WriteAllText(Path.Combine(dir, "chronicle.dat"), "frames-alpha");
                Check(ChronicleSidecarDigest.ValidateBinding(dir), "legacy unbound chronicle sidecar allowed");

                // 2. WriteBinding creates exact SHA-256 digest file and validates cleanly
                Check(ChronicleSidecarDigest.WriteBinding(dir), "write binding creates digest sidecar");
                Check(File.Exists(Path.Combine(dir, ChronicleSidecarDigest.DigestFile)), "digest file present");
                Check(ChronicleSidecarDigest.ValidateBinding(dir), "matching map.wbox validates true");

                // 3. Different world's map.wbox fails validation (blocks cross-world bleed)
                File.WriteAllText(Path.Combine(dir, "map.wbox"), "world-beta-same-size");
                Check(!ChronicleSidecarDigest.ValidateBinding(dir), "mismatched map.wbox rejected");

                // 4. Missing map.wbox fails validation when digest exists
                File.Delete(Path.Combine(dir, "map.wbox"));
                Check(!ChronicleSidecarDigest.ValidateBinding(dir), "missing map.wbox rejected when digest exists");

                // 5. Missing chronicle.dat causes WriteBinding to return false cleanly
                File.Delete(Path.Combine(dir, "chronicle.dat"));
                Check(!ChronicleSidecarDigest.WriteBinding(dir), "write binding skips when chronicle.dat absent");

                Console.WriteLine("PASS ThirdPartyCompatTests (" + passed + " checks)");
                return 0;
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
#endif
