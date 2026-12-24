using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class CampaignMeetingChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Постановка встречи. "+detail);
        }

        internal static void Advance(WorldState world,ActorState actor,string script)
        {
            var (dialogue,end,turn,direction)=script switch
            {
                CampaignSearch.SharpArea=>(CampaignSearch.SharpDialogue,2,0,0),
                "maneStory1"=>("dialAlicorn1",4,0,0),
                "maneStory2"=>("dialAlicorn2",3,2,-1),
                Transmitter.IntroZone=>(Transmitter.Intro,2,0,0),
                "canterStory3"=>("dialMinst1",33,2,1),
                "rangerStory1"=>("dialRanger2",32,31,1),
                "rangerStory3"=>("dialRanger4",1,0,0),
                "covertStory"=>("dialVelvet1",2,0,0),
                "stablePi0"=>("dialMen1",3,2,1),
                "stablePi1"=>("roomLP",1,0,0),
                _=>(null,0,0,0)
            };
            if(dialogue==null)return;
            var state=world.campaign;
            var level=actor.level;
            var other=actor.Copy();other.id="second";
            bool immediate=script is "rangerStory3" or "stablePi1";
            string track=script is "stablePi0" or CampaignSearch.SharpArea or Transmitter.IntroZone?null:script is "stablePi1" or "covertStory"?"music_enc":"pre_1";
            Check((CampaignMeeting.Local(state,actor)==null)==immediate && CampaignMeeting.Local(state,other)==null,script+" участники");
            var room=FactoryContentSources.ListenerRoom(world,actor);
            Check(FactoryContentSources.SceneMusic(world,level,room)==(immediate?track:null),script+" начало музыки");
            Check(!FactoryContentSources.EnterCampaignArea(world,other,levelTime:0),script+" повторный вход");
            var start=StateJson.Copy(world);
            start.campaign.Validate();
            Check(FactoryContentSources.EnterCampaignArea(start,other,levelTime:2) &&
                CampaignProgress.Pending(start.campaign,level)==dialogue,script+" пропуск тактов или выход инициатора");
            start.campaign.Validate();
            if(direction!=0)
            {
                var fast=start.Find(actor.id);
                Check(fast.facing==direction && Mathf.Approximately(fast.vx-actor.vx,direction*1.8f) &&
                    fast.throwEpoch==actor.holdEpoch+1,$"{script} пропуск тактов при команде второго участника. Поворот {fast.facing}, скорость {actor.vx:R} → {fast.vx:R}, версия {actor.holdEpoch} → {fast.throwEpoch}");
                CheckTurnRecovery(world,actor,other,script,dialogue,direction,end);
            }
            var velocity=actor.Velocity;
            int previousEpoch=actor.throwEpoch,nextEpoch=actor.holdEpoch+1;
            int Sleeping()=>world.actors.Count(a=>a.level==level && a.creature?.dormantUntil=="dialAlicorn1");
            if(script=="maneStory1")Check(Sleeping()==3,"в зале до вступления");
            for(int i=1;i<=end;i++)
            {
                Check(CampaignProgress.Pending(state,level)==null && (immediate || CampaignMeeting.Local(state,actor)!=null),
                    script+" ранний диалог "+i);
                double now=i/30d;
                FactoryContentSources.EnterCampaignArea(world,actor,levelTime:now);
                Check(!FactoryContentSources.EnterCampaignArea(world,other,levelTime:now),script+" два шага в паузе");
                Check(FactoryContentSources.SceneMusic(world,level,room)==track,script+" нет музыки на такте "+i);
                if(direction!=0)
                {
                    if(i==turn)Check(actor.facing==direction && WorldChanges.IsMarked(world,actor),
                        script+" хост не опубликовал поворот инициатора");
                    actor.facing=other.facing=-direction;
                    CampaignMeeting.Turn(state,actor,dialogue);
                    CampaignMeeting.Turn(state,other,dialogue);
                    Check(actor.facing==(i>=turn?direction:-direction) && other.facing==-direction,script+" поворот "+i);
                    Check(actor.throwEpoch==(i>=turn?nextEpoch:previousEpoch) && actor.vy==velocity.y &&
                        Mathf.Approximately(actor.vx-velocity.x,i>=turn?direction*1.8f:0) &&
                        other.Velocity==velocity && other.throwEpoch==previousEpoch,script+" разовый импульс "+i);
                }
                if(script=="maneStory1")
                    Check(state.Done("storyMane",3)==(i>=2) && Sleeping()==(i>=3?0:3),"пробуждение "+i);
                if(script is "canterStory3" or CampaignSearch.SharpArea)
                {
                    bool sharp=script==CampaignSearch.SharpArea;
                    int at=sharp?1:3;
                    var focus=CampaignMeeting.Focus(state,actor,dialogue);
                    Check(focus.HasValue==(i>=at) && CampaignMeeting.Focus(state,other,dialogue)==null,"камера "+i);
                    if(i==at)
                    {
                        var saved=StateJson.Copy(world);
                        saved.campaign.Validate();
                        var boss=saved.Find(sharp?CampaignSearch.Sharp:CampaignProgress.Mchavi);
                        Check(focus==boss.Position,"координаты "+boss.id);
                        boss.x+=2;
                        Check(CampaignMeeting.Focus(saved.campaign,actor,null)==focus,"точка показа сместилась");
                        CameraFraming(actor,focus.Value);
                    }
                }
            }
            Check(CampaignProgress.Pending(state,level)==dialogue && CampaignMeeting.Local(state,actor)==null &&
                CampaignMeeting.Local(state,actor,dialogue)!=null,script+" показ и закрытие");
            state.Validate();
            Debug.Log($"CampaignMeeting PASS {script}, тактов {end}, поворот {direction}, загрузка и два участника.");
        }

        static void CheckTurnRecovery(WorldState world,ActorState actor,ActorState other,string script,
            string dialogue,int direction,int end)
        {
            var before=StateJson.Copy(world);
            var initiator=before.Find(actor.id);
            initiator.connected=false;
            Check(FactoryContentSources.EnterCampaignArea(before,other,levelTime:2) &&
                initiator.Velocity==actor.Velocity && initiator.throwEpoch==actor.throwEpoch,
                script+" импульс вышедшему участнику");

            before=StateJson.Copy(world);
            initiator=before.Find(actor.id);
            initiator.Velocity=new Vector2(-direction*.45f,.8f);
            var late=initiator.Copy();
            late.motionSequence+=4;
            Check(FactoryContentSources.EnterCampaignArea(before,other,levelTime:2) &&
                Mathf.Approximately(initiator.vx,direction*1.35f) && initiator.vy==.8f,
                script+" сложение скорости и импульса");
            var received=initiator.Copy();
            ActorHoldRules.PreserveNewerTarget(late,received);
            ActorMotionReplication.PreserveNewerMotion(late,received);
            Check(late.Velocity==initiator.Velocity && received.Velocity==initiator.Velocity &&
                late.throwEpoch==initiator.throwEpoch,script+" опоздавшая поза владельца");

            var floor=new RoomLayout {id="turn",left=-5,right=5,bottom=-1,top=4,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-5,y=-1,width=10,height=1}}};
            RoomSurfaces.Prepare(floor);
            var controller=new Gameplay.MovementController(floor);
            received.Position=Vector2.zero;
            received.vy=0;
            for(int i=0;i<12;i++)controller.Step(received,Vector2.zero,false,1f/60);
            Check(received.x*direction>0 && Mathf.Abs(received.x)<.1f && received.vx==0,
                $"{script} движение после поворота {received.x:R}, скорость {received.vx:R}");

            // Прежний хозяин уже выполнил команду. У нового на диске другая
            // скорость после торможения и всё ещё открыт тот же разговор.
            initiator.vx=0;
            var after=StateJson.Copy(before);
            var resumed=after.Find(actor.id);
            resumed.owner="successor";
            Check(!FactoryContentSources.EnterCampaignArea(after,resumed,levelTime:3),script+" повтор встречи после загрузки");
            CampaignMeeting.Turn(after.campaign,resumed,dialogue);
            Check(resumed.vx==0 && resumed.throwEpoch==initiator.throwEpoch &&
                CampaignMeeting.Find(after.campaign,resumed.level).tick==end,script+" повтор толчка после загрузки");
        }

        public static void CheckCommandPost()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            try
            {
                var level=CampaignProgress.CommandPost;
                FactoryPreparation.CreateRegion(world,"mbase");
                LevelTimeMigration.Prepare(world,new[]{level});
                FactoryContentSources.Prepare(world,level);
                var batch=RoomContentBatch.Read(FactoryContentSources.Require(world,level),level);
                RoomContentInstaller.Apply(world,batch);
                world.campaign.objectives["storyRanger"]=new(){1,8,2};
                var player=new ActorState {id="post-walker",level=level,player=true,connected=true,
                    health=100,progression=new CharacterProgression(),weapon="crowbar",Position=batch.travelPoints.Single(p=>p.destination=="mbase").Arrival};
                PlayerStarterInventory.Give(player);
                world.actors.Add(player);
                ColdSight(world,player);
            }
            finally{FactoryContentSources.Clear();}
        }

        internal static void ColdSight(WorldState world,ActorState player)
        {
            var level=player.level;
            var state=world.campaign;
            var cold=world.Find(CampaignProgress.ColdSight);
            Check(cold.weapon==OriginalWeaponIds.Runtime("lmg",1) && cold.inventory.Count(i=>i.definition==cold.weapon)==1 &&
                !cold.inventory.Any(i=>i.definition==OriginalWeaponIds.Runtime("lmg",0)),"Улучшенный пулемёт Колдсайта");
            Check(FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>().Prepared.Physics.ObservationOffset(cold.id)==50,
                "Наблюдательность Колдсайта из командного поста");
            Check(CampaignProgress.Pending(state,level)==null && RaiderAlarm.HoldColdSight(state,cold),
                "Разговор с Колдсайтом без обнаружения");
            var visitor=player.Copy();
            visitor.id="other-visitor";
            var senses=new NpcPerception(ActorTypes.Get(cold.actorType).perception);
            using var route=CampaignWalk.Resume(world,player);
            var actors=new[]{player};
            void Observe()
            {
                senses.Step(cold,cold.perception,actors,(a,b)=>RoomVisibility.Clear(route.room,a,b),.1f,
                    observationOffset:route.room.ObservationOffset(cold.id));
            }
            Debug.Log($"Колдсайт {cold.Position}, вход {player.Position}, направление {cold.facing}.");
            for(int i=0;i<30;i++)Observe();
            Check(cold.target==null && !FactoryContentSources.EnterCampaignArea(world,player,levelTime:0),
                "Разговор с Колдсайтом за закрытой дверью");
            route.Move(Vector2.left,90);
            var door=world.doors.Single(d=>d.level==level && d.definition=="basedoor" && d.x>cold.x && Mathf.Abs(d.y-cold.y)<1);
            Debug.Log($"Подход к {door.id} ({door.x}, {door.y}) с позиции {player.Position}.");
            for(int i=0;i<30;i++)Observe();
            Check(cold.target==null,"Обнаружение у закрытой двери");
            route.Open(door.id);
            var wounded=StateJson.Copy(world);
            var hit=wounded.Find(cold.id);
            hit.owner="host";
            var attacker=wounded.Find(player.id);
            var damage=new DamageReceiver(new PrototypeDamageRule());
            var pistol=WeaponCatalog.Get("pistol");
            bool Shot(int i)=>damage.Apply(hit,new AttackEvent {id="cold-first-"+i,level=level,attacker=attacker.id,
                weapon=pistol.id,speed=pistol.projectileSpeed,endX=-1,sourcePlayer=true,progressionDamageMultiplier=24},true);
            var before=hit.health;
            bool accepted=Shot(0);
            Check(accepted && hit.damageSequence>0 && !hit.down,
                $"Первое попадание до тревоги, принято {accepted}, {before} → {hit.health}, база {pistol.damage}, скрыт {ActorPresence.Hidden(hit)}");
            var shooters=new[]{attacker};
            for(int i=0;i<30;i++)senses.Step(hit,hit.perception,shooters,(a,b)=>RoomVisibility.Clear(route.room,a,b),.1f,
                observationOffset:route.room.ObservationOffset(hit.id));
            Check(hit.target==attacker.id && !RaiderAlarm.HoldColdSight(wounded.campaign,hit) &&
                !FactoryContentSources.EnterCampaignArea(wounded,attacker,levelTime:0) &&
                CampaignProgress.Pending(wounded.campaign,level)==null,"Раненый Колдсайт начинает разговор или не вступает в бой");
            for(int i=1;i<=60 && !hit.down;i++)Shot(i);
            Check(hit.down && CampaignProgress.RecordDefeat(wounded,hit) && wounded.campaign.Done("storyRanger",3) &&
                !wounded.campaign.conversations.Contains("dialRanger4"),"Победа без разговора");

            for(int i=0;i<60 && cold.target==null;i++)
            {
                if(player.x>cold.x+1.6f)route.Move(Vector2.left,6);
                Observe();
            }
            Check(cold.target==player.id && RaiderAlarm.Recognized(cold),"Колдсайт не видит игрока у "+player.Position);
            Check(!FactoryContentSources.EnterCampaignArea(world,visitor,levelTime:0) &&
                FactoryContentSources.EnterCampaignArea(world,player,levelTime:0),"Инициатор тревоги Колдсайта");
            Advance(world,player,"rangerStory3");
            Debug.Log($"ColdSight PASS {player.Position}, закрытая дверь, распознавание цели и бой без реплики.");
        }

        internal static void CameraFraming(ActorState actor,Vector2 focus)
        {
            PonyVisual.Prepare();
            var obj=new GameObject("Проверка камеры встречи");
            try
            {
                var camera=obj.AddComponent<Camera>();
                camera.enabled=false;
                camera.orthographic=true;
                foreach(float aspect in new[]{4f/3,16f/9,43f/18})
                foreach(int percent in new[]{50,60,125})
                {
                    camera.aspect=aspect;
                    camera.orthographicSize=5;
                    int writes=0;
                    var zoom=new CameraZoom(camera,percent,_=>writes++);
                    var follow=new CameraFollower(camera,null,zoom);
                    float normal=camera.orthographicSize;
                    var home=new Vector3(actor.x,actor.y+1,-10);
                    camera.transform.position=home;
                    for(int i=0;i<60;i++)follow.Step(actor,1f/60,focus:focus);
                    var center=(Vector2)camera.transform.position;
                    float h=camera.orthographicSize;
                    var frame=new Rect(center.x-h*aspect,center.y-h,h*aspect*2,h*2);
                    var bounds=PonyVisual.CameraBounds(actor);
                    Check(frame.Contains(focus) && frame.Contains(bounds.min) && frame.Contains(bounds.max),
                        $"обзор {aspect} {percent}, кадр {frame}, поза {bounds}, цель {focus}");
                    for(int i=0;i<120;i++)follow.Step(actor,1f/60);
                    Check(writes==0 && zoom.Percent==percent && camera.orthographicSize==normal &&
                        Vector3.Distance(camera.transform.position,home)<.02f,"возврат камеры "+percent);
                }
                Debug.Log($"MeetingCamera PASS {actor.Position} → {focus}, 9 сочетаний масштаба и формата.");
            }
            finally {UnityEngine.Object.DestroyImmediate(obj);}
        }
    }
}
