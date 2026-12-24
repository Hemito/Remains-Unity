using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // Rebuilt only on room installation or host recovery. Projectiles use accepted travel, never a client button ID.
    public sealed class TrialControls
    {
        sealed class Controls
        {
            public readonly List<MechanismButtonState> hits=new(),timers=new();
            public readonly List<DoorState> doors=new(),exitDoors=new();
            public TrialProgress waves,nursery;
            public ContainerState safe;
            public HiddenSafe painting;
            public SpectreState spectre;
            public Action breach;
            public Func<double,bool> alarm;
            public Func<WorldState,double,bool> support;
            public TrialContacts contacts;
            public readonly List<TrialPlateGun> guns=new();
            public string owner;
        }
        readonly Dictionary<string,(float maxHealth,string[] doors)> wards=new(StringComparer.Ordinal);

        readonly Dictionary<string,string> defeatLocks=new(StringComparer.Ordinal);

        readonly Dictionary<string,string[]> defeatFields=new(StringComparer.Ordinal);

        internal void BindDefeatOpen(ActorState actor,string[] doors)
        {
            foreach(string id in doors)
                if(world.FindDoor(id)?.level!=actor.level)
                    throw new InvalidOperationException($"Нет поля {id} для команды open при гибели {actor.id}.");
            defeatFields.Add(actor.id,doors);
            OnActorChanged(actor);
        }

        internal void BindDefeatUnlock(ActorState actor,string door)
        {
            if(world.FindDoor(door)?.level!=actor.level)
                throw new InvalidOperationException($"Нет двери {door} для команды unlock при гибели {actor.id}.");
            defeatLocks.Add(actor.id,door);
            OnActorChanged(actor);
        }

        internal bool OnActorChanged(ActorState actor)
        {
            if(ZombieRevival.Pending(actor) || MachineDestruction.Pending(actor)) return false;
            Supply?.Defeated(actor);
            bool changed=ReleaseFields(actor);
            if(actor.level=="surf")changed|=SurfaceIntroduction.Observe(world.campaign,actor);
            if(actor.health<=0 && defeatFields.Remove(actor.id,out var fields))
                foreach(string id in fields)
                {
                    var field=world.FindDoor(id);
                    if(field.open || field.Destroyed)continue;
                    TrialSwitch.SetOpen(world,field,true,0);
                    changed=true;
                }
            if(actor.health<=0 && defeatLocks.Remove(actor.id,out string door))
                changed|=TrialSwitch.Unlock(world,world.FindDoor(door));
            return changed;
        }

        public void BindWard(ActorState guard,float maxHealth,string[] doors)
        {
            if(maxHealth<=0 || doors.Length==0)throw new InvalidOperationException("Не задана группа поля "+guard.id);
            wards.Add(guard.id,(maxHealth,doors));
            ReleaseFields(guard);
        }

        // UnitAlicorn: at exactly 70% the caster is still concentrating.
        public bool ReleaseFields(ActorState actor)
        {
            if(wards.Count==0 || !wards.TryGetValue(actor.id,out var ward) || actor.health>=ward.maxHealth*.7f)return false;
            wards.Remove(actor.id);
            if(actor.creature!=null)actor.creature.holdingField=false;
            WorldChanges.Mark(world,actor);
            foreach(string id in ward.doors)
            {
                var door=world.FindDoor(id);
                if(door.open || door.Destroyed)continue;
                TrialSwitch.SetOpen(world,door,true,0);
            }
            return true;
        }

        readonly Dictionary<string,Controls> levels=new(StringComparer.Ordinal);
        readonly Dictionary<string,List<(Rect area,Func<ActorState,bool> apply,Func<bool> enabled)>> entries=new(StringComparer.Ordinal);

        public event Action<string,string,Vector2,bool> LaserTriggered;
        public event Action<AttackEvent> Shot;
        internal void Laser(string id,string level,Vector2 origin,bool noise)=>LaserTriggered?.Invoke(id,level,origin,noise);

        internal void ArmAlarm(string level,Func<double,bool> fire)
        {
            if(!levels.TryGetValue(level,out var group))levels.Add(level,group=new Controls());
            if(group.alarm!=null)throw new InvalidOperationException("Две тревоги в испытании "+level);
            group.alarm=fire;
        }

        internal void BindSupport(string level,Func<WorldState,double,bool> support)
        {
            if(!levels.TryGetValue(level,out var group))levels.Add(level,group=new Controls());
            group.support=support;
        }

        internal void BindSpectre(string level,Action breach)
        {
            var group=levels[level];
            group.spectre=world.trials[level].spectre??throw new InvalidOperationException("Нет призрака "+level);
            group.breach=breach;
        }

        internal void AddGun(string level,TrialPlateGun gun)
        {
            if(!levels.TryGetValue(level,out var group))levels.Add(level,group=new Controls());
            group.guns.Add(gun);
        }

        public void OnContact(string level,string id,Rect bounds,Action<double> fire,Predicate<ActorState> eligible=null)
        {
            if(!levels.TryGetValue(level,out var group))levels.Add(level,group=new Controls());
            (group.contacts??=new TrialContacts(world,world.trials[level])).Add(id,bounds,fire,eligible);
        }

        public void OnEntry(string level,Rect area,Func<bool> apply,Func<bool> enabled=null)
            =>OnVisitorEntry(level,area,_=>apply(),enabled);

        internal void OnVisitorEntry(string level,Rect area,Func<ActorState,bool> apply,Func<bool> enabled=null)
        {
            if(!entries.TryGetValue(level,out var list))entries.Add(level,list=new());
            list.Add((area,apply,enabled));
        }

        readonly HashSet<string> active=new(StringComparer.Ordinal);
        internal Remains.Content.EnclaveEncounter Wing {get;set;}
        internal Remains.Content.EnclaveEncounter ArenaWing {get;set;}
        internal readonly GuardGripPlan GuardMagic=new();
        internal Remains.Content.GuardRelief Relief {get;set;}
        internal Remains.Content.FallsAlarm Falls {get;set;}
        internal readonly Dictionary<string,string[]> AlicornProps=new(StringComparer.Ordinal);
        internal readonly Dictionary<string,Vector2[]> MinistryMarkers=new(StringComparer.Ordinal);
        internal Remains.Content.DroneEncounter Drones {get;set;}
        internal Remains.Content.DroneEncounter ArenaDrones {get;set;}
        readonly WorldState world;
        internal CampaignSupply Supply {get;}
        public TrialControls(WorldState world,Predicate<DoorState> closeOnExit=null)
        {
            this.world=world;
            if(world.campaign!=null)Supply=new CampaignSupply(world);
            Controls At(string id)
            {
                if(!levels.TryGetValue(id,out var controls))levels.Add(id,controls=new Controls());
                return controls;
            }
            if(world.trials!=null)
                foreach(var pair in world.trials)
                {
                    if(pair.Key==AlicornFight.Arena)
                    {
                        pair.Value.grip?.ValidateBoss(AlicornFight.Practice);
                        pair.Value.blades?.Validate();
                    }
                    if(pair.Key==MinistryFight.Arena)
                    {
                        pair.Value.summons?.Validate(MinistryFight.Practice);
                        pair.Value.curses?.Validate();
                    }
                    if(pair.Value.cover!=null)At(pair.Key).painting=pair.Value.cover;
                    if(pair.Value.id==AwaySafe.Trial && !pair.Value.completed)
                    {
                        var safe=WorldProps.Find(world,AwaySafe.Key(pair.Key)) as ContainerState??
                            throw new InvalidOperationException("Нет сейфа в испытании "+pair.Key);
                        if(safe.retreat!=null)At(pair.Key).safe=safe;
                    }
                    if(pair.Value.wavesRemaining>0)At(pair.Key).waves=pair.Value;
                    if(pair.Value.nests.Count>0)At(pair.Key).nursery=pair.Value;
                }
            foreach(var button in world.mechanismButtons)
            {
                if(button.trial==null)continue;
                if(button.RepeatingContact && !button.removed)
                {
                    var group=At(button.level);
                    (group.contacts??=new TrialContacts(world,world.trials?.GetValueOrDefault(button.level))).AddArea(button);
                }
                if(button.trial.damageType!=null)At(button.level).hits.Add(button);
                if(button.trial.duration>0)At(button.level).timers.Add(button);
            }
            foreach(var door in world.doors)
            {
                if(door.closeDelay>0 || door.closeAt>0 || world.trials?.TryGetValue(door.level,out var trial)==true && trial.id=="generator")At(door.level).doors.Add(door);
                if(closeOnExit?.Invoke(door)==true)At(door.level).exitDoors.Add(door);
            }
        }

        // Called after an accepted transfer or disconnect, before publishing the shared world.
        public bool Leave(string level,IReadOnlyList<ActorState> players)
        {
            if(!levels.TryGetValue(level,out var group) || group.exitDoors.Count==0 && group.contacts==null)return false;
            bool occupied=false;
            foreach(var player in players)
            {
                if(!player.player || !player.connected || player.level!=level)continue;
                occupied=true;
                if(!player.down)group.contacts?.Visit(player,InventorySource.BodyBounds(player));
            }
            bool changed=group.contacts?.ReleaseVacated()==true;
            if(occupied)return changed;
            foreach(var door in group.exitDoors)changed|=TrialSwitch.CloseOnExit(world,door);
            return changed;
        }

        public bool Step(IReadOnlyList<ActorState> players,Func<string,double> clock,Func<string,TrialProgress,double,bool> advance=null,
            Func<string,TrialProgress,double,bool> hatch=null,Func<string,RoomLayout> geometry=null)
        {
            if(levels.Count==0 && entries.Count==0)return false;
            active.Clear();
            bool changed=false;
            for(int i=0;i<players.Count;i++)
            {
                var actor=players[i];
                if(!actor.player || !actor.connected)continue;
                // Check each visitor before deduplicating the room clock. A teammate can enter first.
                if(!actor.down && entries.TryGetValue(actor.level,out var zones))
                {
                    var body=InventorySource.BodyBounds(actor);
                    for(int j=zones.Count-1;j>=0;j--)
                    {
                        if(!zones[j].area.Overlaps(body) || zones[j].enabled?.Invoke()==false)continue;
                        changed|=zones[j].apply(actor);
                        zones.RemoveAt(j);
                    }
                    if(zones.Count==0)entries.Remove(actor.level);
                }
                if(!levels.TryGetValue(actor.level,out var group))continue;
                if(active.Add(actor.level) || string.IsNullOrEmpty(group.owner))group.owner=actor.owner;
                if(!actor.down && group.contacts!=null)group.contacts.Visit(actor,InventorySource.BodyBounds(actor));
            }
            foreach(string level in active)
            {
                var group=levels[level];
                double now=clock(level);
                if(group.spectre!=null)changed|=group.spectre.Advance(world,level,players,now,geometry,group.breach);
                if(group.painting!=null)changed|=group.painting.Step(world,now);
                if(group.safe!=null)
                {
                    changed|=AwaySafe.Step(world,group.safe,now);
                    if(group.safe.retreat==null)group.safe=null;
                }
                if(group.contacts!=null)changed|=group.contacts.Step(now);
                if(group.support!=null)changed|=group.support(world,now);
                if(group.alarm?.Invoke(now)==true){group.alarm=null;changed=true;}
                foreach(var gun in group.guns)gun.Step(now,group.owner,Shot);
                if(group.nursery!=null && hatch!=null)changed|=hatch(level,group.nursery,now);
                if(group.waves is {wavesStarted:true,wavesRemaining:>0} state && now>=state.nextWaveAt && advance!=null)
                    changed|=advance(level,state,now);
                foreach(var button in group.timers)changed|=TrialSwitch.Expire(world,button,now);
                foreach(var door in group.doors)changed|=TrialSwitch.Close(world,door,now);
            }
            return changed;
        }

        // Non-trial knop2 sends "open" again if the player closed the linked door by hand.
        bool CanTrigger(MechanismButtonState button)
        {
            if(!button.pressed)return true;
            if(!button.trial.manual || button.trial.action!="open" || world.trials?.ContainsKey(button.level)==true)
                return false;
            foreach(string id in button.doors)
                if(world.FindDoor(id) is {definition:"door3",Blocks:true,CanInteract:true})return true;
            return false;
        }

        public bool Flight(string level,Vector2 start,Vector2 end,string type,RoomLayout room,double now)
        {
            if(!levels.TryGetValue(level,out var group) || start==end)return false;
            bool changed=false;
            foreach(var button in group.hits)
            {
                var control=button.trial;
                if(button.removed || !control.Accepts(type))continue;
                var enter=SurfaceContact.Entry(control.Bounds(button,now),start,end);
                if(!enter.HasValue || !CanTrigger(button) || ShotObstacles.Limit(room,start,end)<enter.Value)continue;
                TrialSwitch.Press(world,button,now);
                changed=true;
            }
            return changed;
        }
        public bool HasTargets(string level)=>levels.TryGetValue(level,out var group) && group.hits.Count>0;
        public bool Blast(string level,Vector2 center,float radius,string type,GrenadeCoverVolume[] cover,double now)
        {
            if(!levels.TryGetValue(level,out var group))return false;
            bool changed=false;
            foreach(var button in group.hits)
            {
                var control=button.trial;
                if(button.removed || !control.Accepts(type))continue;
                var bounds=control.Bounds(button,now);
                var target=new Vector2(Mathf.Clamp(center.x,bounds.xMin,bounds.xMax),Mathf.Clamp(center.y,bounds.yMin,bounds.yMax));
                if(Vector2.Distance(center,target)>=radius || !CanTrigger(button) || !GrenadeRules.BlastClear(cover,center,target))continue;
                TrialSwitch.Press(world,button,now);
                changed=true;
            }
            return changed;
        }
    }
}
