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
            public TrialContacts contacts;
            public readonly List<TrialPlateGun> guns=new();
            public string owner;
        }
        readonly Dictionary<string,Controls> levels=new(StringComparer.Ordinal);
        readonly Dictionary<string,List<(Rect area,Func<bool> apply,Func<bool> enabled)>> entries=new(StringComparer.Ordinal);

        public event Action<string,string,Vector2,bool> LaserTriggered;
        public event Action<AttackEvent> Shot;
        internal void Laser(string id,string level,Vector2 origin,bool noise)=>LaserTriggered?.Invoke(id,level,origin,noise);

        internal void AddGun(string level,TrialPlateGun gun)
        {
            if(!levels.TryGetValue(level,out var group))levels.Add(level,group=new Controls());
            group.guns.Add(gun);
        }

        public void OnContact(string level,string id,Rect bounds,Action<double> fire,Predicate<ActorState> eligible=null)
        {
            if(!levels.TryGetValue(level,out var group))levels.Add(level,group=new Controls());
            (group.contacts??=new TrialContacts(world.trials[level])).Add(id,bounds,fire,eligible);
        }

        public void OnEntry(string level,Rect area,Func<bool> apply,Func<bool> enabled=null)
        {
            if(!entries.TryGetValue(level,out var list))entries.Add(level,list=new());
            list.Add((area,apply,enabled));
        }

        readonly HashSet<string> active=new(StringComparer.Ordinal);
        readonly WorldState world;
        public TrialControls(WorldState world,Predicate<DoorState> closeOnExit=null)
        {
            this.world=world;
            Controls At(string id)
            {
                if(!levels.TryGetValue(id,out var controls))levels.Add(id,controls=new Controls());
                return controls;
            }
            if(world.trials!=null)
                foreach(var pair in world.trials)
                {
                    if(pair.Value.wavesRemaining>0)At(pair.Key).waves=pair.Value;
                    if(pair.Value.nests.Count>0)At(pair.Key).nursery=pair.Value;
                }
            foreach(var button in world.mechanismButtons)
            {
                if(button.trial==null)continue;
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
            Func<string,TrialProgress,double,bool> hatch=null)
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
                        changed|=zones[j].apply();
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
                if(group.contacts!=null)changed|=group.contacts.Step(now);
                foreach(var gun in group.guns)gun.Step(now,group.owner,Shot);
                if(group.nursery!=null && hatch!=null)changed|=hatch(level,group.nursery,now);
                if(group.waves is {wavesStarted:true,wavesRemaining:>0} state && now>=state.nextWaveAt && advance!=null)
                    changed|=advance(level,state,now);
                foreach(var button in group.timers)changed|=TrialSwitch.Expire(world,button,now);
                foreach(var door in group.doors)changed|=TrialSwitch.Close(world,door,now);
            }
            return changed;
        }

        public bool Flight(string level,Vector2 start,Vector2 end,string type,RoomLayout room,double now)
        {
            if(!levels.TryGetValue(level,out var group) || start==end)return false;
            bool changed=false;
            foreach(var button in group.hits)
            {
                var control=button.trial;
                if(button.removed || button.pressed || !control.Accepts(type))continue;
                var enter=SurfaceContact.Entry(control.Bounds(button),start,end);
                if(!enter.HasValue || ShotObstacles.Limit(room,start,end)<enter.Value)continue;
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
                if(button.removed || button.pressed || !control.Accepts(type))continue;
                var bounds=control.Bounds(button);
                var target=new Vector2(Mathf.Clamp(center.x,bounds.xMin,bounds.xMax),Mathf.Clamp(center.y,bounds.yMin,bounds.yMax));
                if(Vector2.Distance(center,target)>=radius || !GrenadeRules.BlastClear(cover,center,target))continue;
                TrialSwitch.Press(world,button,now);
                changed=true;
            }
            return changed;
        }
    }
}
