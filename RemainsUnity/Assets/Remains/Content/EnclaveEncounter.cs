using System;
using System.Collections.Generic;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    internal sealed class EnclaveEncounter
    {
        public const string Level=EnclaveBattle.Story;
        readonly string level;
        EnclaveEncounter(string level){this.level=level;}
        readonly string[] pilots=new string[3],covers=new string[6];
        readonly System.Random random=new();
        Rect bounds;
        double? previous;
        public static bool Cover(FactoryPlacedObject placement)=>placement.Source.Type=="remains:obj:door3" &&
            placement.Source.Params.TryGetValue("inter",out string active) && active=="0" &&
            placement.Source.Params.TryGetValue("allid",out string id) && id.Length==2 && id[0]=='a' && id[1]>='1' && id[1]<='6';

        public static void Bind(FactoryLevelRoot root,WorldState world,TrialControls controls)
        {
            string level=root.Prepared.Level;
            if(world.campaign==null || !EnclaveBattle.Hangar(level))return;
            bool arena=level==EnclaveBattle.Arena;
            var group=new EnclaveEncounter(level);
            int found=0;
            foreach(var p in root.Objects)
            {
                if(p.Source.Type!="remains:obj:bossencl" || world.Find(p.Id) is not {} pilot)continue;
                int index=EnclaveWing.Number(pilot.actorType)-1;
                if(index<0 || group.pilots[index]!=null || p.Room.Cell.Mirror ||
                    index==2 && pilot.id!=(arena?EnclaveWing.ArenaStormhammer:EnclaveWing.Stormhammer) ||
                    !arena && p.Source.Params["name"]!=(index==0?"stormspear":index==1?"stormblade":"stormhammer"))
                    throw new FormatException("Неизвестный состав тройки Анклава "+p.Id);
                group.pilots[index]=p.Id;
                var area=root.Prepared.Physics.BoundsAt(p.Position);
                if(found++>0 && area!=group.bounds)throw new FormatException("Командир вне ангара "+p.Id);
                group.bounds=area;
            }
            if(found==0)return;
            foreach(var p in root.Objects)
            {
                if(!Cover(p) || !group.bounds.Contains(p.Position))continue;
                int i=p.Source.Params["allid"][1]-'1';
                if(group.covers[i]!=null || world.FindDoor(p.Id)==null)
                    throw new FormatException("Ошибочная привязка укрытия "+p.Id);
                group.covers[i]=p.Id;
            }
            if(found!=3 || Array.IndexOf(group.covers,null)>=0)
                throw new FormatException($"Неполный ангар {level}, {found} командиров, двери {string.Join(",",group.covers)}.");
            if(arena)controls.ArenaWing=group;else controls.Wing=group;
        }

        public bool Step(WorldState world,IReadOnlyList<ActorState> players,double now)
        {
            bool active=false;
            foreach(var p in players)
                if(p.connected && !p.down && p.level==level && bounds.Contains(p.Position)){active=true;break;}
            if(!active){previous=null;return false;}
            int alive=0;
            for(int i=0;i<pilots.Length;i++)
                if(world.Find(pilots[i]) is {down:false,health:>0})alive|=1<<i;
            ref var current=ref EnclaveBattle.State(world,level);
            var state=current;
            if(alive==0)
            {
                if(state==null)return false;
                Apply(world,state,false,true,now);
                current=null;
                return true;
            }
            double elapsed=now-(previous??now);
            previous=now;
            bool start=state==null;
            state??=current=new EnclaveBattle();
            return state.Step(elapsed,alive,random,warn=>Apply(world,state,warn,false,now)) || start;
        }

        void Apply(WorldState world,EnclaveBattle state,bool warning,bool clear,double now)
        {
            for(int i=0;i<covers.Length;i++)
            {
                var door=world.FindDoor(covers[i]);
                if(door.Destroyed)continue;
                bool open=state.Opens(i);
                int signal=warning?(open?1:-1):0;
                long revision=door.revision;
                if(!warning && !clear && door.open!=open)TrialSwitch.SetOpen(world,door,open,now);
                if(door.coverSignal==signal)continue;
                door.coverSignal=signal;
                if(door.revision==revision){door.revision++;WorldChanges.Mark(world,door);}
            }
        }
    }
}
