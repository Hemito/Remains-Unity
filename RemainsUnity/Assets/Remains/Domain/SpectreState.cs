using System;
using System.Collections.Generic;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Domain
{
    // One invulnerable pursuit per room, outside the roster of killable actors.
    [Serializable]
    public sealed class SpectreState : ExtensibleState
    {
        public const string Dialogue="probBarahloDial";
        public enum Phase { Waiting,Delay,Reveal,Breach,Turn,Speaking,Release,Hunt }
        public Phase phase;
        public float x,y,vx,vy,speed=1,tilt;
        public int facing=1,tick;
        public double next,contactAt;
        public bool chasing;
        public bool Visible=>phase>=Phase.Reveal;
        public Vector2 Position=>new(x,y);

        static readonly MovementHull Hull=new() {width=1.6f,height=1.6f};
        static ActorState Nearest(IReadOnlyList<ActorState> players,string level,Vector2 origin)
        {
            ActorState best=null;
            float distance=float.MaxValue;
            foreach(var player in players)
            {
                if(!player.connected || player.down || player.health<=0 || player.level!=level)continue;
                float d=(player.Position-origin).sqrMagnitude;
                if(d<distance){best=player;distance=d;}
            }
            return best;
        }

        public bool Advance(WorldState world,string level,IReadOnlyList<ActorState> players,double now,
            Func<string,RoomLayout> geometry,Action breach)
        {
            if(phase==Phase.Waiting)
            {
                if(!world.trials[level].completed)return false;
                phase=Phase.Delay;next=now+3d/30;
                return true;
            }
            if(now<next)return false;
            if(phase==Phase.Speaking && world.campaign?.pending.ContainsKey(level)==true)return false;
            var target=Nearest(players,level,Position);
            if(target==null)return false;
            if(phase==Phase.Hunt)
            {
                if(geometry==null)throw new InvalidOperationException("Нет геометрии погони "+level);
                var room=geometry(level);
                bool publish=false;
                for(int i=0;i<6 && next<=now;i++,next+=1d/30)
                    publish|=Fly(room,world,target,next);
                if(next<now-1)next=now+1d/30;
                return publish;
            }
            switch(phase)
            {
                case Phase.Delay:phase=Phase.Reveal;break;
                case Phase.Reveal:breach();phase=Phase.Breach;break;
                case Phase.Breach:Turn(world,level,players,-1);phase=Phase.Turn;break;
                case Phase.Turn:
                    if(world.campaign?.pending.ContainsKey(level)==true)return false;
                    world.campaign?.pending.Add(level,Dialogue);
                    phase=Phase.Speaking;
                    break;
                case Phase.Speaking:Turn(world,level,players,1);phase=Phase.Release;break;
                case Phase.Release:
                    foreach(var player in players)
                        if(player.level==level && player.connected && player.health>0 && !player.down)Frighten(world,player);
                    phase=Phase.Hunt;
                    break;
            }
            next=now+1d/30;
            return true;
        }

        static void Turn(WorldState world,string level,IReadOnlyList<ActorState> players,int side)
        {
            foreach(var player in players)
            {
                if(player.level!=level || player.down || !player.connected || player.health<=0)continue;
                player.facing=side;player.revision++;WorldChanges.Mark(world,player);
            }
        }

        static void Frighten(WorldState world,ActorState player)
        {
            PsychicEffects.Apply(player,"horror",3);
            player.revision++;WorldChanges.Mark(world,player);
        }

        bool Fly(RoomLayout room,WorldState world,ActorState target,double now)
        {
            tick++;
            var center=Position+Vector2.up*.8f;
            var player=InventorySource.BodyBounds(target);
            bool sees=tick%10==1 && RoomVisibility.Clear(room,center,player.center);
            if(tick%10==1)
            {
                if(sees){chasing=true;speed=Mathf.Min(2,speed+.01f);}
                facing=player.center.x>x?1:-1;
            }
            if(!chasing)return false;
            // UnitSpectre forces, acceleration and tilt in source pixels per 30 Hz tick.
            var velocity=new Vector2(vx,vy);
            if(velocity.sqrMagnitude>speed*speed)velocity*=.8f;
            velocity+=(player.center-center).normalized*.5f;
            var end=ActorTerrainMotion.Move(room,Hull,Position,velocity/50,true,bodyTops:false);
            var delta=(end-Position)*50;
            vx=Mathf.Abs(velocity.x-delta.x)>.001f?0:velocity.x;
            vy=Mathf.Abs(velocity.y-delta.y)>.001f?-.5f*velocity.y:velocity.y;
            x=end.x;y=end.y;
            tilt+=(vx*4-tilt)/4;
            bool publish=tick%6==1;
            if(sees && tick%30==1){Frighten(world,target);publish=true;}
            if(now>=contactAt && player.Overlaps(new Rect(x-.8f,y,1.6f,1.6f)) &&
                RoomVisibility.Clear(room,Position+Vector2.up*.8f,player.center))
            {
                contactAt=now+1;
                CurseEffects.Apply(target,"curse");
                CurseEffects.Queue(target,DamageTypes.Necrotic,1000*(.8f+.4f*(float)EquippedArmorProtection.Roll("spectre",target.level+":"+tick,target.id)));
                target.revision++;WorldChanges.Mark(world,target);
                return true;
            }
            return publish;
        }
    }
}
