using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Persistence;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class CampRoomChecks
    {
        private static void Check(bool success,string context)
        {
            if(!success)throw new InvalidOperationException("Проверка лагеря. "+context);
        }
        private static void VerifyResidents(WorldState world,RoomLayout room)
        {
            var people=CampResidents.Load(world);
            var actor=new ActorState {id="visitor",level="hub",connected=true,player=true,health=100,
                anatomy="pony",progression=new CharacterProgression()};
            var data=CampaignCatalog.Load();
            Check(people.Panels.Count()==6,"Жители основной комнаты лагеря");
            foreach(var p in people.Panels)
            {
                actor.Position=Vector2.zero;
                Check(!p.BeginConversation(world,actor,room),"Разговор издалека "+p.id);
                actor.Position=new Vector2(p.area.center.x,p.area.yMin);
                Check(ActorTerrainMotion.IsClear(room,Anatomy.Movement(actor),actor.Position) &&
                    ActorTerrainMotion.SupportedByStaticSurface(room,Anatomy.Movement(actor),actor.Position),
                    $"Нет опоры у {p.Dialogue}, {actor.Position}");
                Check(p.BeginConversation(world,actor,room) && !p.BeginConversation(world,actor,room),"Повтор "+p.id);
                var id=CampaignProgress.Pending(world.campaign,"hub");
                Check(id!=null && id.EndsWith("_hi") && CampaignProgress.Finish(world.campaign,"hub",id,data,out int xp) &&
                    xp==0 && !p.Available(world,actor,room),"Знакомство "+p.Dialogue);
            }
            var doctor=people.Panels.Single(p=>p.Dialogue==CampDialogue.Doctor);
            world.campaign.conversations.Add("velvetDial2");
            world.campaign.objectives["storyFind"]=new();
            actor.Position=new Vector2(doctor.area.center.x,doctor.area.yMin);
            Check(CampaignProgress.Pending(world.campaign,"hub")==null && doctor.BeginConversation(world,actor,room),"Подход к врачу");
            var saved=StateJson.Copy(world.campaign);
            Check(CampaignProgress.Finish(saved,"hub",CampDialogue.Clue,data,out int reward) && reward==3000 &&
                saved.Done("storyFind",1) && !CampaignProgress.Finish(saved,"hub",CampDialogue.Clue,data,out _),"Подсказка после загрузки");
            Debug.Log("CampResidents PASS, 6 встреч, опора, дальность, врач, сохранение и награда.");
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            try
            {
                var hub=RoomLayout.Load("hub",world);
                var routes=hub.travelPoints.Where(t=>CampRooms.IsAnnex(t.destination)).ToArray();
                var hull=Anatomy.Movement("pony");
                Check(routes.Length==3 && !RoomLayout.Load("hub").travelPoints.Any(t=>CampRooms.IsAnnex(t.destination)),"Режим мира");
                Check(routes.Single(p=>p.Available(world)).id==CampRooms.Upper,"Двери до знакомства с Дайкири");
                foreach(var id in new[]{"storyDial1","rblDialM"})
                    Check(CampaignProgress.Finish(world.campaign,"hub",id,CampaignCatalog.Load(),out _),id);
                Check(CampaignProgress.Pending(world.campaign,"hub")==null,"Удалённый разговор с барменом");
                VerifyResidents(StateJson.Copy(world),hub);
                foreach(string level in new[]{CampRooms.Bar,CampRooms.Storeroom})
                    FactoryPreparation.CreateRegion(world,level);
                world=StateJson.Copy(world);
                foreach(string level in new[]{"hub",CampRooms.Bar,CampRooms.Storeroom})
                {
                    if(level!="hub")FactoryContentSources.Prepare(world,level);
                    var room=RoomLayout.Load(level,world);
                    var batch=RoomContentBatch.Read(RoomAuthoring.Load(level,world),level);
                    if(level!="hub")RoomContentInstaller.Apply(world,batch);
                    var points=room.travelPoints.Where(p=>CampRooms.Link(p.level,p.destination)).ToArray();
                    Check(points.Length==(level=="hub"?3:level==CampRooms.Bar?2:1),level+" количество переходов");
                    foreach(var p in points)
                    {
                        string reason=TravelPoint.LandingRejection(room,hull,p);
                        Debug.Log($"Лагерь {p.id} {p.Arrival} {p.Bounds} посадка={reason}");
                        Check(reason==null,p.id+" "+p.Arrival+" "+reason);
                        if(level!="hub")
                        {
                            var door=routes.Single(x=>x.id==p.arrivalPoint);
                            Check(TravelRules.MatchesInterior(door,p) && TravelRules.MatchesInterior(p,door),p.id);
                        }
                    }
                    if(level==CampRooms.Bar)
                    {
                        var bartender=FactoryContentSources.Security(world,level).Panels.Single(p=>p.Dialogue==CampRooms.Bartender);
                        var visitor=new ActorState{id="guest",level=level,player=true,connected=true,health=100,
                            Position=points.Single(p=>p.arrivalPoint==CampRooms.Upper).Arrival};
                        Check(!bartender.BeginConversation(world,visitor,room),"Разговор через весь зал");
                        using(var path=new CampaignWalk(world,visitor))
                        {
                            path.Move(Vector2.right,210,bartender.area.center.x-.6f);
                            path.Check(bartender.Available(path.world,path.walker,path.room),"Путь от верхней двери к Дайкири "+bartender.area);
                            visitor.Position=path.walker.Position;
                            path.Move(Vector2.left,150,10.45f);
                            path.Move(Vector2.down,95,drop:true);
                            path.Move(Vector2.right,100,13.4f);
                            path.CheckExit(points.Single(p=>p.arrivalPoint==CampRooms.Lower));
                        }
                        foreach(string id in new[]{"vendor_bar_hi","vendor_bar_task"})
                        {
                            Check(bartender.BeginConversation(world,visitor,room) && !bartender.BeginConversation(world,visitor,room),id+" подход");
                            Check(CampaignProgress.Finish(world.campaign,level,id,CampaignCatalog.Load(),out _),id);
                        }
                        Check(routes.Single(p=>!p.Available(world)).id==CampRooms.Store && !bartender.Available(world,visitor,room),"Нижняя дверь бара");
                        visitor.progression=new CharacterProgression();
                        foreach(string npc in new[]{CampRooms.Cook,CampRooms.Maps,CampRooms.Calamity})
                        {
                            var contact=FactoryContentSources.Security(world,level).Panels.Single(p=>p.Dialogue==npc);
                            visitor.Position=new Vector2(contact.area.center.x,contact.area.y);
                            if(npc==CampRooms.Maps)
                            {
                                visitor.progression.skills["barter"]=13;
                                Check(!contact.Available(world,visitor,room),"Слишком раннее предложение ключа");
                                visitor.progression.skills["barter"]=14;
                                var seller=room.stations.Single(p=>p.kind==CampRooms.Maps);
                                Check(InteractionSelection.Select(world,visitor,GameplayRuleSet.CreateDefault(),seller.Bounds.center,
                                    mechanismPoints:new[]{new MechanismInteractionPoint(contact)},room:room).panel==contact,
                                    "Предложение ключа должно предшествовать торговле");
                            }
                            string line=npc switch{CampRooms.Cook=>"vendor_cook_hi",CampRooms.Maps=>"vendor_maps_key",_=>"dialCalam3"};
                            Check(contact.BeginConversation(world,visitor,room) &&
                                CampaignProgress.Finish(world.campaign,level,line,CampaignCatalog.Load(),out _) &&
                                !contact.Available(world,visitor,room),line);
                            if(npc==CampRooms.Maps)
                                Check(InteractionSelection.Select(world,visitor,GameplayRuleSet.CreateDefault(),contact.area.center,
                                    mechanismPoints:new[]{new MechanismInteractionPoint(contact)},room:room).station?.kind==npc,
                                    "После предложения ключа недоступна торговля");
                        }
                    }
                    if(level==CampRooms.Storeroom)
                    {
                        var door=points.Single();
                        var visitor=new ActorState{id="artist",level=level,player=true,connected=true,health=100,Position=door.Arrival};
                        using var path=new CampaignWalk(world,visitor);
                        path.Move(Vector2.left,320,19.5f);
                        path.Check(path.walker.x<=19.6f,"Проход к ящикам в подсобке");
                        path.Move(Vector2.right,290,33.5f);
                        path.Move(Vector2.right,65,36.7f,jump:true);
                        path.Move(Vector2.zero,70);
                        path.CheckExit(door);
                    }
                    var go=AuthoredRoomVisual.Create(level,room,world);
                    try
                    {
                        if(level=="hub")
                        {
                            var sprites=go.GetComponentsInChildren<SpriteRenderer>(true);
                            foreach(var person in CampResidents.Load(world).Panels)
                            {
                                var view=sprites.Single(v=>v.name==person.id);
                                Check(view.sprite==CampaignCast.Portrait(person.Dialogue).sprite &&
                                    Vector2.Distance(view.transform.position,new Vector2(person.area.center.x,person.area.yMin))<.001f,
                                    "Разошлись изображение и место беседы "+person.id);
                            }
                        }
                        var visuals=new TravelPointVisuals();
                        visuals.Bind(go);
                        foreach(var p in points)Check(visuals.Find(p.id)!=null,"Нет изображения "+p.id);
                        visuals.Clear();
                    }
                    finally{UnityEngine.Object.DestroyImmediate(go);}
                }
                Debug.Log("CampRoomChecks PASS, три пары переходов, обычный и сюжетный лагерь, загрузка, проёмы и изображения.");
            }
            finally{FactoryContentSources.Clear();}
        }
    }
}
