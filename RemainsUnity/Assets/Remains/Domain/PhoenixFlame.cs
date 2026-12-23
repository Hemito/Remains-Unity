using System;
using UnityEngine;

namespace Remains.Domain
{
    // Weapon.shoot, flame=2. Traveled is the network clock at the initial speed.
    // Brake and lift are picked once per shot and are reproducible from its persistent ID.
    internal readonly struct PhoenixFlame
    {
        public const string Weapon="weapon:phoenix:grade:0";
        readonly float brake,lift;
        public PhoenixFlame(string id)
        {
            brake=100+40*(float)EquippedArmorProtection.Roll("phoenix-brake",id,Weapon);
            lift=(.2f+.2f*(float)EquippedArmorProtection.Roll("phoenix-lift",id,Weapon))/50;
        }

        public int Frames=>Mathf.CeilToInt(brake/7);
        public float Next(float distance,float speed)
        {
            int frame=Mathf.FloorToInt(distance*30/speed+.0001f);
            return (frame+1)*speed/30;
        }

        public Vector2 Offset(Vector2 direction,float speed,float distance)
        {
            // At most 20 original frames, including a partial final segment on contact.
            float frames=Mathf.Min(Frames,distance*30/speed);
            float step=speed/30,forward=0,vertical=0,dy=0;
            for(int i=0;i<frames;i++)
            {
                dy+=lift;
                if(forward*50>brake){step*=.9f;dy*=.9f;}
                float fraction=Mathf.Min(1,frames-i);
                forward+=step*fraction;
                vertical+=dy*fraction;
            }
            return direction*forward+Vector2.up*vertical;
        }
    }
}
