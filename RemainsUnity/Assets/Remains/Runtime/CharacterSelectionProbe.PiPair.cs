using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool PiPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".pi-pair");
        const string PiGift="item:mod_trans";
        static readonly string[] MentorItems={"item:kogit","item:amul_al","item:blackbook"};

        static void CheckPiProgress(WorldState world)
        {
            var story=world.campaign;
            Require(story.completed.Contains(CampaignEnclave.Home) && !story.pending.ContainsKey("pi") &&
                PiConversations.All.Where(t=>t.Level=="pi").All(t=>story.conversations.Count(s=>s==t.Dialogue)==1),
                "При передаче потеряно завершение встречи или беседа в Стойле Пи.");
            var guest=world.actors.Single(a=>a.player && a.character=="pony-guest");
            Require(guest.level=="pi" && InventoryJournal.Count(guest,PiGift)==1 &&
                world.actors.Where(a=>a.player).Sum(a=>InventoryJournal.Count(a,PiGift))==1 &&
                MentorItems.All(id=>InventoryJournal.Count(guest,id)==0),"Состав инвентаря после визита в Стойло Пи.");
        }

        // Compare the sprites that actually got installed, including rooms outside the camera.
        void CheckPiResidents()
        {
            var world=runtime.Session.World;
            var root=FactoryContentSources.Require(world,"pi").GetComponent<FactoryLevelRoot>();
            var plan=StableResidents.Plan(root,WorldFactories.Find(world,"pi"));
            var guards=world.actors.Where(a=>!a.player && a.level=="pi").OrderBy(a=>a.id,System.StringComparer.Ordinal).ToArray();
            Require(guards.Any(a=>NpcCreatureBehaviours.Fixed(ActorTypes.Get(a.actorType).behavior)) &&
                guards.All(a=>NpcPost.Guard(a) && a.turretControl==TurretControl.Normal && !a.attackBusy && string.IsNullOrEmpty(a.target)),
                "Охрана Стойла Пи отсутствует или в бою.");
            var scene=runtime.ActiveFactoryLighting;
            Require(scene && scene.GetComponent<FactoryLevelRoot>().Prepared.Level=="pi","Нет активной сцены Стойла Пи.");
            var views=scene.GetComponentsInChildren<StableResidentView>(true).ToDictionary(v=>v.name);
            Require(views.Count==plan.Count && views.Count>0,$"Стойло Пи, жителей {views.Count}, ожидалось {plan.Count}.");
            var roster=new System.Text.StringBuilder();
            foreach(var resident in plan.OrderBy(p=>p.marker.Id,System.StringComparer.Ordinal))
            {
                var point=resident.marker;
                var view=views[point.Id];
                var body=view.GetComponent<SpriteRenderer>();
                Require(body && body.sprite && body.flipX==resident.left &&
                    Vector2.Distance(view.transform.localPosition,point.Position-root.Offset(point.Room))<.001f,
                    "Расстановка жителей Стойла Пи, "+point.Id);
                roster.Append(point.Id).Append('/').Append(body.sprite.name).Append('/').Append(body.flipX).Append('|');
            }
            Require(WorldFactories.Find(world,"pi").residentDifficulty==30,"Изменилась ступень первого посетителя.");
            foreach(var guard in guards)
            {
                var scale=guard.factoryEnemy;
                Require(scale!=null && scale.enemyLevel is >=21 and <=33,"Неверный уровень охраны "+guard.id);
                roster.Append('|').Append(guard.id).Append('/').Append(guard.actorType).Append('/').Append(scale.enemyLevel)
                    .Append('/').Append(scale.rolledChampion);
            }
            Debug.Log($"PiResidents PASS count={views.Count} roster={Hash128.Compute(roster.ToString())} guards={guards.Length}");
        }

        void ResumePi()
        {
            CheckPiProgress(runtime.Session.Lobby.Startup.Selected.CreateLiveWorld());
            CheckPiProgress(runtime.Session.ServerWorld);
            CheckPiResidents();
            Debug.Log("PiRestore PASS");
        }

        sealed class ResidentRoute
        {
            readonly CharacterSelectionProbe probe;
            readonly FactoryLevelRoot root;
            readonly string level,tag;
            readonly System.Func<string,bool,IEnumerator> talk;
            PlayerCommand input;
            internal PlayerCommand Command()=>input;

            internal ResidentRoute(CharacterSelectionProbe probe,string level,string tag,System.Func<string,bool,IEnumerator> talk)
            {
                this.probe=probe;
                this.level=level;
                this.tag=tag;
                this.talk=talk;
                root=FactoryContentSources.Require(probe.runtime.Session.World,level).GetComponent<FactoryLevelRoot>();
            }

            internal IEnumerator MoveTo(string stage,System.Func<bool> reached,System.Func<PlayerCommand> command)
            {
                probe.evidence.stage=level+"-"+stage;
                var runtime=probe.runtime;
                var session=runtime.Session;
                float end=Time.unscaledTime+20;
                while(!reached())
                {
                    Require(Time.unscaledTime<end,$"{level}, {stage}, позиция {session.LocalActor.Position}, лестница {session.LocalActor.climbing}, цель {runtime.InteractionFocus.Target.kind}");
                    input=command();
                    yield return null;
                }
                input=default;
                yield return null;
                Debug.Log($"{tag}Walk PASS {stage} at={session.LocalActor.Position}");
            }

            internal IEnumerator WalkUntil(string stage,float x,System.Func<bool> reached)
            {
                yield return MoveTo(stage,reached,()=>new PlayerCommand
                {
                    movement=Vector2.right*Mathf.Sign(x-probe.runtime.Session.LocalActor.x)
                });
            }

            internal IEnumerator Walk(string stage,float x)
            {
                var session=probe.runtime.Session;
                yield return MoveTo(stage,()=>Mathf.Abs(session.LocalActor.x-x)<.24f && Mathf.Abs(session.LocalActor.vx)<.25f,()=>
                {
                    float delta=x-session.LocalActor.x;
                    return new PlayerCommand {movement=Mathf.Abs(delta)<.16f?Vector2.zero:Vector2.right*Mathf.Sign(delta),careful=Mathf.Abs(delta)<1.5f};
                });
            }

            internal IEnumerator Visit(string npc,bool caller)
            {
                var runtime=probe.runtime;
                var session=runtime.Session;
                string line=PiConversations.Dialogue(level,npc);
                var point=root.Objects.Single(p=>p.Source.Params.TryGetValue("npc",out var key) && key==npc);
                var panel=FactoryContentSources.Security(session.World,level).Panel(point.Id);
                if(caller)
                {
                    yield return Walk(npc,panel.area.center.x);
                    var aim=new PlayerCommand {hasAim=true,aim=panel.area.center};
                    yield return MoveTo("aim-"+npc,()=>runtime.InteractionFocus.Target.panel?.id==point.Id,()=>aim);
                    input=aim;
                    input.interact=true;
                    yield return null;
                    input=default;
                }
                yield return talk(line,caller);
                yield return probe.Until(()=>!runtime.Hud.BlocksGameplayInput && session.World.campaign.conversations.Contains(line));
                Require(!panel.Available(session.World,session.LocalActor,root.Prepared.Physics),"Повторная беседа "+npc);
            }
        }

        IEnumerator PiTogether(bool host)
        {
            deadline=Time.unscaledTime+165;
            evidence.stage="pi-prepare";
            var session=runtime.Session;
            var hud=runtime.Hud;
            if(host)
            {
                var world=session.ServerWorld;
                Require(WorldFactories.Find(world,"pi")==null,"Ожидался первый визит в Стойло Пи.");
                Debug.Log($"PiSetup seed={world.seed}");
                world.campaign.objectives.Add(CampaignEnclave.Home,new(){1,2,3,4,5});
                world.campaign.conversations.Add(ObserverDeparture.Epilogue);
                var reader=world.actors.Single(a=>a.player && a.character=="pony-guest");
                foreach(var id in MentorItems)InventoryStacks.Add(reader,SharedInventory.Create(id,1));
                reader.revision++;
                WorldChanges.Mark(world,reader);
                // The first player opens the region by the actual map request. The successor stays at a lower level.
                var first=world.actors.Single(a=>a.player && a.character=="pony-one");
                first.progression.AwardExperience(checked((int)CharacterProgression.ExperienceForNextLevel(30))-first.progression.experience);
                Require(first.progression.Level==31 && reader.progression.Level<31,"Нужны разные уровни посетителей.");
                first.revision++;
                WorldChanges.Mark(world,first);
                session.CommitWorld();
            }
            if(!host)yield return Until(()=>session.World!=null && WorldFactories.Find(session.World,"pi")!=null);
            var map=session.Travel.Points("hub").Single(p=>p.kind==TravelPointKind.Map);
            PlacePairPlayer(map.Arrival);
            session.Travel.RequestRegion(map.id,"pi");
            yield return Until(()=>!session.Travel.Pending && !hud.RoomPresentationPending && session.LocalActor?.level=="pi");
            var previous=runtime.CommandSource;
            runtime.CommandSource=()=>default;
            try
            {
                yield return Until(()=>session.World.actors.Count(a=>a.player && a.connected && a.level=="pi")==2);
                var root=FactoryContentSources.Require(session.World,"pi").GetComponent<FactoryLevelRoot>();
                var start=session.LocalActor.Position;
                CheckPiResidents();

                // Files only synchronize observation of the first page. All actions go through the two players.
                IEnumerator Talk(string id,bool reader)
                {
                    evidence.stage="pi-talk-"+id;
                    Debug.Log($"PiWait {id} player={session.LocalActor.Position} current={hud.Dialogue.Current}");
                    yield return Until(()=>hud.Dialogue.Current==id && hud.Dialogue.Continue.interactable);
                    Require(hud.BlocksGameplayInput && hud.Dialogue.PageIndex==0,"Нет общего окна "+id);
                    var ready=Path.Combine(Path.GetDirectoryName(runtime.Options.Report),"pi-ready-"+id);
                    if(reader)
                    {
                        yield return Until(()=>File.Exists(ready));
                        yield return ReadPairLines(id,"PiRead");
                    }
                    else File.WriteAllText(ready,id);
                    yield return Until(()=>session.World.campaign.conversations.Contains(id) && hud.Dialogue.Current!=id);
                    Debug.Log($"PiClosed PASS {id} reader={reader}");
                }
                yield return Talk(MentorVisit.First,host);
                evidence.stage="pi-fade";
                yield return Until(()=>hud.Mentor.Darkness==1 && hud.Mentor.Opacity==1);
                Require(hud.BlocksGameplayInput && hud.Mentor.Text==CampaignText.Read(MentorVisitView.Key).Replace("@lp",session.LocalActor.character),
                    "Нет рассказа Наставнику у "+session.LocalActor.character);
                Require(MentorItems.All(id=>InventoryJournal.Count(session.LocalActor,id)==(host?0:1)),"Нет предметов у гостя до второй беседы.");
                yield return Talk(MentorVisit.Second,!host);
                yield return Until(()=>!hud.BlocksGameplayInput && MentorItems.All(id=>InventoryJournal.Count(session.LocalActor,id)==0));
                Require(session.World.campaign.completed.Contains(CampaignEnclave.Home),"Задание не завершено.");

                var route=new ResidentRoute(this,"pi","Pi",Talk);
                runtime.CommandSource=route.Command;
                Debug.Log($"PiEntry PASS at={start} mentor={session.LocalActor.Position}");
                yield return route.Visit("mentor",host);
                var ladder=root.Prepared.Physics.ladders.Where(l=>l.bottom<start.y-1 && l.top>start.y+1)
                    .OrderBy(l=>Mathf.Abs(LadderMotion.Axis(l)-start.x)).First();
                float axis=LadderMotion.Axis(ladder);
                Debug.Log($"PiLadder axis={axis} bottom={ladder.bottom} top={ladder.top}");
                if(!host)
                {
                    yield return route.Walk("ladder",axis);
                    bool climbed=false;
                    yield return route.MoveTo("up",()=>session.LocalActor.y>=ladder.top-.01f,()=>
                    {
                        climbed|=session.LocalActor.climbing;
                        return new PlayerCommand {movement=Vector2.up};
                    });
                    Require(climbed,"Не было подъёма по лестнице.");
                }
                yield return route.Visit("sc1",!host);
                yield return Until(()=>InventoryJournal.Count(session.LocalActor,PiGift)==(host?0:1));
                yield return route.Visit("sc2",!host);
                if(host)
                {
                    yield return route.Walk("ladder",axis);
                    yield return route.MoveTo("down",()=>session.LocalActor.y<=ladder.bottom+.01f,()=>new PlayerCommand {movement=Vector2.down});
                }
                yield return route.Visit("sc3",host);
                yield return route.Visit("sc4",host);
                CheckPiProgress(session.World);
                Debug.Log($"PiVisit PASS player={session.LocalActor.character} gift={InventoryJournal.Count(session.LocalActor,PiGift)} at={session.LocalActor.Position}");
            }
            finally{runtime.CommandSource=previous;}
        }
    }
}
