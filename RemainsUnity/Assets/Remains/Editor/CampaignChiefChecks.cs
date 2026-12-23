using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignChiefChecks
    {
        static void Check(bool valid,string reason)
        {
            if(!valid)throw new InvalidOperationException("Проверка главарей: "+reason);
        }

        static void CheckController(ActorState original,ActorTypeDefinition type)
        {
            var room=new RoomLayout {id="chief",left=-80,right=80,bottom=-1,top=20,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-80,y=-1,width=160,height=1}}};
            RoomSurfaces.Prepare(room);
            var boss=original.Copy();
            boss.Position=Vector2.zero;boss.facing=1;
            var target=new ActorState {id="player:check",player=true,connected=true,level=boss.level,health=100,x=6};
            var ai=new NpcRaiderController(MovementSettings.Load(),new System.Random(104));
            float speed=0;
            bool hit=false;
            for(int i=0;i<150;i++)
            {
                const float dt=1f/30;
                var intent=ai.Step(boss,type,target,true,room,dt);
                speed=Mathf.Max(speed,Mathf.Abs(boss.vx));
                if(intent.bodyHit>0 && ai.Touch(boss,type,target,room,intent.bodyHit)!=null)hit=true;
                ai.EndFrame(dt);
            }
            Check(speed>=10.79f && hit,$"таран {boss.actorType}, скорость {speed}, контакт {hit}");
            var state=boss.creature.chief;
            state.phase=ChiefCombat.Phase.Slam;state.remaining=30;
            for(int i=0;i<27;i++)
            {
                ai.Step(boss,type,target,true,room,1f/30);
                ActorPose.Advance(boss,1f/30);
            }
            Check(boss.pose=="bac" && boss.poseTime>.8f && state.quakes==1,"поза удара должна проигрываться без перезапуска");
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            try
            {
                foreach(string land in new[]{"nio","raiders",ChiefCombat.FlamerArena,ChiefCombat.CarbineArena})
                {
                    FactoryPreparation.CreateRegion(world,land);
                    string level=land=="nio"?"nio:back:1":land;
                    FactoryContentSources.Prepare(world,level);
                    var room=FactoryContentSources.Require(world,level);
                    var batch=RoomContentBatch.Read(room,level);
                    RoomContentInstaller.Apply(world,batch);
                    var root=room.GetComponent<FactoryLevelRoot>();
                    var boss=world.Find(ChiefCombat.Encounter(level));
                    var roster=root.Reinforcements;
                    Check(boss!=null && roster!=null && !roster.Step(world),"появление до боя "+land);
                    bool flamer=land=="nio" || level==ChiefCombat.FlamerArena;
                    Check(boss.actorType==(flamer?ChiefCombat.Flamer:ChiefCombat.Carbine),"оружие "+level);
                    if(!CampArena.IsLevel(level))
                    {
                        var legacy=StateJson.Copy(world);
                        var old=legacy.Find(boss.id);
                        old.actorType=old.anatomy=land=="nio"?"raider8-flamer":"slaver3-carbine";
                        old.health=17;
                        int count=old.inventory.Count;
                        RoomContentInstaller.Apply(legacy,batch);
                        Check(legacy.Find(old.id).health==17 && legacy.Find(old.id).inventory.Count==count,"старое сохранение "+land);
                    }
                    var profile=ActorTypes.Get(boss.actorType);
                    CheckController(boss,profile);
                    var s=profile.raider;
                    var random=new System.Random(104);
                    var brain=new ChiefCombat();
                    boss.creature=new NpcCreatureState {chief=brain};
                    var quake=new ChiefQuake();
                    var senses=new RaiderSenses(true,boss.Position+new Vector2(7,2),false,default);
                    int shots=0,runs=0,slams=0,calls=0;
                    for(int frame=0;frame<6000;frame++)
                    {
                        var decision=brain.Decide(boss,s,senses,0,false,true,random,false);
                        if(decision.shoot)shots++;
                        if(decision.run && decision.bodyHit>0)runs++;
                        if(brain.phase==ChiefCombat.Phase.Slam)
                        {
                            StanceAnimation.Select(boss,"idle",false);
                            Check(ActorPose.Clip(boss)=="bac","поза удара "+land);
                        }
                        if(quake.Sample(world,level,1f/30)!=Vector2.zero)slams++;
                        if(roster.Step(world))calls++;
                    }
                    Check(shots>0 && runs>0 && slams>0 && brain.quakes>=8,"неполный цикл "+land);
                    if(flamer)
                    {
                        Check(calls==0 && brain.drones==0,"огнемёт вызвал вертушку");
                        for(int i=1;i<=4;i++)
                        {
                            boss.health=(4-i)*boss.factoryEnemy.maxHealth/4;boss.damageSequence++;
                            bool reinforcement=i<4 || level!=ChiefCombat.FlamerArena;
                            Check(roster.Step(world)==reinforcement && !roster.Step(world),"порог здоровья "+i+" на "+level);
                            if(!reinforcement)continue;
                            if(i==1)
                            {
                                var skipped=StateJson.Copy(world);
                                skipped.Find(boss.id).health=1;
                                Check(!ChiefReinforcements.Prepare(skipped,root).Step(skipped),"повторный вызов после одного сильного удара");
                            }
                            calls++;
                        }
                    }
                    else Check(calls==8 && brain.drones==8,"ограничение числа вертушек");
                    var additions=world.actors.Where(a=>a.id.StartsWith(boss.id+":reinforcement:",StringComparison.Ordinal)).ToArray();
                    Check(additions.Length==calls,"размер подкрепления");
                    foreach(var npc in additions)
                    {
                        Check(ActorTerrainMotion.IsClear(root.Prepared.Physics,Anatomy.Movement(npc),npc.Position),"препятствие "+npc.id+" в "+npc.Position);
                        Check(flamer?npc.actorType.StartsWith("raider",StringComparison.Ordinal):npc.actorType=="vortex","тип "+npc.actorType);
                    }
                    var loaded=StateJson.Copy(world);
                    Check(loaded.Find(boss.id).creature.chief.quakes==brain.quakes &&
                        !ChiefReinforcements.Prepare(loaded,root).Step(loaded),"повтор после загрузки "+land);
                    Debug.Log($"CampaignChiefChecks PASS {land}, таран {runs}, запросы выстрела {shots}, удары {brain.quakes}, подкрепление {calls}");
                }
            }
            finally {FactoryContentSources.Clear();}
        }
    }
}
