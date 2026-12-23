using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class GuardReliefChecks
    {
        public static void Run(WorldState source,ActorState player)
        {
            void Check(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException("Подкрепление МТН. "+detail);
            }
            int Count(params double[] values)
            {
                int i=0;
                return GuardRelief.Count(()=>values[i++]);
            }
            Check(Count(.9,.2,.4)==0 && Count(.9,.2,.5,0)==1 && Count(.9,.2,.5,.999)==3 &&
                Count(.9,.09,.999)==4 && Count(.5,.4,0)==2,"бюджет комнаты");
            var tower=FactoryContentSources.Require(source,"mtn").GetComponent<FactoryLevelRoot>();
            var markers=tower.Objects.Where(p=>p.Source.Type=="remains:obj:enspawn").ToArray();
            var sentries=tower.Objects.Where(p=>p.Room==markers[0].Room && GuardTelekinesis.Guard(source.Find(p.Id))).ToArray();
            Check(markers.Length==3 && sentries.Length==3,"состав встречи");
            var world=new WorldState {seed=source.seed,worldId=source.worldId,campaign=new CampaignState()};
            foreach(var p in sentries)
            {
                var actor=source.Find(p.Id).Copy();
                actor.creature=new NpcCreatureState {alicorn=new AlicornCombat {ready=true}};
                world.actors.Add(actor);
            }
            var visitor=player.Copy();
            visitor.level="mtn";
            visitor.Position=sentries[0].Position;
            var plan=new GuardGripPlan();
            GuardRelief Rebuild()=>GuardRelief.Prepare(world,tower,plan,Array.Empty<string>(),()=>0);
            var relief=Rebuild();
            Check(relief.Capacity==2,"ёмкость");
            var first=world.actors[0];
            var magic=first.creature.alicorn;
            var random=new System.Random(104);
            magic.Search(first,random);
            Check(magic.alertTicks==0,"спокойствие");
            first.perception.hasKnownPosition=true;
            magic.Search(first,random);
            int after=magic.alertTicks;
            Check(after>=1499 && after<=2099,"срок тревоги");
            first.target=visitor.id;
            magic.Search(first,random);
            Check(magic.alertTicks==after,"тревога во время боя");
            first.target=null;
            for(int i=0;i<after-1;i++)magic.Search(first,random);
            bool Step(bool pause=false)=>relief.Step(world,plan,new[]{visitor},_=>pause);
            Check(magic.alertTicks==1 && !Step(),"ранний вызов");
            magic.Search(first,random);
            Check(!Step(true) && Step() && !Step() && world.actors.Count==4,"пауза и первый вызов");
            var add=world.actors.Last();
            Check(markers.Any(m=>Vector2.Distance(m.Position,add.Position)<.001f) &&
                ActorTerrainMotion.IsClear(tower.Prepared.Physics,Anatomy.Movement(add),add.Position) &&
                GuardTelekinesis.Guard(add) && plan.Contains(add.level,add.id) && add.factoryEnemy!=null &&
                add.perception.securityAlert,"место и состояние вызванного охранника "+add.id+" "+add.Position);
            var arrival=add.creature.alicorn;
            var cloak=new AlicornCloak();
            Check(cloak.Sample(add,false,0)<.1f && arrival.Arriving(.5f) &&
                cloak.Sample(add,false,.5f)>.45f,"появление");
            world=StateJson.Copy(world);
            plan=new GuardGripPlan();
            relief=Rebuild();
            Check(plan.Contains("mtn",add.id) && !Step() && world.Find(add.id).creature.alicorn.Arriving(.5f) &&
                !world.Find(add.id).creature.alicorn.Arriving(.1f),"загрузка и повтор");
            world.actors[1].creature.alicorn.alertTicks=-1;
            world.actors[2].creature.alicorn.alertTicks=-1;
            visitor.level="hub";
            Check(!Step(),"нет игрока");
            visitor.level="mtn";
            Check(Step() && !Step() && world.actors.Count==5,"общий запас");
            Debug.Log($"GuardRelief PASS, {after+1} тактов, 3 точки, 2 вызова, пауза, загрузка, общий запас.");
        }
    }
}
