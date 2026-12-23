using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PhoenixChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Жар-феникс. "+detail);
        }

        static void CheckCompanion(CampaignState state,ActorState hero,PhoenixView prefab)
        {
            var whistle=hero.inventory.Single(i=>i.definition==PhoenixFriendship.Whistle);
            Check(new StandardItemActions().Action(whistle)==StandardItemActions.CallPet,"действие свистка");
            var room=new RoomLayout {left=0,right=40,top=10,platforms=Array.Empty<RoomSurface>(),
                templateOptionAt=(p,key)=>p.x<5 && key=="petoff"};
            RoomSurfaces.Prepare(room);
            hero.Position=new Vector2(10,1);
            var pet=state.phoenix;
            PhoenixCompanion.Advance(pet,hero,4);
            state=StateJson.Copy(state);
            state.Validate();
            pet=state.phoenix;
            Check(!pet.recalled && pet.cooldown==1 &&
                PhoenixCompanion.Toggle(pet,hero,whistle.id,0,room)==PhoenixCompanion.Result.Unavailable,"таймер после загрузки");
            var second=new ActorState {id="player:other",connected=true,player=true,health=100,Position=hero.Position};
            var otherWhistle=SharedInventory.Create(PhoenixFriendship.Whistle,1);
            InventoryStacks.Add(second,otherWhistle);
            PhoenixCompanion.Advance(pet,second,3);
            Check(pet.cooldown==1,"чужие часы");
            PhoenixCompanion.Advance(pet,hero,1);
            Check(PhoenixCompanion.Toggle(pet,second,otherWhistle.id,0,room)==PhoenixCompanion.Result.Unavailable,
                "чужой свисток");
            hero.inventoryReservations[whistle.id]=1;
            Check(PhoenixCompanion.Toggle(pet,hero,whistle.id,0,room)==PhoenixCompanion.Result.Unavailable,"резерв");
            hero.inventoryReservations.Remove(whistle.id);
            Check(PhoenixCompanion.Toggle(pet,hero,whistle.id,0,room)==PhoenixCompanion.Result.Recalled,"отзыв");
            state=StateJson.Copy(state);
            state.Validate();
            pet=state.phoenix;
            PhoenixCompanion.Advance(pet,hero,5);
            Check(pet.recalled && PhoenixCompanion.Toggle(pet,hero,whistle.id,0,room)==PhoenixCompanion.Result.Unavailable,
                "повтор прежней команды");
            hero.Position=new Vector2(2,1);
            Check(PhoenixCompanion.Toggle(pet,hero,whistle.id,1,room)==PhoenixCompanion.Result.Forbidden,"запрет в комнате");
            hero.Position=new Vector2(10,1);
            Check(PhoenixCompanion.Toggle(pet,hero,whistle.id,1,room)==PhoenixCompanion.Result.Called && !pet.recalled &&
                InventoryJournal.Count(hero,PhoenixFriendship.Whistle)==1,"повторный вызов");
            state.Validate();
            Vector2 Fly(int hz)
            {
                var flight=new PhoenixFlight();
                flight.Start(hero);
                for(int i=0;i<3*hz;i++)flight.Step(hero,room,1f/hz);
                return flight.Position;
            }
            var end=Fly(30);
            Check(Vector2.Distance(end,new Vector2(7.6f,2.6f))<.1f && Vector2.Distance(end,Fly(60))<.001f,
                "полёт 30 и 60 Гц "+end);
            var world=new WorldState();
            var box=new ContainerState {id="box",level=hero.level,x=7.65f,y=1,height=1.6f,anchorHeight=0};
            world.containers.Add(box);
            var flight=new PhoenixFlight();
            flight.Start(hero);
            void Run(int ticks=90,ActorState enemy=null)
            {
                BodyTopSurfaces.Update(room,world,hero.level);
                for(int i=0;i<ticks;i++)flight.Step(hero,room,1f/30,enemy,world);
            }
            box.held=true;Run();
            Check(!flight.Perched,"удерживаемый ящик");
            box.held=false;box.vy=-1;Run();
            Check(!flight.Perched,"падающий ящик");
            box.vy=0;Run();
            Check(flight.Perched && flight.Position==new Vector2(7.65f,2.6f) && !flight.Left,"посадка на контейнер");
            hero.facing=-1;Run(1);
            Check(flight.Perched && !flight.Left,"поворот владельца");
            hero.facing=1;box.x+=.1f;Run(1);
            Check(!flight.Perched,"сдвиг опоры");
            Run();Check(flight.Perched,"повторная посадка");
            Run(1,new ActorState {x=11,y=1});
            Check(!flight.Perched,"взлёт для атаки");
            Run();Check(flight.Perched,"возврат после боя");
            world.containers.Clear();Run(1);
            Check(!flight.Perched,"опора разрушена");
            world.props.Add(new PropState {id="prop",level=hero.level,x=7.6f,y=1,height=1.6f,anchorHeight=0});
            Run();Check(flight.Perched,"посадка на предмет");
            hero.x+=3;Run(1);
            Check(!flight.Perched,"взлёт вдогонку");
            hero.x-=3;
            var model=UnityEngine.Object.Instantiate(prefab);
            try
            {
                var frames=new System.Collections.Generic.HashSet<Sprite>();
                for(int i=0;i<10;i++)
                {
                    model.Fly((i+.1f)/30f);
                    Check(model.Picture.sprite && frames.Add(model.Picture.sprite),"кадр "+i);
                }
                model.Rest();
                Check(model.Picture.sprite==prefab.Picture.sprite && !frames.Contains(model.Picture.sprite),"сложенные крылья");
                model.Fly(0);
                Check(frames.Contains(model.Picture.sprite),"возобновление полёта");
            }
            finally{UnityEngine.Object.DestroyImmediate(model.gameObject);}
            Debug.Log("PhoenixCompanion PASS: владелец, резерв, petoff, таймер, повтор команды, посадка, взлёт, 11 кадров, 30 и 60 Гц.");
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var data=CampaignCatalog.Load();
            // Container loot uses the world ID as well as the map seed. Replay the observed seven-plant run.
            var world=new WorldState {seed=104,worldId="5565e3c478a9454db9082c05e1153ae8",campaign=new CampaignState()};
            FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
            var hero=new ActorState {id="player:visitor",player=true,connected=true,health=100,actorType="pony"};
            world.actors.Add(hero);
            var friend=GameAssets.Load<PhoenixView>(CampaignCast.Folder+"Phoenix");
            Check(friend && friend.Picture && friend.Picture.sprite && friend.Picture.sharedMaterial,"префаб");
            Check(!data.phoenixPerches.Contains("remains:obj:bookcase") && data.phoenixPerches.Contains("remains:obj:chest"),"список опор");
            int count=0,looted=0;
            var loot=new SharedInventory(world);
            try
            {
                for(int index=0;index<7 && count<5;index++)
                {
                    string level=WorldFactories.Level(index);
                    if(WorldFactories.Find(world,level)==null)FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),index,10);
                    FactoryContentSources.Prepare(world,level);
                    var root=FactoryContentSources.Require(world,level);
                    var room=root.GetComponent<FactoryLevelRoot>().Prepared.Physics;
                    var layout=RoomPhysicalContent.Read(root,level);
                    world.props.AddRange(layout.props);
                    world.containers.AddRange(layout.containers);
                    var points=FactoryContentSources.Security(world,level).phoenixSites;
                    Check(points.Count<=3 && points.Select(p=>p.placement.Room).Distinct().Count()==points.Count,"лимиты "+level);
                    Debug.Log($"PhoenixChecks {level} встреч {points.Count}, опор {layout.props.Length+layout.containers.Length}.");
                    if(count==0 && points.Count>0)
                    {
                        var visual=FactoryLevelRoot.Create(world,level);
                        try
                        {
                            visual.InstantiateRooms();
                            var source=points[0].placement.Room;
                            var copy=new Remains.RoomFormat.FactoryRoomPlacement {Cell=source.Cell,Template=source.Template,
                                Column=source.Column,Row=source.Row};
                            Check(visual.RoomInstance(copy)==visual.RoomInstance(source),"привязка насеста из другой копии сетки");
                            copy.Column++;
                            bool rejected=false;
                            try{visual.RoomInstance(copy);}
                            catch(InvalidOperationException){rejected=true;}
                            Check(rejected,"нельзя привязывать насест к смещённой комнате");
                            Debug.Log("PhoenixRoom PASS "+level);
                        }
                        finally{UnityEngine.Object.DestroyImmediate(visual.gameObject);}
                    }
                    hero.level=level;
                    foreach(var box in layout.containers)
                    {
                        var cookie=box.items.FirstOrDefault(x=>x.definition==PhoenixFriendship.Cookie);
                        if(cookie==null)continue;
                        hero.Position=box.Position;
                        if(!loot.PrepareClaim("cookie:"+box.id,box.id,cookie.id,hero))continue;
                        loot.CommitGrant(world.pendingGrants.Single());
                        looted++;
                    }
                    Debug.Log($"PhoenixChecks {level} получено печенья {InventoryJournal.Count(hero,PhoenixFriendship.Cookie)} из {looted} контейнеров.");
                    var interactions=FactoryContentSources.Security(world,level).Panels.Select(p=>new MechanismInteractionPoint(p)).ToArray();
                    foreach(var (placement,panel) in points)
                    {
                        hero.Position=panel.perch.feet;
                        var selected=InteractionSelection.Select(world,hero,GameplayRuleSet.CreateDefault(),panel.area.center,
                            mechanismPoints:interactions,room:room);
                        Check(selected.panel==panel,"выбор курсором "+panel.id);
                        Check(PhoenixFriendship.Visible(world,panel),"опора "+panel.id);
                        Check(!new InteractionAttempt(world,hero,0,.99).MatchesPanel(world,hero,panel,room),"короткое нажатие");
                        var attempt=new InteractionAttempt(world,hero,0,1);
                        Check(attempt.MatchesPanel(world,hero,panel,room),"доступ "+panel.id);
                        if(count==0)
                        {
                            var visitor=new ActorState {id="player:second",player=true,connected=true,health=100,
                                actorType="pony",Position=hero.Position,level=level};
                            Check(PhoenixFriendship.Feed(world,visitor,panel,room,out bool empty) && !empty &&
                                world.campaign.phoenix.fed.Count==0 && PhoenixFriendship.Visible(world,panel),"без печенья");
                            var support=world.PerchSupport(panel.perch.id,panel.perch.container);
                            support.held=true;
                            Check(!PhoenixFriendship.Visible(world,panel) && !attempt.MatchesPanel(world,hero,panel,room),"подняли опору");
                            support.held=false;
                        }
                        int before=InventoryJournal.Count(hero,PhoenixFriendship.Cookie);
                        if(before==0)break;
                        Check(PhoenixFriendship.Feed(world,hero,panel,room,out bool accepted) && accepted &&
                            !attempt.MatchesPanel(world,hero,panel,room),"кормление "+panel.id);
                        count++;
                        Check(InventoryJournal.Count(hero,PhoenixFriendship.Cookie)==before-1 &&
                            world.campaign.phoenix.fed.Count==count && !PhoenixFriendship.Visible(world,panel),"списание");
                        world.campaign=StateJson.Copy(world.campaign);
                        world.campaign.Validate();
                        if(count==5)break;
                    }
                    FactoryContentSources.Clear();
                }
                Check(count==5 && looted==5,"не хватило встреч или добычи "+count+"/"+looted);
                var state=world.campaign;
                Check(CampaignProgress.Pending(state,hero.level)==PhoenixFriendship.Greeting,"пятый разговор");
                Check(PhoenixFriendship.Befriend(state,hero.level,hero,data,out int xp) && xp==10000 &&
                    !PhoenixFriendship.Befriend(state,hero.level,hero,data,out _) && InventoryJournal.Count(hero,PhoenixFriendship.Whistle)==1,
                    "опыт и свисток");
                state=StateJson.Copy(state);
                state.Validate();
                Check(CampaignProgress.Finish(state,hero.level,PhoenixFriendship.WhistleLesson,data,out int reward) && reward==0 &&
                    state.phoenix.friend==hero.id && state.completed.Contains(PhoenixFriendship.Id),"спутник");
                state.Validate();
                CheckCompanion(state,hero,friend);
                PhoenixCombatChecks.Run();
                PhoenixHealthChecks.Run();
                Debug.Log("PhoenixChecks PASS: пять встреч, 10 000 опыта, один свисток, загрузка между разговорами.");
            }
            finally{FactoryContentSources.Clear();}
        }
    }
}
