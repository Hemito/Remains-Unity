using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // Do not turn an object sighting into knowledge of the hidden player's position.
    [Serializable]
    public struct LevitatedFocus
    {
        public string mine,holder;
        public double until;
        internal bool Active(double now)=>now>=0 && now<until && double.IsFinite(until);
    }

    // Only the held subset of the connected players, collected during the regular reveal pass.
    internal sealed class LevitatedObjects
    {
        readonly List<(ActorState holder,Vector2 point,MineState mine)> objects=new();
        readonly Dictionary<string,int> mines=new(StringComparer.Ordinal);
        internal void Clear(){objects.Clear();mines.Clear();}
        internal void Add(ActorState holder,Vector2 point,MineState mine=null)
        {
            if(holder is not {player:true,connected:true,down:false,health:>0} || ActorPresence.Hidden(holder))return;
            if(mine!=null)
            {
                if(mine.level!=holder.level || mine.holder!=holder.id || mine.triggered || mine.damageHealth==0)return;
                mines[mine.id]=objects.Count;
            }
            objects.Add((holder,point,mine));
        }

        internal static Vector2 Center(MineState mine)=>MineRules.HitBounds(mine,MineRules.Profile(mine)).center;

        internal bool Observe(ActorState actor,RoomLayout room,MovementHull hull,RaiderMind mind,PonyMind pony,
            float sight,RaiderAttacker attacker,double now,System.Random random)
        {
            if(objects.Count==0 || ActorHoldRules.Active(actor) || NpcPost.PlayerSide(actor) ||
                pony.clock==0 && actor.perception.levitation.Active(now))return false;
            var center=actor.Position+Vector2.up*(hull.height*.5f);
            var eye=actor.Position+Vector2.up*(hull.height*.75f);
            bool lookBehind=pony.intent is PonyIntentKind.Search or PonyIntentKind.Approach or PonyIntentKind.Evade or PonyIntentKind.Retreat;
            if(mind.alert>0)sight*=1.5f;
            float best=sight*sight;
            int selected=-1;
            for(int i=0;i<objects.Count;i++)
            {
                var (holder,point,mine)=objects[i];
                if(holder.level!=actor.level || holder.id==actor.target || mine!=null && mine.holder!=holder.id)continue;
                var offset=point-center;
                if(!lookBehind && offset.x*actor.facing<0 || offset.sqrMagnitude>=best ||
                    !RoomVisibility.Clear(room,eye,point))continue;
                selected=i;best=offset.sqrMagnitude;
            }
            if(selected<0)return false;
            var seen=objects[selected];
            ref var focus=ref actor.perception.levitation;
            if(seen.mine==null)
            {
                if(mind.alert<8)mind.point=seen.point;
                focus=new LevitatedFocus {until=now+10d/30};
                return true;
            }
            var threat=seen.mine;
            mind.alert=RaiderBrain.MaxAlert+10;
            if((threat.Position-center).sqrMagnitude<400*400*RaiderLegs.Px*RaiderLegs.Px)
            {
                actor.perception.escape=GrenadeWarnings.Away(actor,threat.Position,mind.direction,now,random);
                focus=default;
            }
            else
            {
                mind.point=seen.point;
                focus=new LevitatedFocus {mine=threat.id,holder=seen.holder.id,until=now+random.Next(20,85)/30d};
                if(attacker==RaiderAttacker.Ranged)pony.reaction=0;
            }
            return true;
        }

        internal MineState VisibleMine(ActorState actor,double now,RoomLayout room,out Vector2 point)
        {
            var mine=Target(actor,now,out point);
            return mine!=null && RoomVisibility.Clear(room,Gameplay.WeaponPose.RangedAnchor(actor),point)?mine:null;
        }

        internal MineState Target(ActorState actor,double now,out Vector2 point)
        {
            point=default;
            var focus=actor.perception.levitation;
            if(focus.mine==null || !focus.Active(now) || actor.perception.escape.Active(now) ||
                !mines.TryGetValue(focus.mine,out int index))return null;
            var item=objects[index];
            if(item.mine.level!=actor.level || item.mine.holder!=focus.holder || item.holder.id!=focus.holder ||
                item.holder.level!=actor.level || item.mine.damageHealth==0 || item.mine.triggered)return null;
            point=item.point;
            return item.mine;
        }
    }
}
