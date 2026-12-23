using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    // Location.earthQuake(40) calls World.quake(40,10), then clamps each axis to 20 px.
    // Keep the displacement separate from follow motion, aiming and saved actor positions.
    internal sealed class ChiefQuake
    {
        readonly System.Random noise=new();
        int seen;
        float age;
        Vector2 pixels;
        bool tracking;

        public void Reset() {tracking=false;age=0;pixels=default;}
        public void Pulse(float strength)
        {
            if(strength<=0 || !float.IsFinite(strength))return;
            pixels=Vector2.Max(new Vector2(Mathf.Abs(pixels.x),Mathf.Abs(pixels.y)),
                new Vector2(Mathf.Min(20,strength),Mathf.Min(20,strength*.25f)));
            age=0;
        }
        public Vector2 Sample(WorldState world,string level,float dt)
        {
            var boss=world?.campaign!=null && ChiefCombat.Encounter(level) is {} id?world.Find(id):null;
            if(boss==null || boss.level!=level || boss.down)tracking=false;
            else
            {
                int sequence=boss.creature?.chief?.quakes??0;
                if(tracking && sequence>seen)Pulse(40);
                tracking=true;seen=sequence;
            }
            if(pixels==Vector2.zero)return default;
            age+=Mathf.Clamp(dt,0,.2f);
            while(age>=RaiderBrain.FrameSeconds)
            {
                age-=RaiderBrain.FrameSeconds;
                pixels=new Vector2(Damp(pixels.x),Damp(pixels.y));
            }
            return pixels*.02f;
        }
        float Damp(float value)
        {
            if(noise.NextDouble()>.2)value*=-.5f-.3f*(float)noise.NextDouble();
            return Mathf.Abs(value)<1?0:value;
        }
    }
}
