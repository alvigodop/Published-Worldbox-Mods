using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Security.Cryptography;

namespace WorldBoxFortificationInterop
{
    public sealed class SiegeWallClaim
    {
        public readonly int X, Y;
        public readonly long OriginalCity;
        public readonly string NativeTop;
        public readonly string OpenMain, OpenTop;
        public bool IsOpenGate => OpenMain != null;
        public SiegeWallClaim(int x, int y, long originalCity, string nativeTop)
            : this(x,y,originalCity,nativeTop,null,null) { }
        public SiegeWallClaim(int x,int y,long originalCity,string nativeTop,string openMain,string openTop)
        { X=x; Y=y; OriginalCity=originalCity; NativeTop=nativeTop; OpenMain=openMain; OpenTop=openTop; }
    }

    // Saved inside the same native map as the tiles, never in a global
    // coordinate registry. The existing Frontiers registry remains authoritative.
    public static class SiegeWallSaveCodec
    {
        private const int MaxClaims = 32768;
        private const int Bound = 2 * 1024 * 1024;
        private const int Magic = 0x31535744, OpenGateMagic = 0x32535744;

        private static void Map(int width, int height)
        {
            if (width < 1 || height < 1 || width > 4096 || height > 4096)
                throw new InvalidDataException("Unreviewed fortification map bounds");
        }

        private static void Validate(SiegeWallClaim row, int w, int h, HashSet<long> tiles)
        {
            if (row == null || row.X < 0 || row.Y < 0 || row.X >= w || row.Y >= h ||
                row.OriginalCity <= 0 || string.IsNullOrEmpty(row.NativeTop) || row.NativeTop.Length > 64)
                throw new InvalidDataException("Invalid fortification claim");
            Asset(row.NativeTop,false);
            Asset(row.OpenMain,true);
            Asset(row.OpenTop,true);
            if ((!row.IsOpenGate && row.OpenTop!=null) || (row.IsOpenGate && row.NativeTop!="wall_iron"))
                throw new InvalidDataException("Invalid native gate witness");
            if (!tiles.Add(((long)row.Y << 32) | (uint)row.X))
                throw new InvalidDataException("Duplicate fortification tile");
        }

        private static void Asset(string value,bool optional)
        {
            if(value==null && optional) return;
            if(string.IsNullOrEmpty(value) || value.Length>64) throw new InvalidDataException("Invalid native terrain identifier");
            foreach(var c in value)
                if(!((c>='a' && c<='z') || (c>='A' && c<='Z') || (c>='0' && c<='9') ||
                    c=='_' || c=='-' || c=='.')) throw new InvalidDataException("Invalid native terrain identifier");
        }

        private static void WriteAsset(BinaryWriter writer,string value)
        {
            if(value==null) { writer.Write((byte)0); return; }
            byte[] raw=Encoding.ASCII.GetBytes(value);
            writer.Write((byte)raw.Length); writer.Write(raw);
        }

        private static string ReadAsset(BinaryReader reader,Stream stream,bool optional)
        {
            int len=reader.ReadByte();
            if(len==0 && optional) return null;
            if(len<1 || len>64 || len>stream.Length-stream.Position)
                throw new InvalidDataException("Invalid saved wall asset size");
            return Encoding.ASCII.GetString(reader.ReadBytes(len));
        }

        public static string Encode(int width, int height, IList<SiegeWallClaim> rows)
        {
            Map(width, height);
            if (rows == null || rows.Count > MaxClaims)
                throw new InvalidDataException("Fortification claims exceed native save budget");
            var seen = new HashSet<long>();
            bool v2=false;
            foreach(var item in rows) if(item?.IsOpenGate==true) { v2=true;break; }
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
            {
                writer.Write(v2 ? OpenGateMagic : Magic); writer.Write(width); writer.Write(height); writer.Write(rows.Count);
                foreach (var row in rows)
                {
                    Validate(row, width, height, seen);
                    writer.Write(row.X); writer.Write(row.Y); writer.Write(row.OriginalCity);
                    WriteAsset(writer,row.NativeTop);
                    if(v2)
                    {
                        writer.Write((byte)(row.IsOpenGate?1:0));
                        if(row.IsOpenGate) { WriteAsset(writer,row.OpenMain);WriteAsset(writer,row.OpenTop); }
                    }
                    if (stream.Length > Bound - 32) throw new InvalidDataException("Fortification save budget exceeded");
                }
                writer.Flush();
                var body = stream.ToArray();
                using (var sha = SHA256.Create()) writer.Write(sha.ComputeHash(body));
                writer.Flush();
                return Convert.ToBase64String(stream.ToArray());
            }
        }

        public static List<SiegeWallClaim> Decode(string value, int width, int height)
        {
            Map(width, height);
            if (string.IsNullOrEmpty(value)) return new List<SiegeWallClaim>();
            if (value.Length > (Bound + 2) / 3 * 4)
                throw new InvalidDataException("Fortification metadata too large");
            var raw = Convert.FromBase64String(value);
            if (raw.Length < 48 || raw.Length > Bound)
                throw new InvalidDataException("Invalid fortification metadata length");
            int bodySize = raw.Length - 32;
            using (var sha = SHA256.Create())
            {
                var sum = sha.ComputeHash(raw, 0, bodySize);
                for (int i = 0; i < sum.Length; ++i)
                    if (raw[bodySize + i] != sum[i]) throw new InvalidDataException("Fortification metadata checksum mismatch");
            }
            using (var stream = new MemoryStream(raw, 0, bodySize, false))
            using (var reader = new BinaryReader(stream, Encoding.ASCII))
            {
                int version=reader.ReadInt32();
                if ((version!=Magic && version!=OpenGateMagic) || reader.ReadInt32()!=width || reader.ReadInt32()!=height)
                    throw new InvalidDataException("Fortification map shape or schema changed");
                int count = reader.ReadInt32();
                if (count < 0 || count > MaxClaims || count > (bodySize - 16) / 18)
                    throw new InvalidDataException("Invalid fortification claim count");
                var seen = new HashSet<long>();
                var rows = new List<SiegeWallClaim>(count);
                for (int i = 0; i < count; ++i)
                {
                    var x = reader.ReadInt32(); var y = reader.ReadInt32();
                    var owner=reader.ReadInt64();
                    string top=ReadAsset(reader,stream,false), openMain=null, openTop=null;
                    if(version==OpenGateMagic)
                    {
                        byte flags=reader.ReadByte();
                        if(flags>1) throw new InvalidDataException("Unknown fortification gate state");
                        if(flags==1) { openMain=ReadAsset(reader,stream,false);openTop=ReadAsset(reader,stream,true); }
                    }
                    var row=new SiegeWallClaim(x,y,owner,top,openMain,openTop);
                    Validate(row, width, height, seen);
                    rows.Add(row);
                }
                if (stream.Position != stream.Length) throw new InvalidDataException("Unexpected fortification data suffix");
                return rows;
            }
        }

        // Loaded rows stay suggestions until game evidence independently
        // validates each actual wall and rules out native Frontiers ownership.
        public static List<SiegeWallClaim> Corroborate(IEnumerable<SiegeWallClaim> rows,
            Func<SiegeWallClaim, bool> matchCurrentWalls, Func<SiegeWallClaim, bool> nativeFrontiersClaim)
        {
            if (rows == null || matchCurrentWalls == null || nativeFrontiersClaim == null)
                throw new ArgumentNullException("A native ownership witness is required");
            var result = new List<SiegeWallClaim>();
            foreach (var row in rows)
                if (matchCurrentWalls(row) && !nativeFrontiersClaim(row)) result.Add(row);
            return result;
        }
    }
}
