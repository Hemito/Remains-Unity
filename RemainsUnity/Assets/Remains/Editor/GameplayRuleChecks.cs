using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class GameplayRuleChecks
    {
        private sealed class FixedDamage : IDamageRule {public float amount=7;public float Calculate(string weapon,float speed)=>amount;}
        private sealed class EarlyDown : IKnockdownRule {public bool ShouldEnter(KnockdownContext context)=>context.remainingHealth<95;}
        private sealed class CustomDefeat : IPartyDefeatRule
        {
            public bool invalid;
            public string Notice=>"Тестовое восстановление";
            public bool IsDefeated(IReadOnlyList<PartyMemberStatus> players)=>true;
            public DefeatRecovery Recovery(PartyMemberStatus member,int slot)=>new("factory:0",new Vector2(slot,2),invalid && slot==1?float.NaN:27,false);
        }
        public static void CheckHubRecovery()
        {
            Anatomy.Load();
            Content.WeaponCatalog.Load();
            var hub=RoomLayout.Load("hub");
            var world=new WorldState();
            for(int i=0;i<4;i++)
            {
                var member=new ActorState {id="pilot-"+i,player=true,connected=true};
                CharacterPlacement.SpawnInHub(member);
                CharacterPlacement.SeparateInHub(world,member,hub,world.actors);
                world.actors.Add(member);
            }
            void CheckPositions()
            {
                for(int i=0;i<world.actors.Count;i++)
                {
                    var pilot=world.actors[i];
                    Require(pilot.level=="hub" && RoomSupport.IsSupported(hub,pilot.Position) &&
                        ActorTerrainMotion.IsClear(hub,Anatomy.Movement(pilot),pilot.Position),"Нет места для "+pilot.id);
                    for(int j=0;j<i;j++)
                        Require(!InventorySource.BodyBounds(pilot).Overlaps(InventorySource.BodyBounds(world.actors[j])),
                            $"Пересечение тел у входа в лагерь {pilot.Position} и {world.actors[j].Position}");
                }
            }
            CheckPositions();
            var offline=world.actors[0];
            var marker=offline.Position;
            offline.connected=false;
            foreach(var pilot in world.actors)
            {
                if(!pilot.connected)continue;
                pilot.level="thunder";
                pilot.flightActive=pilot.down=true;
                pilot.health=0;
                pilot.Position=new Vector2(181,42);
            }
            world.campaign=new CampaignState();
            void Shot(string id,string level,bool finished=false)
            {
                world.projectiles.Add(new ProjectileState {launch=new AttackEvent {id=id,level=level},finished=finished});
                world.completedTransactions.Add("projectile:"+id);
            }
            Shot("incoming",ThunderBoarding.Level);
            Shot("recorded",ThunderBoarding.Level,true);
            Shot("other","factory:0");
            world.actors[1].down=false;
            world.actors[1].health=20;
            Require(!PartyRules.ResolveDefeat(world,null,out var pilots) && pilots==null && world.projectiles.Count==3,
                "Поражение или отмена залпа при живом напарнике");
            world.actors[1].down=true;
            world.actors[1].health=0;
            world.actors[2].level="factory:0";
            Require(PartyRules.ResolveDefeat(world,null,out pilots) && pilots is {Count:2} &&
                pilots.Contains(world.actors[1]) && pilots.Contains(world.actors[3]),"Поражение лётчиков");
            CheckPositions();
            Require(world.projectiles.Count==2 && world.projectiles.TrueForAll(f=>f.launch.id!="incoming") &&
                world.completedTransactions.Contains("projectile:recorded") && world.completedTransactions.Contains("projectile:other") &&
                !world.completedTransactions.Contains("projectile:incoming"),"Неверная отмена залпа после поражения");
            Require(offline.Position==marker && offline.lifecycleSequence==0,"Сдвинуто отключённое тело");
            foreach(var pilot in world.actors)
                if(pilot.connected)Require(pilot.health==1 && !pilot.down && !pilot.flightActive &&
                    pilot.lifecycleSequence==1,"Неверное восстановление "+pilot.id);
            Debug.Log("HubRecovery PASS "+string.Join(", ",world.actors.ConvertAll(a=>a.Position.ToString("F2"))));
            var sky=new RoomLayout {id="thunder",openSky=true,left=0,right=16,top=10,
                platforms=System.Array.Empty<RoomSurface>(),ladders=System.Array.Empty<RoomLadder>()};
            var start=new Vector2(8,4);
            foreach(var pilot in world.actors)
            {
                pilot.level=sky.id;
                pilot.Position=start;
                CharacterPlacement.Separate(world,pilot,sky,world.actors,2,preferLeft:false,preview:false);
                Require(pilot.y==start.y && sky.IsOpenSkyAt(pilot.Position) &&
                    world.actors.TrueForAll(p=>p==pilot || p.level!=sky.id || Mathf.Abs(p.x-pilot.x)>=1.99f),
                    "Пересечение пилотов при вылете "+pilot.Position);
            }
            Debug.Log("FlightPlacement PASS "+string.Join(", ",world.actors.ConvertAll(a=>a.Position.ToString("F2"))));
        }

        public static void Run()
        {
            CheckHubRecovery();
            var timer=new SimulationTimer();timer.Restart(.5f);timer.Advance(.2f);
            float remaining=timer.Remaining;
            for(int i=0;i<1000;i++) timer.Advance(0);
            Require(!timer.Ready && timer.Remaining==remaining,"Нулевой шаг не расходует задержку оружия");
            timer.Advance(.31f);Require(timer.Ready && timer.Remaining==0,"Возобновление расходует только игровое время без отрицательного остатка");
            timer.Restart(.5f);
            try {timer.Advance(float.NaN);throw new Exception("Таймер принял NaN");} catch(ArgumentOutOfRangeException) {}
            Require(timer.Remaining==.5f,"Ошибка времени не меняет таймер");
            var target=new ActorState {id="friend",player=true};
            var direct=new AttackEvent {attacker="other",weapon="pistol",sourcePlayer=true,friendlyFireDecision=FriendlyFireDecision.Attacker};
            Require(FriendlyFireDecision.UsesAttacker(direct,target),"Прямое попадание игрока по союзнику может решать атакующий");
            direct.weapon="grenade";Require(!FriendlyFireDecision.UsesAttacker(direct,target),"Граната всегда остаётся решением пострадавшего");
            direct.weapon="pistol";direct.sourcePlayer=false;Require(!FriendlyFireDecision.UsesAttacker(direct,target),"NPC не получает право решать попадание по игроку");
            Require(StateJson.FromJson<WorldState>(StateJson.ToJson(new WorldState {friendlyFireDecision=FriendlyFireDecision.Attacker})).friendlyFireDecision==FriendlyFireDecision.Attacker,
                "Политика сохраняется в мире");
            var amount=new FixedDamage();var receiver=new DamageReceiver(amount,new EarlyDown());
            var actor=new ActorState {id="victim",player=true};
            var attack=new AttackEvent {id="hit",weapon="pistol",level=actor.level};
            Require(receiver.Apply(actor,attack,true) && actor.health==93 && actor.down,"Заменяемое правило нокдауна вызвано до нуля HP");
            Require(!receiver.Apply(actor,attack,true) && actor.health==93,"Дедупликация принадлежит обработчику, не моду");
            actor.down=false;attack.id="invalid";amount.amount=float.NaN;
            string before=StateJson.ToJson(actor);
            Reject(()=>receiver.Apply(actor,attack,true));Require(StateJson.ToJson(actor)==before,"Некорректный урон не меняет состояние");
            amount.amount=7;Require(receiver.Apply(actor,attack,true),"Ошибка не поглощает ID атаки");
            var world=new WorldState();actor.connected=true;world.actors.Add(actor);
            var second=new ActorState {id="second",player=true,connected=true,down=true};world.actors.Add(second);
            var offline=new ActorState {id="offline",player=true,down=true,health=18};world.actors.Add(offline);
            actor.injuries.Add(new InjuryState {id="test",periodicDamage=true});
            var policy=new CustomDefeat {invalid=true};before=StateJson.ToJson(world);
            Reject(()=>PartyRules.ResolveDefeat(world,policy));Require(StateJson.ToJson(world)==before,"Ошибка второго результата не применяет первый");
            policy.invalid=false;
            Require(PartyRules.ResolveDefeat(world,policy) && actor.health==27 && actor.level=="factory:0" && actor.injuries.Count==1 &&
                second.x==1 && offline.health==18 && offline.down,"Правило меняет место/HP/травмы, отключённое тело не затронуто");
            Debug.Log("GameplayRuleChecks PASS: замена урона/нокдауна/поражения, дедупликация и атомарная проверка результатов.");
        }
        private static void Require(bool value,string reason) {if(!value) throw new InvalidOperationException("GameplayRuleChecks: "+reason);}
        private static void Reject(Action action) {try {action();} catch(InvalidOperationException) {return;}throw new Exception("Ожидалась ошибка правила.");}
    }
}
