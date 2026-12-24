using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class UltraOrdnanceChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Вооружение Ультра-стража. "+detail);
        }

        static void CheckBursts(string level)
        {
            var world=new WorldState {campaign=new CampaignState(),trials=new() { [UltraOrdnance.Arena]=new TrialProgress() }};
            bool arena=level==UltraOrdnance.Arena;
            string bossId=arena?UltraOrdnance.ArenaBoss:CampaignKeys.Ultra;
            var boss=new ActorState {id=bossId,actorType="bossultra",owner="one",level=level,health=3600,
                creature=new NpcCreatureState {ultra=new UltraCombat()},target="one"};
            world.actors.Add(boss);
            foreach(string id in new[]{"one","two"})world.actors.Add(new ActorState {id=id,owner=id,actorType="pony",
                player=true,connected=true,health=100,level=boss.level,x=8,y=1});
            var random=new System.Random(104);
            var ids=new HashSet<string>();
            int rockets=0,clouds=0;
            bool Launch(AttackEvent shot)
            {
                Check(ids.Add(shot.id) && shot.attacker==bossId && shot.level==level && shot.speed>0,"Повтор или пустой снаряд "+shot.id);
                Check(Mathf.Approximately(shot.originY,boss.y+2.2f),"Высота пуска ракеты");
                if(shot.weapon==UltraOrdnance.Rocket)rockets++;
                else if(shot.weapon==UltraOrdnance.Gas)clouds++;
                else Check(false,"Неизвестный снаряд "+shot.weapon);
                return true;
            }
            int time=0;
            void Burst(UltraCombat.Attack kind)
            {
                var pilot=boss.creature.ultra;
                var victim=world.Find(boss.target);
                pilot.LockSight(victim);
                victim.x+=2;
                pilot.phase=UltraCombat.Phase.Burst;pilot.attack=kind;pilot.volley++;
                int duration=pilot.ticks=UltraCombat.Duration(kind,random);
                for(int tick=0;tick<=duration;tick++)
                {
                    if(tick==30)
                    {
                        world=StateJson.Copy(world);
                        boss=world.Find(bossId);
                        boss.target=boss.owner="two";
                        pilot=boss.creature.ultra;
                    }
                    pilot.ticks=duration-tick;
                    UltraOrdnance.Step(world,level,time/30d,Launch,random);
                    Check(!UltraOrdnance.Step(world,level,time/30d,Launch,random),"Второй пуск в один такт");
                    var plan=arena?world.trials[level].ultraOrdnance:world.campaign.ultraOrdnance;
                    if(kind!=UltraCombat.Attack.Plasma)
                        Check(plan.aimX==pilot.sightX && plan.aimY==pilot.sightY,"Залп догнал ушедшую с отметки цель");
                    time++;
                }
            }
            Burst(UltraCombat.Attack.Rockets);
            Burst(UltraCombat.Attack.Gas);
            Burst(UltraCombat.Attack.Grenades);
            Burst(UltraCombat.Attack.Plasma);
            Check(rockets==7 && clouds==1 && world.grenades.Count==9,
                $"Ракет {rockets}, газовых {clouds}, гранат {world.grenades.Count}");
            bool up=false,down=false;
            foreach(var bomb in world.grenades)
            {
                Check(!bomb.attached && ids.Add(bomb.id) && bomb.weapon==UltraOrdnance.Grenade,"Повтор или прилипание "+bomb.id);
                Check(Mathf.Approximately(bomb.y,boss.y+2.2f),"Высота броска");
                if(bomb.vy>1)up=true;
                if(bomb.vy< -1)down=true;
            }
            Check(up && down,"Гранаты не вращаются");
            Check((world.campaign.ultraOrdnance==null)==arena &&
                (world.trials[UltraOrdnance.Arena].ultraOrdnance!=null)==arena,"Общий залп двух комнат "+level);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();
            var rocket=WeaponCatalog.Get(UltraOrdnance.Rocket);
            var gas=WeaponCatalog.Get(UltraOrdnance.Gas);
            var grenade=WeaponCatalog.Get(UltraOrdnance.Grenade);
            Check(rocket.damage==50 && WeaponCatalog.Get(rocket.impactBlast).damage==100 &&
                Mathf.Approximately(rocket.flightAcceleration,12.6f),"Урон или ускорение ракеты");
            Check(gas.impactBlast==GasPulse.Ultra && WeaponCatalog.Get(gas.impactBlast).damage==20 &&
                Mathf.Approximately(gas.flightAcceleration,18f),"Профиль газовой ракеты");
            Check(grenade.damage==140 && grenade.wallBlockDamage==300 && grenade.grenadeFuseSeconds==2.5f &&
                grenade.range==4 && grenade.cooldown==.5f,"Профиль плазменной гранаты");
            CheckBursts(UltraOrdnance.Level);
            CheckBursts(UltraOrdnance.Arena);
            var pulse=new GasPulse {impact=new AttackEvent {id="gas-impact",weapon=gas.impactBlast}};
            for(int i=0;i<12;i++)
                Check(pulse.Take(i/3d) is {} attack && GasPulse.Cloud(attack),"Нет облака "+i);
            Check(pulse.Take(10)==null,"Лишний импульс газа");
            Debug.Log("UltraOrdnance PASS, семь ракет, газ на 12 импульсов, девять гранат, загрузка, два игрока.");
        }
    }
}
