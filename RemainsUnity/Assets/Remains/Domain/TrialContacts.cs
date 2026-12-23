using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // One rising edge for the entire party. A reload while standing in a sensor must not extend a door timer.
    internal sealed class TrialContacts
    {
        private readonly WorldState world;
        private readonly TrialProgress state;
        private readonly List<(string id,Rect bounds,Action<double> fire,Predicate<ActorState> eligible,MechanismButtonState area)> sensors=new();
        private readonly HashSet<string> touching=new(StringComparer.Ordinal);

        public TrialContacts(WorldState world,TrialProgress state) {this.world=world;this.state=state;}
        public void Add(string id,Rect bounds,Action<double> fire,Predicate<ActorState> eligible)=>sensors.Add((id,bounds,fire,eligible,null));
        public void AddArea(MechanismButtonState area)
        {
            var bounds=new Rect(area.x-area.areaWidth*.5f,area.y,area.areaWidth,area.areaHeight);
            sensors.Add((area.id,bounds,now=>TrialSwitch.Press(world,area,now),null,area));
        }

        bool Release(string id,MechanismButtonState area)
        {
            if(area==null)return state.occupiedSensors?.Remove(id)==true;
            if(!area.pressed)return false;
            area.pressed=false;
            area.Changed(world);
            return true;
        }
        public void Visit(ActorState actor,Rect body)
        {
            foreach(var sensor in sensors)
                if(sensor.bounds.Overlaps(body) && sensor.eligible?.Invoke(actor)!=false)touching.Add(sensor.id);
        }

        // A departure can release a contact between simulation steps. Never start a new timer here.
        public bool ReleaseVacated()
        {
            bool changed=false;
            foreach(var sensor in sensors)
                if(!touching.Contains(sensor.id))changed|=Release(sensor.id,sensor.area);
            touching.Clear();
            return changed;
        }

        public bool Step(double now)
        {
            bool changed=false;
            foreach(var sensor in sensors)
            {
                bool was=sensor.area?.pressed ?? (state.occupiedSensors?.Contains(sensor.id)==true);
                if(touching.Contains(sensor.id))
                {
                    if(was)continue;
                    sensor.fire(now);
                    if(sensor.area==null)(state.occupiedSensors??=new List<string>()).Add(sensor.id);
                }
                else
                {
                    if(!was)continue;
                    Release(sensor.id,sensor.area);
                }
                changed=true;
            }
            touching.Clear();
            return changed;
        }
    }
}
