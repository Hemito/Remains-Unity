using System;
using System.Linq;
using System.Reflection;
using Mirror;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ZebraEncounterChecks
    {
        private static void Check(bool valid,string detail)
        {
            if(!valid)throw new InvalidOperationException("Встреча на дороге. "+detail);
        }

        // Exercise the same destination preparation, clock, mechanisms and actor transfer as the server.
        // No socket is opened. The request sender and other participants are separate player records.
        public static void Run()
        {
            if(NetworkServer.active || NetworkClient.active)throw new InvalidOperationException("Нужна отдельная сессия для дороги.");
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var oldTransport=Transport.active;
            bool oldListen=NetworkServer.dontListen;
            var host=new GameObject("Проверка встречи с Аскари");
            try
            {
                var transport=host.AddComponent<kcp2k.KcpTransport>();
                typeof(kcp2k.KcpTransport).GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(transport,null);
                var session=host.AddComponent<CoopSession>();
                session.transport=transport;
                Transport.active=transport;
                session.ConfigureRules(GameplayRuleSet.CreateDefault());
                var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
                MechanismPersistence.Prepare(world,()=>{});
                ContainerAppearancePersistence.Prepare(world,()=>{});
                var state=world.campaign;
                state.objectives["storyCanter"]=new(){1};
                state.objectives[CampaignSearch.Quest]=new(){1};
                FactoryPreparation.CreateRegion(world,ZebraEncounter.Road);
                LevelTimeMigration.Prepare(world,new[]{ZebraEncounter.Road});
                FactoryContentSources.Prepare(world,ZebraEncounter.Road);
                var room=FactoryContentSources.Require(world,ZebraEncounter.Road);
                var root=room.GetComponent<FactoryLevelRoot>();
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,ZebraEncounter.Road));
                var zone=root.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out string id) && id=="zebraWay");
                _=new CampaignCast(root,state);
                foreach(var npc in root.Objects.Where(p=>p.Source.Type==CampaignCast.ZebraType))
                {
                    var body=root.RoomInstance(npc.Room).GetComponentsInChildren<SpriteRenderer>(true).Single(r=>r.name==npc.Id);
                    Check(body.flipX && body.sprite==CampaignCast.Zebra(npc).sprite &&
                        Vector2.Distance(body.transform.localPosition,npc.Position-root.Offset(npc.Room))<.001f,"Положение "+npc.Id);
                }
                var history=DialoguePortraits.Load();
                foreach(var who in CampaignCatalog.Load().conversations[ZebraEncounter.Dialogue].speakers)
                    Check(!string.IsNullOrEmpty(CampaignText.Speaker(ZebraEncounter.Dialogue,who,"Игрок",CampaignText.Read)) &&
                        history.Resolve(who,false).width>0,"Говорящий "+who);
                ActorState Member(string id,string level=ZebraEncounter.Road)
                {
                    var actor=new ActorState{id=id,owner=id,connected=true,player=true,health=100,anatomy="pony",
                        progression=new CharacterProgression(),weapon="crowbar",level=level};
                    world.actors.Add(actor);
                    return actor;
                }
                var reader=Member("reader");
                Member("peer");Member("camp","hub");Member("dropped").connected=false;
                var road=root.Prepared.Physics;
                reader.Position=new Vector2(road.spawnX,road.spawnY);
                Check(!FactoryContentSources.EnterCampaignArea(world,reader),"Встреча на старте");
                using(var walk=CampaignWalk.Resume(world,reader))
                    walk.Move(Vector2.right,600,zone.Position.x);
                Debug.Log($"ZebraEncounter walk {reader.Position}, маркер {zone.Position}");
                Check(FactoryContentSources.EnterCampaignArea(world,reader),"Нет диалога у маркера");
                world=StateJson.Copy(world);
                typeof(CoopSession).GetProperty(nameof(CoopSession.ServerWorld)).SetValue(session,world);
                NetworkServer.dontListen=true;
                NetworkServer.Listen(4);
                session.LevelTime.BeginServer();
                reader=world.Find("reader");
                Check(!session.Travel.FinishDeparture(world.Find("camp"),ZebraEncounter.Dialogue) &&
                    !session.Travel.FinishDeparture(world.Find("dropped"),ZebraEncounter.Dialogue),"Подтверждение вне дороги");
                Check(session.Travel.FinishDeparture(reader,ZebraEncounter.Dialogue),"Отказ при передаче группы");
                Check(!session.Travel.FinishDeparture(reader,ZebraEncounter.Dialogue),"Повторное подтверждение");
                var saved=StateJson.Copy(world);
                saved.campaign.Validate();
                var village=RoomLayout.Load(ZebraEncounter.Village,world);
                var first=saved.Find("reader");
                var second=saved.Find("peer");
                Check(first.level==ZebraEncounter.Village && second.level==ZebraEncounter.Village &&
                    first.lifecycleSequence==1 && second.lifecycleSequence==1 &&
                    CampaignDepartureChecks.SeparateLanding(village,first,second),
                    $"Прибытие в Ковертсайн {first.Position}, {second.Position}");
                Check(saved.Find("camp").level=="hub" && saved.Find("dropped").level==ZebraEncounter.Road &&
                    saved.campaign.conversations.Count(x=>x==ZebraEncounter.Dialogue)==1 &&
                    !saved.campaign.pending.ContainsKey(ZebraEncounter.Road),"Лишнее перемещение или повтор разговора");
                var settlement=FactoryContentSources.Require(world,ZebraEncounter.Village).GetComponent<FactoryLevelRoot>();
                var cast=new CampaignCast(settlement,world.campaign);
                SpriteRenderer Picture(string id)
                {
                    var point=settlement.Objects.Single(p=>p.Source.Params.TryGetValue("npc",out var npc) && npc==id);
                    return settlement.RoomInstance(point.Room).GetComponentsInChildren<SpriteRenderer>(true)
                        .Single(r=>r.name==point.Id);
                }
                bool Shown(string id)=>Picture(id).gameObject.activeSelf;
                Check(Shown("askari") && !Shown("askari2") && !Shown("calam3") && !Shown("observer"),
                    "Расстановка при первом входе");
                CouncilVisitChecks.Run(saved,settlement,cast);
                cast.Invalidate();
                cast.Refresh(world.campaign);
                var panels=FactoryContentSources.Security(world,ZebraEncounter.Village).Panels;
                var guide=panels.Single(p=>p.Dialogue==ZebraEncounter.Welcome);
                Check(!guide.BeginConversation(world,reader,village),"Разговор с Аскари издалека");
                using(var walk=CampaignWalk.Resume(world,reader))
                    walk.Move(Vector2.right,400,guide.area.center.x);
                Check(guide.BeginConversation(world,reader,village) && !guide.BeginConversation(world,world.Find("peer"),village),
                    "Подход к Аскари "+reader.Position+" / "+guide.area);
                var catalog=CampaignCatalog.Load();
                Check(catalog.Length(ZebraEncounter.Welcome)==12 && CampaignProgress.Finish(world.campaign,
                    ZebraEncounter.Village,ZebraEncounter.Welcome,catalog,out int xp) && xp==0 &&
                    !guide.Available(world,reader,village),"Знакомство в поселении");
                saved.Find("reader").Position=reader.Position;
                var origin=reader.Position;
                var door=settlement.Objects.Single(p=>p.Source.Id=="door" && p.Source.Type=="remains:obj:door2");
                var meeting=settlement.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out var key) && key=="covertStory");
                using(var walk=CampaignWalk.Resume(world,reader))
                {
                    walk.Move(Vector2.right,1100,door.Position.x-5);
                    walk.Move(Vector2.right,100,door.Position.x-1.6f,jump:true);
                    walk.Move(Vector2.zero,70);
                    walk.Open(door.Id);
                    walk.Move(Vector2.right,500,meeting.Position.x);
                    walk.Check(FactoryContentSources.EnterCampaignArea(world,reader,levelTime:0) &&
                        CampaignMeeting.Find(world.campaign,ZebraEncounter.Village)!=null,"Подход к Вельвет, цель "+meeting.Position);
                }
                Debug.Log($"ZebraEncounter walk {origin} → {door.Id} → {reader.Position}");
                var later=saved.campaign;
                later.objectives["storyRanger"]=new();
                later.conversations.Add("dialMinst3");
                cast.Refresh(later);
                Check(!Shown("askari") && Shown("askari2") && !guide.Available(saved,saved.Find("reader"),village),
                    "Разговор с отсутствующей Аскари");
                var observer=Picture(ObserverDeparture.Npc);
                var route=settlement.Observer;
                later.objectives[CampaignAllies.Community]=new(){7,8};
                later.conversations.Add("dialHelpCovert4");
                cast.Refresh(later);
                Check(observer.gameObject.activeSelf && !observer.flipX && (Vector2)observer.transform.localPosition==route.Dock,
                    "Робот у Вельвет");
                later.pending.Add(ObserverDeparture.Level,ObserverDeparture.First);
                Check(CampaignProgress.Finish(later,ObserverDeparture.Level,ObserverDeparture.First,catalog,out _,5,reader.id),
                    "Подтверждение у Наблюдателя");
                cast.Refresh(later);
                cast.Fly(later.departure,5+route.Duration*.5);
                Check(observer.gameObject.activeSelf && observer.flipX &&
                    (Vector2)observer.transform.localPosition==route.Position(later.departure,5+route.Duration*.5) &&
                    Mathf.Abs(observer.transform.localPosition.x-14.21f)<.02f &&
                    Mathf.Abs(observer.transform.localPosition.y-route.Dock.y)<.05f,"Поворот и движение к выходу");
                later.departure.Advance(later,5+route.Duration,route.Duration);
                cast.Refresh(later);
                Check(!observer.gameObject.activeSelf,"Отлёт без новой реплики");
                later.objectives[CampaignEnclave.Home]=new(){3};
                later.conversations.Add("dialEncl4");
                cast.Refresh(later);
                Check(observer.gameObject.activeSelf && !observer.flipX && (Vector2)observer.transform.localPosition==route.Dock,
                    "Возвращение после встречи с полковником");
                later.objectives[CampaignStorm.Quest]=new();
                later.conversations.Add("dialMen2");
                cast.Refresh(later);
                Check(!Shown("askari") && !Shown("askari2") && Shown("calam3"),"Расстановка перед штурмом");
                CampaignDepartureChecks.Run(session,reader,world.Find("peer"),world.Find("dropped"),world.Find("camp"));
                Debug.Log("ZebraEncounterChecks PASS, переход двух игроков, лагерь, разрыв, повтор, сохранение и знакомство.");
            }
            finally
            {
                NetworkServer.Shutdown();
                NetworkServer.dontListen=oldListen;
                Transport.active=oldTransport;
                UnityEngine.Object.DestroyImmediate(host);
                FactoryContentSources.Clear();
            }
        }
    }
}
