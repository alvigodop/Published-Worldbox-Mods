using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;

namespace DivineDynasties.FirstContact
{
    // Observation only. Does not control movement, contact, diplomacy, saves or clocks.
    public sealed partial class Main
    {
        static class VoyageChronicle
        {
            const int RowLimit=512, PageLimit=128, TrackLimit=256, MaxLease=1200;
            const int WaterStride=8;
            static AccessTools.FieldRef<ActorSimpleComponent, Actor> shipActor;
            static AccessTools.FieldRef<MapBox, MapStats> mapStats;
            static readonly Queue<object> rows=new Queue<object>();
            static readonly Dictionary<Actor,Track> tracks=new Dictionary<Actor,Track>();
            static readonly Dictionary<Actor,List<Track>> aboard=new Dictionary<Actor,List<Track>>();
            static object world;
            static bool supported;
            static string session;
            static long expires, sequence, dropped;
            sealed class Track {
                internal Actor Passenger, Ship;
                internal Boat Boat;
                internal long Board, Kingdom;
                internal int X,Y;
                internal double? Landed;
            }

            static double Tick()=>World.world.getCurWorldTime();

            static void Clear(){
                session=null; world=null; expires=sequence=dropped=0; rows.Clear(); tracks.Clear(); aboard.Clear();
            }

            static bool Active(){
                if(session==null) return false;
                if(!ActiveWorld() || !ReferenceEquals(world,mapStats(World.world)) ||
                   Stopwatch.GetTimestamp()>=expires){Clear(); return false;}
                return true;
            }

            internal static void Install(Harmony harmony){
                var board=AccessTools.Method(typeof(Actor),"embarkInto",new[]{typeof(Boat)});
                if(board==null) throw new MissingMethodException("Actor.embarkInto(Boat)");
                shipActor=AccessTools.FieldRefAccess<ActorSimpleComponent,Actor>("actor");
                mapStats=AccessTools.FieldRefAccess<MapBox,MapStats>("map_stats");
                harmony.Patch(board,prefix:new HarmonyMethod(typeof(VoyageChronicle),nameof(BeforeBoard)),
                    postfix:new HarmonyMethod(typeof(VoyageChronicle),nameof(AfterBoard)));
                supported=true;
            }

            static void BeforeBoard(Actor __instance, out WorldTile __state){
                __state=null;
                try{
                    if(Active() && __instance!=null && insideBoat(__instance)==null
                       && Dry(__instance.current_tile) && Citizen(__instance,__instance.current_tile))
                        __state=__instance.current_tile;
                }catch{dropped++;}
            }

            static void AfterBoard(Actor __instance,Boat __0,WorldTile __state,bool __runOriginal){
                if(__state==null || !__runOriginal) return;
                try{
                    if(!Active() || __0==null || insideBoat(__instance)!=__0 || !Civilization(__instance.kingdom))
                        return;
                    var ship=shipActor(__0);
                    if(ship==null || !ship.isAlive() || ship.asset?.is_boat_transport!=true) return;
                    if(tracks.TryGetValue(__instance,out var old)) Remove(old);
                    if(tracks.Count>=TrackLimit){dropped++; return;}
                    var current=ship.current_tile;
                    var track=new Track{Passenger=__instance, Ship=ship, Boat=__0,
                        Board=sequence+1, Kingdom=__instance.kingdom.getID(),
                        X=current?.x??__state.x,Y=current?.y??__state.y};
                    tracks.Add(__instance,track);
                    if(!aboard.TryGetValue(ship,out var onShip)) aboard.Add(ship,onShip=new List<Track>());
                    onShip.Add(track);
                    Append(track,"board",__state);
                }catch{dropped++;}
            }

