using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldBoxFortificationInterop
{
    // One save owner for confirmed Walls & Sieges placement. The existing
    // native save codec gives the persistence format; Frontiers remains the
    // owner of its own registry and save data.
    internal sealed class SiegeWallWorldClaims
    {
        private readonly MapStats bound;
        private readonly Func<MapStats> admitted;
        private readonly NativeFrontiersRegistry frontiers;
        private readonly PlacementAuthority placement;
        private readonly Dictionary<long,SiegeWallClaim> claimed = new Dictionary<long,SiegeWallClaim>();
        private bool restored;

        internal SiegeWallWorldClaims(Func<MapStats> verifiedLoadedStats,NativeFrontiersRegistry f,
            PlacementAuthority existingPlacement)
        {
            admitted=verifiedLoadedStats ?? throw new ArgumentNullException(nameof(verifiedLoadedStats));
            bound=admitted() ?? throw new InvalidOperationException("A verified native world is required.");
            frontiers=f ?? throw new ArgumentNullException(nameof(f));
            placement=existingPlacement ?? throw new ArgumentNullException(nameof(existingPlacement));
        }

        private bool Own(MapStats stats) =>
            stats!=null && ReferenceEquals(stats,bound) && ReferenceEquals(admitted(),bound);

        private bool NativeWall(int x,int y,string top,out WorldTile t)
        {
            t=null;
            if(!Own(bound) || World.world==null || x<0 || y<0 ||
                x>=MapBox.width || y>=MapBox.height || string.IsNullOrEmpty(top)) return false;
            t=World.world.GetTile(x,y);
            return t!=null && t.Type.wall && t.top_type?.id==top;
        }

        private bool Present(SiegeWallClaim claim)
        {
            if(claim==null) return false;
            if(!claim.IsOpenGate)
                return NativeWall(claim.X,claim.Y,claim.NativeTop,out var physical) &&
                    frontiers.ObserveOwner(physical)==Provider.None;
            if(!Own(bound) || World.world==null || claim.X<0 || claim.Y<0 ||
                claim.X>=MapBox.width || claim.Y>=MapBox.height) return false;
            var tile=World.world.GetTile(claim.X,claim.Y);
            var city=tile?.zone?.city;
            return city!=null && city.isAlive() && city.getID()==claim.OriginalCity && !tile.Type.wall &&
                tile.building==null && tile.main_type?.id==claim.OpenMain && tile.top_type?.id==claim.OpenTop &&
                frontiers.ObserveOwner(tile)==Provider.None;
        }

        internal bool CanRecloseGate(City city,WorldTile tile) =>
            city!=null && tile!=null && claimed.TryGetValue(Key(tile.x,tile.y),out var row) &&
            row.OriginalCity==city.getID() && row.IsOpenGate && Present(row) &&
            ReferenceEquals(World.world.GetTile(tile.x,tile.y),tile);

        internal bool ConfirmGateOpened(City city,WorldTile tile)
        {
            if(city==null || tile==null || !Own(bound) || World.world==null ||
               !ReferenceEquals(World.world.GetTile(tile.x,tile.y),tile) || tile.Type.wall ||
               !claimed.TryGetValue(Key(tile.x,tile.y),out var row) || row.IsOpenGate ||
               row.OriginalCity!=city.getID() || row.NativeTop!="wall_iron" ||
               string.IsNullOrEmpty(tile.main_type?.id)) return false;
            var open=new SiegeWallClaim(tile.x,tile.y,row.OriginalCity,row.NativeTop,tile.main_type.id,tile.top_type?.id);
            if(!Present(open)) return false;
            claimed[Key(tile.x,tile.y)]=open;
            return true;
        }

        private static long Key(int x,int y) => ((long)y<<32)|(uint)x;

        // Call only after the provider-specific native original paid write
        // was detected by the shared PlacementAuthority and correlated with
        // the exact native tile and its registry.
        internal bool RecordWitnessed(City origin,WorldTile t,string top)
        {
            if(origin==null || t==null ||
                !NativeWall(t.x,t.y,top,out var seen) || !ReferenceEquals(t,seen) ||
                frontiers.ObserveOwner(t)!=Provider.None) return false;
            long key=Key(t.x,t.y);
            if(placement.DecideGateMutation(bound,origin.getID(),key,Provider.WallsAndSieges,Provider.None)
                != CleanupDecision.Allowed) return false;
            claimed[key]=new SiegeWallClaim(t.x,t.y,origin.getID(),top);
            return true;
        }

        internal bool CorroboratesExisting(WorldTile t) =>
            t!=null && claimed.TryGetValue(Key(t.x,t.y),out var claim) && !claim.IsOpenGate && Present(claim) &&
            ReferenceEquals(World.world.GetTile(t.x,t.y),t);

        internal bool RetireRecoveredClaim(WorldTile t)
        {
            if(t==null || !Own(bound) || World.world==null || !ReferenceEquals(World.world.GetTile(t.x,t.y),t) ||
                t.Type.wall || frontiers.ObserveOwner(t)!=Provider.None) return false;
            long key=Key(t.x,t.y);
            return claimed.ContainsKey(key) && placement.ConfirmCleanup(bound,key,Provider.WallsAndSieges,Provider.None)
                && claimed.Remove(key);
        }

        internal IDisposable EnterVerifiedNativeSerialization(MapStats actual)
        {
            if(!Own(actual)) throw new InvalidOperationException("Save target is not the confirmed current native world.");
            // Save only independently corroborated physical walls and
            // witnessed open gates with matching native city/terrain.
            return NativeSiegeWallSave.OpenSerialization(actual,Own,MapBox.width,MapBox.height,
                claimed.Values.Where(Present).ToList());
        }

        internal int RestoreVerifiedNativeClaims(MapStats actual)
        {
            if(!Own(actual) || restored || claimed.Count!=0)
                throw new InvalidOperationException("Restore must happen exactly once per new admitted map.");
            var rows=NativeSiegeWallSave.ReadLoaded(actual,Own,MapBox.width,MapBox.height,Present,
                row=>frontiers.ObserveOwner(World.world.GetTile(row.X,row.Y))==Provider.Frontiers);
            foreach(var row in rows)
            {
                long key=Key(row.X,row.Y);
                if(!placement.Attest(bound,row.OriginalCity,key,Provider.WallsAndSieges))
                    throw new InvalidOperationException("Native wall restore would change an original provider.");
                claimed.Add(key,row);
            }
            restored=true;
            return claimed.Count;
        }
    }
}
