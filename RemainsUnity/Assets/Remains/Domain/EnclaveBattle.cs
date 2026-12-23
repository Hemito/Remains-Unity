using System;

namespace Remains.Domain
{
    // One coordinator for the room, even when the three NPCs have different owners.
    [Serializable]
    public sealed class EnclaveBattle
    {
        public const string Story="comm:back:1",Arena="arena:bossencl";
        public static bool Hangar(string level)=>level is Story or Arena;
        internal static ref EnclaveBattle State(WorldState world,string level)
        {
            if(level==Story)return ref world.campaign.enclaveBattle;
            if(level==Arena)return ref world.trials[Arena].enclaveBattle;
            throw new ArgumentException("Нет ангара Анклава на уровне "+level);
        }

        public int shooter=1,fireTicks=100,coverTicks=150,closedMask;
        public double remainder;
        public bool MayFire(int pilot)=>shooter==pilot && fireTicks>45;
        public bool Opens(int door)=>(closedMask & (1<<door))==0;
        void Draw(Random random)
        {
            closedMask=0;
            // Coord.rndOpened draws three times with replacement.
            for(int i=0;i<3;i++)closedMask|=1<<random.Next(6);
        }

        public bool Step(double elapsed,int alive,Random random,Action<bool> cover)
        {
            if(elapsed<=0 || alive==0)return false;
            if(closedMask==0)Draw(random);
            bool changed=false;
            remainder+=elapsed*30;
            while(remainder>=1-1e-8)
            {
                remainder-=1;
                if(--fireTicks<=0)
                {
                    fireTicks=random.Next(150,210);
                    for(int i=0;i<3;i++)
                    {
                        shooter=shooter%3+1;
                        if((alive & (1<<(shooter-1)))!=0)break;
                    }
                    changed=true;
                }
                if(fireTicks==45)changed=true;
                if(--coverTicks==75){cover(true);changed=true;}
                if(coverTicks==0)
                {
                    cover(false);
                    coverTicks=300;
                    Draw(random);
                    changed=true;
                }
            }
            return changed;
        }
    }
}
