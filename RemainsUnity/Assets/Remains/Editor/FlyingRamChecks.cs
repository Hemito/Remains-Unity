using System;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class FlyingRamChecks
    {
        public static void Run()
        {
            Anatomy.Load();ActorTypes.Load();
            const float dt=1f/30;
            var random=new System.Random(104);
            var victim=new ActorState {id="victim",level="arena",actorType="pony",player=true,connected=true,health=100};
            foreach(var type in new[]{"bossultra","bossencl1","bossencl2","bossencl3"})
            {
                void Check(bool value,string label)
                {
                    if(!value)throw new InvalidOperationException($"Таран {type}. {label}");
                }
                bool ultra=type=="bossultra";
                var boss=new ActorState {actorType=type,id=type,level="arena",health=100,creature=new NpcCreatureState()};
                if(ultra)boss.creature.ultra=new UltraCombat();
                else boss.creature.wing=new EnclaveFlight();
                var sounds=ActorTypes.Get(type).attackSounds;
                Check(sounds is {Length:1} && sounds[0]=="exported:sound:46" && AudioClipSource.Load(sounds[0])!=null,
                    "Звук физического удара hit_flesh");
                var data=NpcNaturalAttack.Definition(type);
                Check(data.damage==(ultra?12:45) && data.damageType==DamageTypes.Physical,$"Исходный урон {data.damage} ({data.damageType})");
                AttackEvent Tick()=>FlyingRam.Step(boss,victim,dt,random);
                victim.x=1;
                Check(Tick()==null,"Удар до начала атаки");
                if(ultra)boss.creature.ultra.phase=UltraCombat.Phase.Relocate;
                else boss.creature.wing.delay=0;
                victim.x=4;
                Check(Tick()==null,"Удар на расстоянии");
                victim.x=-1;
                var hit=Tick();
                Check(hit!=null && hit.naturalAttackTarget==victim.id && hit.naturalAttackVariation>=-.2f,"Нет полного удара");
                NpcNaturalAttack.ValidateEvent(hit,boss);
                boss=StateJson.Copy(boss);
                for(int i=1;i<30;i++)Check(Tick()==null,"Повтор до конца неуязвимости");
                Check(Tick()!=null,"Нет следующего удара");
                if(!ultra)continue;
                boss.creature.ultra.phase=UltraCombat.Phase.Burst;
                int hits=0;
                for(int i=0;i<600;i++)
                {
                    var weak=Tick();
                    if(weak==null)continue;
                    Check(weak.naturalAttackVariation<=-.4f,"Полный удар во время стрельбы");
                    hits++;
                }
                Check(hits>0 && hits<20,"Вероятность удара при стрельбе");
            }
            Debug.Log("FlyingRam PASS, Ультра-страж и три командира Анклава, перекрытие, задержка и сохранение.");
        }
    }
}
