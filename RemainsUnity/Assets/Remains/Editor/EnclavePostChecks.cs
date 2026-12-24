using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class EnclavePostChecks
    {
        const string Level=EnclavePostState.Level;
        const double ReadAt=4;
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Пост Анклава. "+detail);
        }

        static void Arrival(ActorState actor)
        {
            var go=new GameObject("Проверка появления подкрепления");
            try
            {
                var renderer=go.AddComponent<SpriteRenderer>();
                var view=go.AddComponent<Remains.Presentation.AtlasActorVisual>();
                view.SetRenderer(renderer);
                view.Bind(actor);
                var glow=go.GetComponentInChildren<Remains.Presentation.HeldPropGlow>();
                void Frame(int ticks)
                {
                    float strength=ticks/31f;
                    if(ticks>0)
                    {
                        var block=new MaterialPropertyBlock();
                        glow.Renderer.GetPropertyBlock(block);
                        Check(Mathf.Abs(block.GetFloat("_Border")-.4f*strength)<.0001f,"радиус появления "+ticks);
                    }
                    Check(renderer.enabled && renderer.sprite && Mathf.Abs(renderer.color.a-(1-strength))<.0001f &&
                        (ticks==0?!glow:glow && glow.Visible && Mathf.Abs(glow.CurrentColor.a-strength)<.0001f),
                        $"появление {actor.id}, осталось {ticks}, видимость {renderer.color.a}");
                }
                Frame(30);
                Check(AlarmArrival.Step(actor,0,out bool change) && !change,"пауза при появлении");
                for(int i=1;i<=30;i++)
                {
                    Check(AlarmArrival.Step(actor,1f/30,out change),"раннее начало боя");
                    if(i==15)
                    {
                        actor=StateJson.Copy(actor);
                        view.Bind(actor);
                        Frame(15);
                    }
                }
                view.Draw();
                Frame(0);
                Check(change && !AlarmArrival.Step(actor,1f/30,out _),"окончание появления");
            }
            finally {UnityEngine.Object.DestroyImmediate(go);}
        }

        static void Introduction(WorldState world,FactoryLevelRoot root,ActorState hero,ActorState guest)
        {
            const double enter=2;
            var control=FactoryContentSources.CreateTrialControls(world);
            var visitors=new[]{hero,guest};
            var go=new GameObject("Проверка вступления на посту");
            world.actors.Add(hero);
            try
            {
                var session=go.AddComponent<Remains.Networking.CoopSession>();
                var sessionType=typeof(Remains.Networking.CoopSession);
                sessionType.GetProperty("World").SetValue(session,world);
                sessionType.GetProperty("LocalActorId").SetValue(session,hero.id);
                var music=go.AddComponent<Remains.Presentation.AreaMusic>();
                music.Initialize(session);
                var refresh=music.GetType().GetMethod("Refresh",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                void Track(string id)
                {
                    refresh.Invoke(music,null);
                    Check(music.CurrentTrack==id,$"ожидалась {id}, играет {music.CurrentTrack}, комната {FactoryContentSources.ListenerRoom(world,hero)?.Template}");
                }
                Track("music_encl_1");
                Check(FactoryContentSources.EnterCampaignArea(world,hero,levelTime:enter),"подход к посту");
                var post=world.campaign.post;
                Check(post.HoldsInput(hero) && !post.HoldsInput(guest) && !post.musicStarted &&
                    !FactoryContentSources.EnterCampaignArea(world,hero,levelTime:enter+.02) &&
                    !control.Step(visitors,_=>enter+.03),"блокировка управления при встрече");
                world.campaign.Validate();
                Track("music_encl_1");
                Check(control.Step(visitors,_=>enter+1d/30) && post.musicStarted,"начало музыки");
                Track("pre_1");
                int changes=music.Changes;
                var restored=StateJson.Copy(world);
                restored.campaign.Validate();
                var early=StateJson.Copy(world);
                Check(FactoryContentSources.EnterCampaignArea(early,guest,levelTime:enter+.5) &&
                    early.campaign.post.hostile==2 && early.campaign.post.HoldsInput(hero) &&
                    !early.campaign.post.HoldsInput(guest),"раннее пересечение второй зоны гостем");
                early.campaign.Validate();
                var scene=new EnclavePost(restored,root);
                Check(restored.campaign.post.HoldsInput(hero) && !scene.Step(restored,enter+1) &&
                    !CampaignProgress.Finish(restored.campaign,Level,EnclavePostState.Dialogue,CampaignCatalog.Load(),out _,enter+1),
                    "раннее завершение диалога после загрузки");
                Check(scene.Step(restored,enter+31d/30) && !scene.Step(restored,enter+3) &&
                    CampaignProgress.Pending(restored.campaign,Level)==EnclavePostState.Dialogue,"восстановление вступления");
                restored.campaign.Validate();
                Check(!control.Step(Array.Empty<ActorState>(),_=>40) && !control.Step(visitors,_=>enter+1) &&
                    CampaignProgress.Pending(world.campaign,Level)==null && post.HoldsInput(hero),"ранний диалог");
                Check(control.Step(visitors,_=>enter+31d/30) && !post.HoldsInput(hero) &&
                    CampaignProgress.Pending(world.campaign,Level)==EnclavePostState.Dialogue,"диалог после вступления");
                Track("pre_1");
                Check(changes==music.Changes,"повторный запуск песни");
                sessionType.GetProperty("World").SetValue(session,restored);
                Check(!restored.campaign.post.HoldsInput(hero),"снятие блокировки при показе реплик");
                Check(CampaignProgress.Finish(restored.campaign,Level,EnclavePostState.Dialogue,CampaignCatalog.Load(),out _,ReadAt),
                    "завершение диалога");
                Track("pre_1");
                var listener=restored.Find(hero.id);
                var outside=root.Objects.First(p=>p.Id.StartsWith("post:0,0:")).Position;
                listener.Position=outside;
                Track("music_encl_1");
                listener.Position=hero.Position;
                Track("music_encl_1");

                // В отдельной копии включаем заведомо боевую привязку во время разговора.
                var combat=StateJson.Copy(world);
                sessionType.GetProperty("World").SetValue(session,combat);
                Track("pre_1");
                combat.actors.Add(new ActorState {id="music-attack",actorType="raider",level=Level,health=100,
                    attackBusy=true,attackTarget=hero.id});
                Track("raider-combat");
                Check(music.BackgroundTrack=="music_encl_1","после боя вернулась бы тема разговора");
                sessionType.GetProperty("LocalActorId").SetValue(session,null);
                Track("menu");
            }
            finally {world.actors.Remove(hero);UnityEngine.Object.DestroyImmediate(go);}
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            world.campaign.objectives.Add(CampaignEnclave.Quest,new());
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            FactoryPreparation.CreateRegion(world,Level);
            LevelTimeMigration.Prepare(world,new[]{Level});
            FactoryContentSources.Prepare(world,Level);
            try
            {
                var room=FactoryContentSources.Require(world,Level);
                var root=room.GetComponent<FactoryLevelRoot>();
                var batch=RoomContentBatch.Read(room,Level);
                RoomContentInstaller.Apply(world,batch);
                var hero=new ActorState {id="visitor",owner="local",player=true,connected=true,level=Level,health=100,
                    progression=new CharacterProgression()};
                var outer=CampaignAreas.AreaBounds(root.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out var key) && key=="postStory1"));
                hero.Position=new Vector2(outer.xMin+1,outer.center.y);
                var guest=hero.Copy();guest.id="guest";guest.owner="second";
                guest.Position=EnclavePost.Boundary(root).center;
                ActorState Lower(WorldState w)=>w.Find(EnclavePostState.Lower);
                ActorState Upper(WorldState w)=>w.Find(EnclavePostState.Upper);
                void Sides(WorldState w,bool lower,bool upper)
                {
                    Check(NpcPost.Guard(Lower(w))==lower && NpcPost.Guard(Upper(w))==upper &&
                        NpcPost.HostileNpc(Lower(w))!=lower && NpcPost.HostileNpc(Upper(w))!=upper,"принадлежность патруля");
                }
                Sides(world,true,true);
                var old=StateJson.Copy(world);
                Lower(old).orders&=~NpcOrders.PlayerFaction;
                Upper(old).orders&=~NpcOrders.PlayerFaction;
                Lower(old).target=hero.id;
                RoomContentInstaller.Apply(old,batch);
                Sides(old,true,true);
                Check(Lower(old).target==null,"прежняя цель");
                old.campaign.conversations.Add(EnclavePostState.Dialogue);
                RoomContentInstaller.Apply(old,batch);
                Sides(old,false,false);
                Check(!new EnclavePost(old,root).Step(old,120),"повторная тревога в старом мире");
                Introduction(world,root,hero,guest);
                var breach=StateJson.Copy(world);
                Lower(breach).target=Lower(breach).attackTarget="intruder";Lower(breach).attackBusy=true;
                Check(FactoryContentSources.EnterCampaignArea(breach,guest),"второй игрок прошёл за охрану во время диалога");
                Sides(breach,false,false);
                Check(!Lower(breach).attackBusy && Lower(breach).target==null && Lower(breach).attackTarget==null &&
                    !FactoryContentSources.EnterCampaignArea(breach,guest) && !new EnclavePost(breach,root).Step(breach,60),
                    "атака прежней цели или преждевременная тревога");
                breach.campaign.Validate();
                void Finish(WorldState w)
                {
                    Check(CampaignProgress.Finish(w.campaign,Level,EnclavePostState.Dialogue,CampaignCatalog.Load(),out int xp,ReadAt)
                        && xp==0,"завершение разговора");
                    w.campaign.Validate();
                }
                Finish(breach);
                Sides(breach,false,false);
                Finish(world);
                var controls=FactoryContentSources.CreateTrialControls(world);
                var players=new[]{hero,guest};
                Check(!controls.Step(Array.Empty<ActorState>(),_=>40),"работа без игроков");
                Check(!controls.Step(players,_=>ReadAt+1),"ранний огонь");
                Sides(world,true,true);
                Check(controls.Step(players,_=>ReadAt+31d/30),"смена стороны на нижнем посту");
                Sides(world,false,true);
                var saved=StateJson.Copy(world);
                RoomContentInstaller.Apply(saved,batch);
                Sides(saved,false,true);
                var patrol=new EnclavePost(saved,root);
                Check(!patrol.Step(saved,ReadAt+31d/30) && patrol.Step(saved,ReadAt+32d/30),"пауза и верхний пост");
                Sides(saved,false,false);
                double alarm=ReadAt+182d/30;
                Check(!patrol.Step(saved,alarm-.001) && patrol.Step(saved,alarm) && saved.campaign.post.alarm!=null,"время тревоги");
                saved.campaign.Validate();
                var clock=saved.levelTimes.Single(t=>t.level==Level);
                var rune=InventoryStacks.Add(hero,SharedInventory.Create("item:retr",1));
                clock.elapsedSeconds=alarm+9.99;
                Check(ReturnRune.Rejection(saved,hero,rune.id)==TravelNotice.Combat,"руна во время тревоги");
                clock.elapsedSeconds=alarm+10;
                Check(ReturnRune.Rejection(saved,hero,rune.id)==null,"руна после тревоги");
                int Count(WorldState w)=>w.actors.Count(a=>a.level==Level && a.id.Contains(":alarm:"));
                Check(Count(saved)==0 && patrol.Capacity>0 && patrol.Capacity<=3,"запас бойцов "+patrol.Capacity);
                for(int tick=1;tick<=75 && Count(saved)==0;tick++)patrol.Step(saved,alarm+tick/30d);
                Check(Count(saved)==1,"первый боец");
                Arrival(StateJson.Copy(saved.actors.Single(a=>a.level==Level && a.id.Contains(":alarm:"))));
                var restored=StateJson.Copy(saved);
                RoomContentInstaller.Apply(restored,batch);
                Sides(restored,false,false);
                var resumed=new EnclavePost(restored,root);
                resumed.Step(restored,alarm+10);
                var points=root.Objects.Where(p=>p.Source.Type=="remains:obj:enspawn" && p.Id.StartsWith("post:1,0:")).Select(p=>p.Position).ToArray();
                var guards=restored.actors.Where(a=>a.level==Level && a.id.Contains(":alarm:")).ToArray();
                Check(guards.Length==patrol.Capacity && guards.All(g=>points.Contains(g.Position) &&
                    g.actorType.StartsWith("encl",StringComparison.Ordinal) && NpcPost.HostileNpc(g) &&
                    g.target==null && WeaponInventory.Selected(g)!=null),"место или вооружение подкрепления");
                restored.actors.Remove(guards[0]);
                Check(!new EnclavePost(restored,root).Step(restored,alarm+30) && Count(restored)==guards.Length-1,"возврат удалённого бойца");
                Debug.Log($"EnclavePostChecks PASS, музыка, ввод, загрузка вступления, два входа, 31/32/182, тревога 300, подкрепление {guards.Length}, пауза и загрузка.");
            }
            finally {FactoryContentSources.Discard(world,Level);}
        }
    }
}
