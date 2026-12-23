using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // Commands are edges, not a per-tick signal. One visitor leaving cannot release an occupied plate.
    public static class LinkedTraps
    {
        // Recovery validation must also work before the weapon catalogue has loaded.
        internal static void Validate(HazardState hazard)
        {
            bool sensor=hazard.definition is "trigridge" or "trigplate";
            bool rack=hazard.definition=="damgren",gun=hazard.definition=="damshot";
            var state=hazard.launcher;
            if(sensor!=(hazard.targets!=null) || (rack || gun)!=(state!=null))
                throw new InvalidOperationException($"Неверная комплектация ловушки {hazard.id}, тип {hazard.definition}.");
            if(sensor)
            {
                string prefix=hazard.level+":";
                int roomEnd=hazard.id.Length>prefix.Length?hazard.id.IndexOf(':',prefix.Length):-1;
                if(!hazard.id.StartsWith(prefix,StringComparison.Ordinal) || roomEnd<=prefix.Length || hazard.targets.Length==0)
                    throw new InvalidOperationException("Нет комнаты или целей датчика "+hazard.id);
                string room=hazard.id.Substring(0,roomEnd+1);
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(var target in hazard.targets)
                    if(target==null || !target.StartsWith(room,StringComparison.Ordinal) || target==hazard.id || !seen.Add(target))
                        throw new InvalidOperationException($"Неверная связь датчика {hazard.id} с {target}.");
            }
            if(state!=null && (string.IsNullOrWhiteSpace(state.profile) || !double.IsFinite(state.nextAt) ||
                state.fired<0 || state.pending<0 || gun && state.direction is not (-1 or 1) ||
                rack && (state.direction!=0 || state.fired>3 || state.pending>3-state.fired)))
                throw new InvalidOperationException($"Неверная очередь ловушки {hazard.id}, оружие {state.profile}, выстрелов {state.fired}, осталось {state.pending}.");
        }

        public static bool Touches(HazardState sensor,ActorState actor,HazardDefinition profile,RoomLayout room)
        {
            if(sensor.closed || actor==null || actor.level!=sensor.level || !actor.player || !actor.connected ||
                actor.down || actor.health<=0 || !ActorPresence.IsPresent(actor))return false;
            int activation=ProgressionCatalog.Original.TrapActivation(actor);
            if(activation==0)return false;
            var body=InventorySource.BodyBounds(actor);
            if(profile.kind==HazardRules.Wire)
                return body.Overlaps(new Rect(sensor.x-.1f,sensor.y+.4f,.2f,.2f));
            float line=sensor.y+.02f;
            return profile.kind==HazardRules.Plate && activation>=2 && body.xMin<sensor.x+profile.width*.5f &&
                body.xMax>sensor.x-profile.width*.5f && body.yMin<line && body.yMax>line &&
                ActorTypes.Get(actor.actorType).bodyMassKg>=.5f*PropImpactRules.KgPerOriginalMass &&
                ActorTerrainMotion.Supported(room,Anatomy.Movement(actor),actor.Position);
        }

        public static bool Sample(HazardState sensor,HazardDefinition profile,IReadOnlyList<ActorState> players,RoomLayout room)
        {
            if(sensor.closed || sensor.occupied && profile.kind==HazardRules.Wire)return false;
            bool next=false;
            for(int i=0;i<players.Count;i++)
                if(Touches(sensor,players[i],profile,room)){next=true;break;}
            if(sensor.occupied==next)return false;
            sensor.occupied=next;
            return true;
        }

        static TrialPlateGun Gun(HazardState trap)
        {
            var state=trap.launcher;
            var emitter=new TrialEmitter {id=trap.id,profile=state.profile,x=trap.x,
                y=trap.y+HazardRules.Profile(trap).height*.5f,direction=state.direction};
            emitter.Validate(trap.id);
            return new TrialPlateGun(trap.level,state,emitter,trap.factoryEnemy?.enemyLevel??0);
        }

        public static int Remaining(HazardState device)=>(device.definition=="damgren"?3:Gun(device).Capacity)-device.launcher.fired;

        public static void Signal(WorldState world,HazardState sensor,Action<HazardState> explode)
        {
            foreach(string id in sensor.targets)Activate(world,sensor.id,sensor.level,id,explode);
        }

        internal static void Activate(WorldState world,string source,string level,string id,Action<HazardState> explode)
        {
            var device=world.hazards.Find(h=>h.id==id);
            if(device==null)return; // Already disarmed or spent.
            if(device.level!=level)throw new InvalidOperationException($"Связь ловушек между уровнями {source} и {id}.");
            if(device.definition=="damexpl1" && explode!=null){explode(device);return;}
            if(device.launcher==null)throw new InvalidOperationException($"Источник {source} связан с неподходящей целью {id}.");
            if(device.launcher.pending>0)return;
            if(device.definition=="damgren")device.launcher.pending=Remaining(device);
            else Gun(device).Trigger();
            WorldChanges.Mark(world,device);
        }

        // Each launched grenade is an ordinary saved flight. Only the time of the next shot belongs to the rack.
        public static bool Fire(WorldState world,HazardState device,double now,string owner,Action<AttackEvent> launch)
        {
            var state=device.launcher;
            if(state.pending<=0 || now<state.nextAt || string.IsNullOrEmpty(owner))return false;
            if(device.definition=="damshot")Gun(device).Step(now,owner,launch);
            else
            {
                var weapon=WeaponCatalog.Get(state.profile);
                float dx=UnityEngine.Random.Range(-.8f,.8f);
                float speed=Mathf.Min(weapon.grenadeMaxLaunchSpeed,Mathf.Abs(dx)*3);
                float angle=-Mathf.PI*.5f+dx*.3f/(speed+.00006f);
                world.grenades.Add(new GrenadeState {id=device.id+":drop:"+(++state.fired),weapon=state.profile,
                    owner=owner,level=device.level,attacker=device.id,generation=1,rotationVersion=1,
                    Position=device.Position,Velocity=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*speed,
                    remaining=45f/30,progressionDamageMultiplier=1+.05f*(device.factoryEnemy?.enemyLevel??0)});
                state.pending--;
                state.nextAt=now+1d/30;
            }
            WorldChanges.Mark(world,device);
            return true;
        }
    }
}
