using System;

namespace Remains.Domain
{
    // Body owner, same clock as breathing. The host starts or treats a dose at a lifecycle boundary.
    public static class PlayerPoison
    {
        public static void Treat(ActorState actor,int dose)
        {
            if(actor.poison==0) actor.poisonElapsed=0;
            actor.poison=Math.Max(0,actor.poison-dose);
            if(actor.poison==0) actor.poisonElapsed=0;
        }

        public static bool Intoxicated(ActorState actor)=>
            actor.progression?.stimulants?.effects.Exists(e=>e.id=="drunk" && e.rank==4)==true;

        public static bool Advance(ActorState actor,double seconds,DamageReceiver damage)
        {
            if(!float.IsFinite(actor.poison) || actor.poison<0 || !double.IsFinite(actor.poisonElapsed) ||
               actor.poisonElapsed<0 || actor.poisonElapsed>=1 || !double.IsFinite(seconds) || seconds<0)
                throw new InvalidOperationException($"Некорректное отравление {actor.id}, доза {actor.poison}, время {actor.poisonElapsed}, шаг {seconds}.");
            bool severe=Intoxicated(actor);
            if(!actor.player || actor.down || actor.health<=0)return false;
            if(actor.poison==0 && !severe){actor.poisonElapsed=0;return false;}
            actor.poisonElapsed+=seconds;
            if(actor.poisonElapsed<1) return false;
            while(actor.poisonElapsed>=1 && (actor.poison>0 || severe) && !actor.down)
            {
                actor.poisonElapsed--;
                float loss=MathF.Sqrt(actor.poison);
                // Стандартная сложность. Округление устраняет лишний тик при исчерпании дозы.
                actor.poison=Math.Max(0,MathF.Round(actor.poison-.2f,4));
                if(loss>0) damage.PoisonTick(actor,loss);
                if(severe && !actor.down) damage.PoisonTick(actor,Content.StimulantCatalog.Original.alcoholDamage);
            }
            if(actor.poison==0 && !severe || actor.down) actor.poisonElapsed=0;
            return true;
        }
    }
}
