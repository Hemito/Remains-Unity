using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class NecromancerChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Мчави. "+detail);
        }

        public static void Run(WorldState source,ActorState original)
        {
            void Effect(string key,int rows,int columns,int w,int h,Vector2 pivot,float scale)
            {
                GameAssets.Load<Remains.Presentation.ExplosionVisual>("Presentation/"+key).Validate();
                var clip=GameAssets.Load<ExplosionAnimationAsset>("Presentation/"+key+"Animation").CreateArtwork();
                Check(clip.frames.Length==rows*columns && clip.framesPerSecond==30,key);
                for(int i=0;i<clip.frames.Length;i++)
                {
                    var frame=clip.frames[i];
                    Check(frame.name==(i+1).ToString() && frame.pixelsPerUnit==scale &&
                        frame.rect==new Rect(i%columns*w,i/columns*h,w,h) &&
                        Vector2.Distance(frame.pivot,pivot)<.01f,"Кадр "+key+" "+i);
                }
            }
            Effect("NecroCast",6,5,202,202,new Vector2(101,101),50);
            Effect("NecroRise",12,10,357,332,new Vector2(285.3f*.625f,332-264.85f*.625f),31.25f);
            Effect("NecroBlast",6,5,742,648,new Vector2(370.6f,324.05f),50);
            CurseEffectChecks.Run();
            MinistrySummonChecks.Run(source);
            var room=FactoryContentSources.Require(source,original.level).GetComponent<FactoryLevelRoot>().Prepared.Physics;
            MinistryGlyphChecks.Run(source,room);
            var boss=StateJson.Copy(original);
            var target=new ActorState {id="visitor",actorType="pony",player=true,connected=true,level=boss.level,
                health=100,Position=boss.Position+Vector2.right*1.6f};
            var random=new System.Random(104);
            var mind=(boss.creature??=new NpcCreatureState()).necromancer=new NecromancerCombat();
            var observer=StateJson.Copy(boss);
            observer.facing=1;
            var senses=new NpcPerception(ActorTypes.Get(observer.actorType).perception);
            target.Position=observer.Position+Vector2.left*4;
            Check(senses.CanSee(observer,target,(_,_)=>true) && !senses.CanSee(observer,target,(_,_)=>false),
                "Обзор позади и преграда");
            target.Position=observer.Position+Vector2.left*15;
            Check(!senses.CanSee(observer,target,(_,_)=>true,_=>0),"Обзор в темноте");
            target.Position=observer.Position+Vector2.left*22;
            Check(!senses.CanSee(observer,target,(_,_)=>true),"Дальность обзора");
            var runner=observer.creature.necromancer;
            runner.phase=NecromancerCombat.Phase.Running;
            runner.direction=1;
            runner.TurnFromWall(observer,0);
            Check(runner.direction==1,"Разворот без контакта");
            runner.TurnFromWall(observer,3);
            Check(runner.direction==-1 && observer.facing==-1,"Разворот у правой стены");
            runner.TurnFromWall(observer,-3);
            Check(runner.direction==1 && observer.facing==1,"Разворот у левой стены");
            target.Position=boss.Position+Vector2.right*1.6f;
            const string spell=NecromancerCombat.Bolt;
            Check(!CreatureSpells.Active(new CampaignState(),boss,spell) && CreatureSpells.Active(source.campaign,boss,spell)
                && !CreatureSpells.Allows(target,spell) && !CreatureSpells.Allows(boss,AlicornCombat.Lightning),"Допуск по диалогу и типу");
            int shots=0,last=-6;
            var definition=WeaponCatalog.Get(spell);
            for(int t=0;t<1000;t++)
            {
                if(!mind.Step(boss,target,1f/30,random,out _,out _))continue;
                Check(t-last>=6 && mind.phase==NecromancerCombat.Phase.Burst && mind.ticks<120,"Темп серии "+t);
                last=t;
                var shot=CreatureSpells.Shot(boss,target,spell,room);
                Check(shot!=null,"Нет выстрела "+boss.Position+" → "+target.Position);
                shot.sourceOwner="owner";
                RangedShotPreparation.ValidateOwner(shot,boss,"world",definition,new SmoothWeaponRecoilRule());
                ProjectileLaunch.PrepareOwnerLaunch(shot,definition,.5f,.5f);
                var copy=StateJson.Copy(shot);
                RangedShotPreparation.ValidateReceived(copy,"world");
                ProjectileLaunch.Create(copy,definition);
                if(++shots==6){boss=StateJson.Copy(boss);mind=boss.creature.necromancer;}
                if(shots==20)break;
            }
            Check(shots==20,"Серия "+shots);
            var damage=new DamageReceiver(new PrototypeDamageRule());
            float max=boss.health;
            int attempt=0;
            void Defend()
            {
                mind.phase=NecromancerCombat.Phase.Waiting;
                mind.defenseDelay=0;
                mind.attackDelay=350;
                float hp=boss.health;
                Check(damage.ApplyContact(boss,"hit:"+(++attempt),DamageTypes.Physical,200) && boss.health<hp &&
                    mind.phase==NecromancerCombat.Phase.Protect && mind.attackDelay<350,"Реакция на урон "+mind.nextWard);
                for(int i=0;i<31;i++)mind.Step(boss,target,1f/30,random,out _,out _);
            }
            Defend();
            Check(NecromancerCombat.Shadow(boss) && !new TelekinesisTarget(boss).Movable &&
                !damage.ApplyContact(boss,"shadow",DamageTypes.Physical,200),"Защита тенью");
            for(int i=0;i<250;i++)mind.Step(boss,target,1f/30,random,out _,out _);
            Check(!NecromancerCombat.Shadow(boss),"Зависшая тень");
            Defend();
            Check(mind.ward==NecromancerCombat.Ward.Invisible,"Невидимость");
            float before=boss.health;
            Defend();
            Check(boss.health>before && boss.health<=max && mind.nextWard==1,"Лечение");
            Defend();
            Check(damage.SelfDestruct(boss,"phase") && !boss.down && mind.ward==NecromancerCombat.Ward.None &&
                NecromancerCombat.Recovering(boss) && !mind.AdvanceRevival(1.5f) && mind.ticks==45,"Начало перехода");
            boss=StateJson.Copy(boss);
            mind=boss.creature.necromancer;
            Check(!mind.AdvanceRevival(44f/30) && mind.ticks==1 && !new TelekinesisTarget(boss).Movable &&
                !damage.ApplyContact(boss,"early",DamageTypes.Physical,200) && !damage.SelfDestruct(boss,"early-death"),
                "Защита между фазами после загрузки");
            Check(mind.AdvanceRevival(1f/30) && mind.ticks==10 && mind.phase==NecromancerCombat.Phase.Waiting,
                "Подъём после 90 кадров");
            Debug.Log($"Мчави PASS — {shots} выстрелов, сохранение внутри серии, тень, невидимость, лечение и смена фазы.");
        }
    }
}
