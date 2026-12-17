using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // One rising edge for the entire party. A reload while standing in a sensor must not extend a door timer.
    internal sealed class TrialContacts
    {
        private readonly TrialProgress state;
        private readonly List<(string id,Rect bounds,Action<double> fire,Predicate<ActorState> eligible)> sensors=new();
        private readonly HashSet<string> touching=new(StringComparer.Ordinal);

        public TrialContacts(TrialProgress state)=>this.state=state;
        public void Add(string id,Rect bounds,Action<double> fire,Predicate<ActorState> eligible)=>sensors.Add((id,bounds,fire,eligible));
        public void Visit(ActorState actor,Rect body)
        {
            foreach(var sensor in sensors)
                if(sensor.bounds.Overlaps(body) && sensor.eligible?.Invoke(actor)!=false)touching.Add(sensor.id);
        }

        // A departure can release a contact between simulation steps. Never start a new timer here.
        public bool ReleaseVacated()
        {
            bool changed=false;
            if(state.occupiedSensors!=null)
                foreach(var sensor in sensors)
                    if(!touching.Contains(sensor.id))changed|=state.occupiedSensors.Remove(sensor.id);
            touching.Clear();
            return changed;
        }

        public bool Step(double now)
        {
            bool changed=false;
            foreach(var sensor in sensors)
            {
                bool was=state.occupiedSensors?.Contains(sensor.id)==true;
                if(touching.Contains(sensor.id))
                {
                    if(was)continue;
                    sensor.fire(now);
                    (state.occupiedSensors??=new List<string>()).Add(sensor.id);
                }
                else
                {
                    if(!was)continue;
                    state.occupiedSensors.Remove(sensor.id);
                }
                changed=true;
            }
            touching.Clear();
            return changed;
        }
    }
}
