using System;
using UnityEngine;

namespace Remains.Domain
{
    // UnitScythe.control/run. Сообщения о позе могут теряться. При смене владельца
    // восстанавливаем траекторию по часам комнаты, без накопления ошибки координат.
    [Serializable]
    public sealed class ScytheFlight
    {
        public const string Type="scythe";
        public const int Count=6;
        public int orbit,bossLevel;
        public double start;
        public float x,y,dx,dy;
        public string victim;
        public static float Rotation(float seconds)
        {
            float t=Mathf.Max(0,seconds*30),ramp=Mathf.Min(t,60);
            return -.25f*ramp*(ramp+1)-30*(t-ramp);
        }
        public bool Move(ActorState blade,ActorState boss,Rect arena,double now,out bool armed)
        {
            float t=(float)Math.Max(0,(now-start)*30);
            armed=t>60;
            Vector2 point;
            if(orbit>=0)
            {
                if(boss is not {health:>0,down:false})return false;
                float angle=t*.05f+Mathf.PI*2*orbit/Count;
                point=boss.Position+Vector2.up*(Anatomy.Movement(boss).height*.5f)
                    +new Vector2(-Mathf.Sin(angle),Mathf.Cos(angle))*4;
            }
            else
            {
                // Сумма скоростей 1,5 × 1,05^k в пикселях при 30 Гц, 50 пикселей на метр.
                float travel=.63f*(Mathf.Pow(1.05f,Mathf.Min(100,t))-1);
                point=new Vector2(x+dx*travel,y+dy*travel);
                if(!arena.Contains(point))return false;
            }
            blade.Position=point;
            return true;
        }

        public AttackEvent Touch(ActorState blade,ActorState target,System.Random random)
        {
            if(blade.attackCooldown>0 || target is not {player:true,connected:true,down:false,health:>0} ||
                target.id!=victim || target.level!=blade.level)return null;
            var hull=Anatomy.Movement(target);
            if(target.y>blade.y+1.2f || target.y+hull.height<blade.y)return null;
            var attack=NpcNaturalAttack.Touch(blade,target,NpcNaturalAttack.Variation(1,random));
            if(attack!=null)blade.attackCooldown=1;
            return attack;
        }
    }
}
