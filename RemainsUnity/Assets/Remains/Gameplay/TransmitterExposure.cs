using System;
using System.Collections.Generic;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    // One room clock per listener. Snd.pshum takes the loudest signal, damage is per device.
    internal sealed class TransmitterExposure
    {
        private Rect room;
        private double age;
        public event Action<ActorState,float> Wave;
        public float Gain {get;private set;}
        public void Reset(){age=0;Gain=0;}

        public bool Step(WorldState world,ActorState player,Rect bounds,List<string> devices,float elapsed,
            Func<ActorState,string,string,float,bool> contact)
        {
            Gain=0;
            if(devices.Count==0 || player.down){Reset();return false;}
            if(room!=bounds){room=bounds;Reset();}
            if(!float.IsFinite(elapsed) || elapsed<=0)return false;
            // First pulse at entry, then one per elapsed second. Keep the fractional remainder.
            int pulses=(int)(Math.Ceiling(age+elapsed-1e-6)-Math.Ceiling(age-1e-6));
            // UnitTransmitter.control: frame 1 of every 15. Never replay a backlog of old visuals.
            bool emit=Math.Ceiling((age+elapsed)*2-1e-6)>Math.Ceiling(age*2-1e-6);
            age+=elapsed;
            float limit=Mathf.Min(1,(float)age*.5f);
            bool changed=false;
            foreach(string id in devices)
            {
                var device=world.Find(id);
                float signal=Transmitter.Signal(device,player,room,20);
                if(signal<=0)continue;
                float intensity=Mathf.Min(limit,signal);
                Gain=Mathf.Max(Gain,intensity);
                if(emit)Wave?.Invoke(device,intensity);
                if(pulses<=0)continue;
                float amount=Transmitter.Damage(device,player,room);
                if(amount<=0)continue;
                for(int i=0;i<pulses && !player.down;i++)
                    changed|=contact(player,"transmitter:"+id+":"+Guid.NewGuid().ToString("N"),DamageTypes.Necrotic,amount);
                if(player.down){Gain=0;break;}
            }
            return changed;
        }
    }
}