            static void LeaveShip(Track track){
                if(aboard.TryGetValue(track.Ship,out var matches)){
                    matches.Remove(track);
                    if(matches.Count==0) aboard.Remove(track.Ship);
                }
            }
            static void Remove(Track track){LeaveShip(track);tracks.Remove(track.Passenger);}
            static bool SameKingdom(Track t)=>Civilization(t.Passenger.kingdom)
                && t.Passenger.kingdom.getID()==t.Kingdom;
            static void Append(Track t,string kind,WorldTile tile,long? peer=null){
                if(rows.Count==RowLimit) {rows.Dequeue();dropped++;}
                rows.Enqueue(new{seq=++sequence,tick=Tick(),kind,board=t.Board,
                    actor=t.Passenger.getID(),ship=t.Ship.getID(),kingdom=t.Kingdom,
                    tile=new[]{tile.x,tile.y},peer_kingdom=peer});
            }

            internal static void ShipMoved(Actor ship,WorldTile actual){
                if(session==null || ship?.asset?.is_boat_transport!=true) return;
                try{
                    if(!Active() || actual?.Type?.ocean!=true || !aboard.TryGetValue(ship,out var passengers)) return;
                    foreach(var t in passengers){
                        if(insideBoat(t.Passenger)!=t.Boat || !SameKingdom(t)
                           || Math.Abs(actual.x-t.X)+Math.Abs(actual.y-t.Y)<WaterStride) continue;
                        Append(t,"water",actual);t.X=actual.x;t.Y=actual.y;
                    }
                }catch{dropped++;}
            }

            internal static void Landed(Actor actor,Boat boat,WorldTile tile){
                if(session==null) return;
                try{
                    if(!Active() || !tracks.TryGetValue(actor,out var t) || t.Landed!=null
                       || t.Boat!=boat || !Citizen(actor,tile) || !SameKingdom(t)) return;
                    LeaveShip(t);t.Landed=Tick();Append(t,"landfall",tile);
                }catch{dropped++;}
            }

            internal static void Contact(Actor actor,WorldTile tile,Kingdom peer){
                if(session==null) return;
                try{
                    if(!Active() || !tracks.TryGetValue(actor,out var t) || t.Landed==null
                       || !SameKingdom(t) || Tick()-t.Landed.Value>20) return;
                    Append(t,"contact",tile,peer.getID());
                }catch{dropped++;}
            }

            internal static object Page(string operation,string token,long after,int lease){
                if(!supported || !Guid.TryParseExact(token,"N",out _) || after<0 ||
                   !ActiveWorld() || lease<15 || lease>MaxLease)
                    throw new ArgumentException("Invalid bounded maritime observation request.");
                bool active=Active();
                if(operation=="begin"){
                    if(!active && after==0){session=token;world=mapStats(World.world);}
                    else if(session!=token || after!=0) throw new InvalidOperationException("Maritime owner differs.");
                }else if((operation!="read" && operation!="end") || !active || session!=token){
                    throw new InvalidOperationException("Maritime session expired or differs.");
                }
                if(after>sequence) throw new InvalidOperationException("Maritime cursor is ahead.");
                expires=Stopwatch.GetTimestamp()+(long)lease*Stopwatch.Frequency;
                foreach(var t in tracks.Values.ToArray()){
                    if(!t.Passenger.isAlive() || !SameKingdom(t) ||
                      (t.Landed.HasValue ? (Tick()-t.Landed.Value>20) :
                        !t.Ship.isAlive() || insideBoat(t.Passenger)!=t.Boat)){
                        Remove(t);
                    }
                }
                long oldest=sequence-rows.Count+1;
                int skip=(int)Math.Min(rows.Count,Math.Max(0,after-oldest+1));
                var result=new {schema="worldbox.history.maritime-observations.v1",session,after,oldest,
                    latest=sequence, events=rows.Skip(skip).Take(PageLimit).ToArray(),dropped};
                if(operation=="end") Clear();
                return result;
            }
        }

        // Called by the existing Observatory loop, on the game thread. No file output.
        public static object ReadVoyageChronicle(string operation,string session,long after,int leaseSeconds)
            => VoyageChronicle.Page(operation,session,after,leaseSeconds);
    }
}

