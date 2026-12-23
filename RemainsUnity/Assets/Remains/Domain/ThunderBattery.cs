using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // UnitThunderHead.putLoc, UnitThunderTurret. Upper/lower changes the housing, not the firing arc.
    [Serializable]
    public sealed class ThunderBattery
    {
        public readonly struct Mount
        {
            public readonly string weapon;
            public readonly int model;
            public readonly Vector2 offset;
            public readonly bool lower,shield;
            public Mount(int model,int x,int y,bool lower,bool shield=false)
            {
                this.model=model;this.lower=lower;this.shield=shield;
                weapon=Gun(model);
                offset=new Vector2(x*3,45-y*3)/ThunderFlight.Pixels;
            }
        }
        static readonly Mount[] Slots={
            new(1,-850,-340,false),new(1,-770,-340,false),new(1,-690,-340,false),
            new(2,-610,-340,false,true),new(2,-530,-340,false),new(3,370,-336,false),
            new(3,420,-336,false),new(3,470,-336,false),new(3,520,-336,false),
            new(4,750,-173,false),new(4,820,-173,false),new(4,890,-173,false,true),
            new(5,585,-17,false),new(5,-585,-17,false,true),new(6,710,-17,false),
            new(6,770,-17,false,true),new(1,420,402,true),new(1,500,402,true),
            new(2,580,402,true),new(2,660,402,true),new(2,740,402,true),
            new(3,-110,304,true,true),new(3,-60,304,true),new(4,-10,304,true),
            new(4,40,304,true),new(5,90,304,true),new(5,-470,470,true),
            new(6,-420,470,true),new(6,-370,470,true)
        };
        public static int Count=>Slots.Length;
        public static Mount At(int index)=>Slots[index];
        public static Vector2 Pivot(ActorState actor,int index)=>ThunderFlight.Center(actor)+Slots[index].offset*actor.creature.thunder.Scale;
        internal static string Gun(int model)=>$"weapon:ttweap{model}:grade:0";
        public static bool IsGun(string id)=>id!=null && id.StartsWith("weapon:ttweap",StringComparison.Ordinal);
        public float[] health,angle;
        public int[] wait,cooldown,ammo;
        public int destroyed;
        [NonSerialized] internal string aimedAt;
        [NonSerialized] internal Vector2 aimedPoint;

        public static ThunderBattery Start(System.Random random)
        {
            var b=new ThunderBattery{health=new float[Count],angle=new float[Count],wait=new int[Count],
                cooldown=new int[Count],ammo=new int[Count]};
            for(int i=0;i<Count;i++)
            {
                b.health[i]=Slots[i].shield?40000:4000;
                b.wait[i]=(int)Math.Floor(random.NextDouble()*100+.5);
                b.ammo[i]=WeaponCatalog.Get(Slots[i].weapon).magazineSize;
            }
            return b;
        }

        public static ActorState Target(ActorState ship,Rect sky,IReadOnlyList<ActorState> players)
        {
            Vector2 origin=ThunderFlight.Center(ship);
            ActorState best=null;
            float closest=float.PositiveInfinity;
            for(int i=0;i<players.Count;i++)
            {
                var player=players[i];
                if(!player.player || !player.connected || player.down || player.level!=ship.level || !sky.Contains(player.Position))continue;
                float d=(player.Position-origin).sqrMagnitude;
                if(d<closest){closest=d;best=player;}
            }
            return best;
        }

        public void Tick(ActorState actor,Rect sky,ActorState target,Action<ActorState,int> fire)
        {
            float scale=actor.creature.thunder.Scale,edge=200*scale/ThunderFlight.Pixels;
            var center=ThunderFlight.Center(actor);
            if(target!=null)
            {
                // Unit.setCel offsets the target by a quarter of its width towards its facing.
                var body=Anatomy.Movement(target);
                aimedPoint=target.Position+new Vector2(target.facing*body.width*.25f,body.height*.5f);
                aimedAt=target.id;
            }
            for(int i=0;i<Count;i++)
            {
                if(health[i]<=0)continue;
                if(cooldown[i]>0)cooldown[i]--;
                var mount=Slots[i];
                var pivot=center+mount.offset*scale;
                float y=pivot.y-.3f*scale;
                if(target==null || pivot.x<=sky.xMin+edge || pivot.x>=sky.xMax-edge ||
                    y<=sky.yMin+edge || y>=sky.yMax-edge)continue;
                if(wait[i]>0){wait[i]--;continue;}
                Vector2 delta=aimedPoint-pivot;
                float turn=mount.model switch {1=>cooldown[i]>0 && cooldown[i]<=3?5:12,2=>10,3=>1.3f,4=>6,5=>10,6=>1,
                    _=>throw new InvalidOperationException("Неизвестный ствол Тандерхеда "+mount.model)};
                angle[i]=Mathf.MoveTowardsAngle(angle[i],Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg,turn);
                if(cooldown[i]>0)continue;
                var gun=WeaponCatalog.Get(mount.weapon);
                fire(actor,i);
                cooldown[i]=Mathf.RoundToInt(gun.cooldown*30);
                if(--ammo[i]==0)
                {
                    ammo[i]=gun.magazineSize;
                    // UnitThunderTurret.control sets reloadMult=1/head.reloadDiv.
                    // Weapon.step decrements reload on the tick attack reaches zero.
                    double ticks=Math.Round(gun.reloadSeconds*30);
                    cooldown[i]+=(int)Math.Floor(ticks/(1+destroyed*.1)+.5)-1;
                }
            }
        }

        public int First(ActorState actor,Rect sky,Vector2 start,Vector2 end,float radius,ref float nearest)
        {
            var center=ThunderFlight.Center(actor);
            int index=-1;
            float scale=actor.creature.thunder.Scale,half=.3f*scale;
            for(int i=0;i<Count;i++)
            {
                if(health[i]<=0)continue;
                var c=center+Slots[i].offset*scale;
                var rect=Rect.MinMaxRect(Mathf.Max(c.x-half,sky.xMin),Mathf.Max(c.y-half,sky.yMin),
                    Mathf.Min(c.x+half,sky.xMax),Mathf.Min(c.y+half,sky.yMax));
                if(rect.width<=0 || rect.height<=0 || SurfaceContact.Entry(rect,start,end,radius) is not float t || t>nearest)continue;
                nearest=t;index=i;
            }
            return index;
        }

        public bool Hit(ActorState actor,ThunderFlight flight,AttackEvent attack,float damage,float? blast)
        {
            if(blast.HasValue || !attack.sourcePlayer)return false;
            float fraction=flight.HullEntry(actor,attack.Origin,attack.End,attack.radius,attack.hullSample);
            int i=First(actor,flight.Sky,attack.Origin,attack.End,attack.radius,ref fraction);
            if(i<0)return false;
            if(!Slots[i].shield)
            {
                health[i]=Mathf.Max(0,health[i]-damage);
                if(health[i]==0)destroyed++;
            }
            return true;
        }
    }
}
