using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class AlicornGripChecks
    {
        sealed class Roll:System.Random
        {
            readonly double initial;
            int count;
            public Roll(double first)=>initial=first;
            public override double NextDouble()=>count++==0?initial:0;
        }
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Телекинез Супер-Аликорна. "+detail);
        }

        public static void Run(WorldState source,ActorState original,ActorState visitor,RoomLayout room)
        {
            var boxes=FactoryContentSources.CreateTrialControls(source).AlicornProps[original.level];
            Check(boxes!=null && boxes.Length>0,"Нет предметов в зале.");
            if(original.level==CampaignProgress.AlicornHall)GuardGripChecks.Run(source,visitor,room,boxes);
            var fight=AlicornFight.At(original.level);
            var boss=original.Copy();
            var hero=visitor.Copy();
            var origin=room.alicornArena.Value;
            var state=new WorldState {seed=source.seed,worldId=source.worldId,campaign=StateJson.Copy(source.campaign)};
            if(fight==AlicornFight.Practice)state.trials=new(){[fight.Level]=StateJson.Copy(source.trials[fight.Level])};
            boss.Position=origin+new Vector2(22.4f,6f);
            boss.facing=1;
            hero.owner="host";
            state.actors.Add(hero);
            state.actors.Add(boss);
            var mind=(boss.creature??=new NpcCreatureState()).alicorn=new AlicornCombat {ready=true,attack=3,phase=1};
            var random=new System.Random(104);
            void Advance()
            {
                mind.ticks=0;
                mind.Step(boss,room,true,1f/30,random,out _);
            }
            bool Step(double choice)=>AlicornGrip.Step(state,fight,new[]{hero},room,boxes,3,new Roll(choice));
            Advance();
            Check(mind.ticks==45 && mind.grabs==1 && Step(0) && !Step(0) && AlicornGrip.Valid(state,hero),"Начало захвата");
            ActorHoldRules.Reconcile(state,new[]{"host"},.05f);
            var start=hero.Position;
            ActorHoldMotion.Step(hero,room,1f/30,null,boss);
            Check(hero.x>start.x && hero.y>start.y,"Подъём "+start+" -> "+hero.Position);
            state=StateJson.Copy(state);
            hero=state.Find(visitor.id);
            boss=state.Find(original.id);
            mind=boss.creature.alicorn;
            Check(AlicornGrip.Valid(state,hero) && !Step(0),"Потерян захват после загрузки");
            Advance();
            Check(Step(0) && !Step(0) && hero.hold==null && hero.throwImpact!=null && hero.throwEpoch==hero.holdEpoch && hero.Velocity.x>7.2f,
                "Бросок игрока "+hero.Velocity);
            hero.throwImpact.Observe(new Vector2(12,0),true,false);
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            Check(ThrownBodyImpact.Resolve(hero,3.1,receiver) && hero.health<100 && !ThrownBodyImpact.Resolve(hero,3.1,receiver),"Урон о стену");
            float remaining=hero.health;
            hero.health=100;
            hero.down=false;
            var prop=StateJson.Copy(source.props.First(p=>p.definition=="bigbox" && boxes.Contains(p.id)));
            prop.x=origin.x+20;
            prop.y=origin.y+5;
            prop.owner="host";
            state.props.Add(prop);
            mind.phase=1;
            Advance();
            Check(Step(.9) && fight.CurrentGrip(state).box==prop.id,"Выбор ящика "+prop.id+" "+prop.Center+" из "+boxes.Length);
            var from=prop.Center;
            FreePropMotion.Step(state,"host",1f/30,_=>room,_=>false);
            Check(prop.Center.x>from.x && prop.Center.y>from.y,"Подъём ящика "+from+" -> "+prop.Center);
            Advance();
            Check(Step(.9) && !Step(.9) && prop.vx<0 && !prop.impactFriendlyPlayers,"Бросок ящика "+prop.vx);
            prop.held=true;
            mind.phase=1;
            Advance();
            Check(Step(.9) && fight.CurrentGrip(state).miss && !Step(0),"Подмена занятого ящика");
            mind.phase=1;
            Advance();
            Check(Step(0) && AlicornGrip.Valid(state,hero),"Повторный захват");
            Check(ActorHoldRules.Release(hero) && Step(0) && !Step(0) && hero.throwImpact==null,"Прерванный захват");
            mind.phase=1;
            Advance();
            Check(Step(0) && AlicornGrip.Valid(state,hero),"Захват перед сменой фазы");
            Check(CampaignBossLife.BeginSecondPhase(boss) && Step(0) && hero.hold==null && hero.throwImpact==null,"Смена фазы");
            mind.phase=1;
            Advance();
            Check(Step(0) && AlicornGrip.Valid(state,hero),"Захват во второй фазе");
            boss.down=true;
            Check(Step(0) && hero.hold==null && hero.throwImpact==null,"Бросок после гибели");
            Debug.Log($"Захват {fight.Level} PASS. Предметов {boxes.Length}, после удара осталось {remaining} ОЗ, бросок {prop.vx} м/с.");
        }
    }
}
