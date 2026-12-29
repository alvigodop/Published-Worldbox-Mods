using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace MaritimeSociety
{
    public sealed partial class Main
    {
        // Build 719 filters by asset registry and civil ownership and can end a
        // batch early. Record successful draws, not inferred eligibility.
        static readonly HashSet<Actor> marked=new HashSet<Actor>();
        static FieldInfo largeMark,smallMark;
        delegate QuantumSprite DrawMark(QuantumSpriteAsset asset,Vector3 position,WorldTile tile,
            Kingdom realm,City city,BattleContainer battle,float scale,bool flip,float angle);
        static DrawMark drawMark;
        static void InstallBoatMarks()
        {
            var lib=typeof(QuantumSpriteLibrary);
            largeMark=AccessTools.Field(lib,"_boat_sprite_big");
            smallMark=AccessTools.Field(lib,"_boat_sprite_small");
            drawMark=(DrawMark)Delegate.CreateDelegate(typeof(DrawMark),AccessTools.DeclaredMethod(lib,"drawQuantumSprite",
                new[]{typeof(QuantumSpriteAsset),typeof(Vector3),typeof(WorldTile),typeof(Kingdom),typeof(City),
                    typeof(BattleContainer),typeof(float),typeof(bool),typeof(float)}));
            owner.Patch(AccessTools.DeclaredMethod(lib,"drawBoatIcons",new[]{typeof(QuantumSpriteAsset),typeof(string)}),
                transpiler:new HarmonyMethod(typeof(Main),nameof(TrackBoatMarks)));
            Patch(lib,"drawBoatIcons",new[]{typeof(QuantumSpriteAsset)},nameof(BeginBoatMarks),nameof(FinishBoatMarks));
        }
        static IEnumerable<CodeInstruction> TrackBoatMarks(IEnumerable<CodeInstruction> code)
        {
            var set=AccessTools.Method(typeof(GroupSpriteObject),"setSprite",new[]{typeof(Sprite)});
            int count=0;
            foreach(var op in code){
                yield return op;
                if(!op.Calls(set))continue;
                count++;
                yield return new CodeInstruction(OpCodes.Ldloc_3); // current Actor in build 719
                yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Main),nameof(RecordMark)));
            }
            if(count!=1)throw new InvalidOperationException("Boat mark draw site changed.");
        }
        static void BeginBoatMarks()=>marked.Clear();
        static void RecordMark(Actor actor)=>marked.Add(actor);
        static void FinishBoatMarks(QuantumSpriteAsset __0)
        {
            if(!modEnabled||faulted||World.world==null||!ReferenceEquals(epoch,Native.Epoch(World.world))||
                !PlayerConfig.optionBoolEnabled("marks_boats"))return;
            bool big=__0.id=="boats_big";
            if(!big&&__0.id!="boats_small")return;
            var sprite=(Sprite)(big?largeMark:smallMark).GetValue(null);
            if(sprite==null)return;
            foreach(var s in ships){
                var a=s.Actor;
                if(s.Captain<=0||marked.Contains(a)||!Current(a)||!ReferenceEquals(s.Data,Native.Data(a))||
                    a.asset.draw_boat_mark_big!=big||a.current_tile==null||a.current_zone?.visible!=true||
                    a.kingdom==null||Native.InMagnet(a)||InspectOfficer(s,s.Captain,true)==null)continue;
                var color=a.kingdom.getColor();
                var marker=drawMark(__0,a.current_position,null,a.kingdom,a.city,null,1f,false,-1f);
                marker.setSprite(color==null?sprite:DynamicSprites.getIcon(sprite,color));
                marked.Add(a);
            }
        }
    }
}
