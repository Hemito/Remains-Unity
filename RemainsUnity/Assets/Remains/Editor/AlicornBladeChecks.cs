using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class AlicornBladeChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Лезвия Супер-Аликорна. "+detail);
        }

        public static void Run(WorldState source,ActorState original,ActorState visitor,RoomLayout room)
        {
            var random=new System.Random(104);
            var fight=AlicornFight.At(original.level);
            var boss=original.Copy();
            var hero=visitor.Copy();
            var origin=room.alicornArena.Value;
            boss.Position=AlicornCombat.Destination(origin,0);
            var bounds=room.BoundsAt(boss.Position);
            var state=new WorldState {seed=source.seed,worldId=source.worldId,campaign=StateJson.Copy(source.campaign)};
            if(fight==AlicornFight.Practice)state.trials=new(){[fight.Level]=StateJson.Copy(source.trials[fight.Level])};
            state.actors.Add(boss);
            state.actors.Add(hero);
            var mind=(boss.creature??=new NpcCreatureState()).alicorn=new AlicornCombat {ready=true,attack=4,phase=1};
            double now=0;
            bool Step()=>AlicornBlades.Step(state,fight,new[]{hero},room,now,random);
            Check(!Step(),"До призыва");
            Check(mind.Step(boss,room,true,1f/30,random,out _)==null && mind.ticks==20 && mind.Vanished,"Подготовка");
            for(int t=1;t<=141;t++)
            {
                now=t/30d;
                Check(mind.Step(boss,room,true,1f/30,random,out _)==null,"Выстрел при призыве");
                if(t==21)Check(mind.phase==3 && mind.ticks==120,"Начало серии");
                int count=state.actors.Count;
                bool added=Step();
                Check(added==(t is 50 or 80 or 110 or 140) && !Step() && state.actors.Count==count+(added?1:0),"Такт "+t);
            }
            Check(mind.emitted==4 && state.actors.Count==6,"Четыре лезвия в серии");
            var first=state.actors[2];
            Check(first.health==40 && ActorTypes.Get(first.actorType).DamageMultiplier(DamageTypes.Fire)==.1f,"Прочность и огонь");
            var flight=first.creature.scythe;
            Check(flight.Move(first,boss,bounds,flight.start+.5,out var armed) && !armed,"Приближение");
            var start=new Vector2(flight.x,flight.y);
            Check(Mathf.Abs(Vector2.Distance(start,first.Position)-.63f*(Mathf.Pow(1.05f,15)-1))<.001f,"Ускорение");
            flight.Move(first,boss,bounds,flight.start+2,out armed);
            Check(!armed && !flight.Move(first,boss,bounds,flight.start+4,out _),"Задержка и конец траектории");
            string previous=first.id;
            mind.emitted++;
            Check(Step() && state.actors.Count==6 && state.Find(previous).lifecycleSequence>first.lifecycleSequence,"Новая серия");
            Check(CampaignBossLife.BeginSecondPhase(boss) && !mind.Vanished && Step(),"Разрушение щита");
            state=StateJson.Copy(state);
            boss=state.Find(original.id);
            hero=state.Find(visitor.id);
            state.campaign.Validate();
            Check(!Step() && state.actors.Count==12,"Повтор кольца после загрузки");
            var blades=state.actors.Where(a=>a.creature?.scythe is {orbit:>=0}).ToArray();
            Check(blades.Length==6 && blades.All(a=>a.health==320),"Шесть усиленных лезвий");
            foreach(var blade in blades)
            {
                var path=blade.creature.scythe;
                Check(path.Move(blade,boss,bounds,now+2.1,out armed) && armed,"Включение контакта");
                var centre=boss.Position+Vector2.up*(Anatomy.Movement(boss).height*.5f);
                Check(Math.Abs(Vector2.Distance(centre,blade.Position)-4)<.001f,"Радиус кольца");
            }
            Check(Math.Abs(Vector2.Distance(blades[0].Position,blades[1].Position)-4)<.001f,"Разнос по окружности");
            var blade0=blades[0];
            hero.Position=blade0.Position;
            var strike=blade0.creature.scythe.Touch(blade0,hero,random);
            Check(strike!=null && blade0.creature.scythe.Touch(blade0,hero,random)==null,"Контакт");
            NpcNaturalAttack.ValidateEvent(strike,blade0);
            var hit=NpcNaturalAttack.Contacts(state,strike,room).Single(s=>s.id==hero.id);
            Check(hit.contact && hit.Matches(hero),"Геометрия касания "+blade0.Position);
            hero.health=500;
            strike.progressionDamageMultiplier=CoopSession.ProgressionAttackMultiplier(blade0,strike.weapon);
            Check(strike.progressionDamageMultiplier==1+.1f*boss.factoryEnemy.enemyLevel &&
                new DamageReceiver(new PrototypeDamageRule()).Apply(hero,strike,hit.contact) && hero.health<500,"Урон лезвием");
            boss.down=true;
            Check(!blade0.creature.scythe.Move(blade0,boss,bounds,now+3,out _),"Исчезновение кольца");
            Debug.Log($"Лезвия {fight.Level} PASS, четыре выпуска, смена поколения, шесть спутников, загрузка, урон {500-hero.health}.");
        }
    }
}
