using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // One coordinator clock per caster. The owner of a lifted body continues to simulate its collisions.
    [Serializable]
    public sealed class GuardTelekinesis
    {
        public double next;
        public int serial;
        public AlicornGrip grip;

        public void Validate(string id)
        {
            if(string.IsNullOrEmpty(id) || serial<0 || !double.IsFinite(next) || next<0 ||
               grip!=null && (!grip.active || grip.caster!=id || grip.serial!=serial))
                throw new System.IO.InvalidDataException($"Некорректное состояние телекинеза охраны {id}, попытка {serial}, время {next}.");
            grip?.Validate();
        }

        public static bool Guard(ActorState actor)=>actor?.actorType is "alicorn1" or "alicorn2" or "alicorn3";

        internal static bool Step(WorldState world,ActorState actor,ActorState visitor,RoomLayout room,string[] boxes,
            double now,System.Random random)
        {
            var campaign=world.campaign;
            if(campaign==null || !Guard(actor))return false;
            GuardTelekinesis state=null;
            campaign.guardMagic?.TryGetValue(actor.id,out state);
            bool ready=actor.health>0 && !actor.down && actor.creature?.alicorn?.passage?.crossing!=true && actor.hold==null && actor.stunRemaining<=0 &&
                CampaignProgress.AlicornActive(campaign,actor,room);
            int recovery=actor.actorType=="alicorn2"?400:600;
            if(state?.grip is {} grip)
            {
                var target=world.Find(grip.victim);
                bool present=target is {connected:true,down:false,health:>0} && actor.level==target.level &&
                    room.BoundsAt(actor.Position).Contains(target.Position);
                bool holding=ready && present && (grip.box==null?AlicornGrip.Valid(world,target):
                    WorldProps.Find(world,grip.box) is {held:false} box && box.level==actor.level);
                if(holding && now<state.next)return false;
                grip.Release(world,actor,room,now,holding);
                state.grip=null;
                state.next=now+(present?recovery:recovery/2)/30d;
                return true;
            }
            if(!ready || visitor==null || visitor.down || !visitor.connected || visitor.level!=actor.level ||
                !room.BoundsAt(actor.Position).Contains(visitor.Position))return false;
            if(state==null)
            {
                campaign.guardMagic??=new();
                campaign.guardMagic.Add(actor.id,new GuardTelekinesis {next=now+100d/30});
                return true;
            }
            if(now<state.next)return false;
            var targetPoint=visitor.Position+Vector2.up*(Anatomy.Movement(visitor).height*.5f);
            var origin=actor.Position+Vector2.up*(Anatomy.Movement(actor).height*.5f);
            if(!RoomVisibility.Clear(room,origin,targetPoint))
            {
                state.next=now+random.Next(50,150)/30d;
                return true;
            }
            var attempt=new AlicornGrip {caster=actor.id,serial=++state.serial,victim=visitor.id};
            attempt.Acquire(world,actor,visitor,room,boxes,random);
            if(attempt.active)state.grip=attempt;
            state.next=now+(attempt.active?60:random.Next(50,150))/30d;
            return true;
        }
    }

    internal sealed class GuardGripPlan
    {
        readonly Dictionary<string,List<(string caster,string[] boxes)>> areas=new();
        readonly HashSet<string> visited=new();
        internal bool Contains(string level,string id)=>areas.TryGetValue(level,out var entries) && entries.Exists(e=>e.caster==id);
        public void Add(string level,string id,string[] boxes)
        {
            if(!areas.TryGetValue(level,out var entries))areas.Add(level,entries=new());
            entries.Add((id,boxes));
        }

        public bool Step(WorldState world,IReadOnlyList<ActorState> players,Func<string,RoomLayout> geometry,
            Func<string,double> clock,Func<string,bool> paused,System.Random random)
        {
            visited.Clear();
            bool changed=false;
            foreach(var player in players)
            {
                if(!player.connected || !areas.TryGetValue(player.level,out var entries) ||
                    !visited.Add(player.level) || paused(player.level))continue;
                double now=clock(player.level);
                var room=geometry(player.level);
                foreach(var entry in entries)
                {
                    var actor=world.Find(entry.caster);
                    if(actor==null)continue;
                    string focus=actor.attackBusy?actor.attackTarget:actor.target;
                    var visitor=string.IsNullOrEmpty(focus)?null:world.Find(focus);
                    if(visitor is not {player:true,connected:true,down:false,health:>0})visitor=null;
                    changed|=GuardTelekinesis.Step(world,actor,visitor,room,entry.boxes,now,random);
                }
            }
            return changed;
        }
    }
}
