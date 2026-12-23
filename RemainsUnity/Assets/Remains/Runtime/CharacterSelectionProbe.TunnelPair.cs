using System.Collections;
using System.IO;
using System.Linq;
using Mirror;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        // После продолжения из копии гость уже хозяин. Отдельно проверяем
        // игровую очередь взрывов, а не только геометрию трёх попаданий.
        private IEnumerator DetonateInTunnels(System.Func<string,int,int,IEnumerator> pages)
        {
            evidence.stage="explosives";
            var session=runtime.Session;
            var hud=runtime.Hud;
            var room=FactoryContentSources.Require(session.World,"begin").GetComponent<FactoryLevelRoot>();
            var link=room.Explosives;
            var panel=FactoryContentSources.Security(session.World,"begin").Panel(link.Button.Id);
            var position=Approach(room,link.Warning,session.LocalActor);
            PlacePairPlayer(position);
            yield return Until(()=>hud.Dialogue.Current==TunnelCharge.Dialogue);
            Capture("tunnel-warning");
            yield return pages(TunnelCharge.Dialogue,0,CampaignCatalog.Load().Length(TunnelCharge.Dialogue));
            yield return Until(()=>session.World.campaign.conversations.Contains(TunnelCharge.Dialogue));
            var charges=session.ServerWorld.hazards.Where(h=>h.id.StartsWith("begin:1,4:") && h.definition=="damexpl1").ToArray();
            Require(charges.Length==3,"До подрыва в комнате нет трёх зарядов.");
            int initial=session.Hazards.Explosions;
            int broken=session.ServerWorld.wallBlocks.Count(b=>b.level=="begin" && b.Destroyed);
            evidence.stage="detonator";
            var away=Vector2.right*Mathf.Sign(link.Button.Position.x-link.Charge.Position.x);
            PlacePairPlayer(link.Button.Position+away*3.75f);
            yield return Until(()=>panel.Available(session.ServerWorld,session.ServerWorld.Find(session.LocalActor.id),
                session.CurrentServerInteractionRoom("begin")));
            float health=session.LocalActor.health;
            Capture("tunnel-before");
            session.RequestPanel(panel.id,0);
            session.RequestPanel(panel.id,0);
            yield return Until(()=>session.Hazards.Explosions>initial);
            yield return new WaitForSecondsRealtime(.8f);
            int explosions=session.Hazards.Explosions-initial;
            int destroyed=session.ServerWorld.wallBlocks.Count(b=>b.level=="begin" && b.Destroyed)-broken;
            Require(!session.LocalActor.down && session.LocalActor.health==health && explosions==3 && destroyed==33 && !session.ServerWorld.campaign.tunnelChargeDestroyed &&
                charges.All(h=>!session.ServerWorld.hazards.Exists(other=>other.id==h.id)),
                $"Детонатор {panel.id}, взрывов {explosions}, разрушено {destroyed}, здоровье {health} → {session.LocalActor.health}.");
            Capture("tunnel-after");
            Debug.Log($"TunnelDetonator PASS {panel.id}, взрывов {explosions}, разрушено {destroyed}, здоровье {health} → {session.LocalActor.health}.");
        }

        // Только два скрытых процесса в разных пустых библиотеках. Файлы задают
        // порядок действий, состояние урока приходит исключительно через KCP.
        private IEnumerator TunnelPair(bool guest)
        {
            var session=runtime.Session;
            var hud=runtime.Hud;
            var report=runtime.Options.Report;
            string peer=Path.Combine(Path.GetDirectoryName(report),guest?"host.json":"guest.json");
            void Step(string name)
            {
                evidence.stage=name;
                Debug.Log($"TunnelPair {name} {session.CharacterId} level={session.LocalActor?.level} xp={session.LocalActor?.progression?.experience} page={hud.Dialogue?.Current}/{hud.Dialogue?.PageIndex}");
            }
            IEnumerator Sync(string name)
            {
                Step(name);
                File.WriteAllText(report+"."+name,name);
                yield return Until(()=>File.Exists(peer+"."+name) || File.Exists(peer));
                Require(File.Exists(peer+"."+name),"Второй процесс завершился до "+name);
            }
            void Visit(string script)
            {
                var actor=session.LocalActor;
                var room=FactoryContentSources.Require(session.World,"begin").GetComponent<FactoryLevelRoot>();
                var point=room.Objects.Single(x=>x.Source.Params.TryGetValue("scr",out string k) && k==script);
                var position=Approach(room,point,actor);
                actor.Position=position;
                actor.vx=actor.vy=0;
                actor.revision++;
                runtime.WorldCamera.transform.position=new Vector3(position.x,position.y+1,-10);
                session.PublishActor(actor);
            }
            IEnumerator Pages(string line,int first,int end)
            {
                for(int page=first;page<end;page++)
                {
                    yield return Until(()=>hud.Dialogue.Current==line && hud.Dialogue.PageIndex==page && hud.Dialogue.Continue.interactable);
                    yield return UiPointerProbe.Click(Rect(hud.Dialogue.Continue));
                }
            }
            IEnumerator ConfirmTogether(string line,string command)
            {
                yield return Until(()=>hud.Dialogue.Current==line && hud.Dialogue.PageIndex==2 && hud.Dialogue.Continue.interactable);
                yield return Sync(line);
                // Если другой клиент успел переключить страницу, воспроизводим запоздавшую команду.
                if(hud.Dialogue.Current==line && hud.Dialogue.PageIndex==2 && hud.Dialogue.Continue.interactable)
                    yield return UiPointerProbe.Click(Rect(hud.Dialogue.Continue));
                session.FinishDialogue(command);
            }
            IEnumerator Connect()
            {
                session.networkAddress="127.0.0.1";
                session.StartClient();
                yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
                Require(session.LocalActor.level=="begin" && session.World.campaign?.training==true,"Гость вне обучения.");
            }

            bool opening=File.Exists(report+".opening");
            bool duringRise=opening && File.Exists(report+".during-rise");
            Step("menu");
            yield return Until(()=>hud.WorldDescriptionReady);
            if(opening)
            {
                yield return Sync("menu-ready");
                if(guest)yield return Until(()=>File.Exists(peer+".world-ready"));
            }
            if(guest)yield return Connect();
            else
            {
                yield return UiPointerProbe.Click(Rect(menu.NewGame));
                yield return Until(()=>hud.Modes.IsOpen);
                yield return UiPointerProbe.Click(Rect(hud.Modes.Story));
                yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
                if(!opening)yield return Until(()=>session.World.campaign.conversations.Contains(TunnelOpening.Dialogue));
                if(duringRise)
                {
                    yield return Until(()=>hud.LocalActorVisual() is PonyVisual pony && pony.DrawnClip==TunnelOpening.Rise);
                    Debug.Log($"OpeningPair accepting tick={TunnelOpeningView.Tick(session)}");
                }
                File.WriteAllText(report+".world-ready",session.World.worldId);
            }
            evidence.worldId=session.World.worldId;
            var player=session.LocalActor.id;
            int initial=session.LocalActor.progression?.experience??0;
            yield return Sync("joined");
            if(opening)
            {
                yield return OpeningPair(guest,Sync,peer,duringRise);
                yield break;
            }
            Require(!session.World.FindDoor(CampaignProgress.TutorialDoor).CanInteract,"Дверь уже открыта.");
            if(!guest)Visit("beginMtn");
            yield return ConfirmTogether(TutorialStation.Dialogue,TutorialStation.Confirm);
            yield return Until(()=>hud.Dialogue.PageIndex==3 && hud.Dialogue.Continue.interactable);
            yield return Sync("activated");
            if(guest)yield return Pages(TutorialStation.Dialogue,3,CampaignCatalog.Load().Length(TutorialStation.Dialogue));
            yield return Until(()=>!hud.Dialogue.IsOpen && session.World.FindDoor(CampaignProgress.TutorialDoor).CanInteract);
            int personal=initial+(guest?0:300);
            Require((session.LocalActor.progression?.experience??0)==personal &&
                (CampaignCheckpoints.Current(session.World.campaign,player,"begin")!=null)==!guest,"Личная награда станции.");
            yield return Sync("unlocked");
            if(guest)Visit("beginLevit");
            yield return Until(()=>hud.Dialogue.Current==TunnelLesson.Jump && hud.Dialogue.PageIndex==2);
            Require((session.World.campaign.lesson.visitor==player)==guest,"Неверный инициатор урока.");
            yield return Sync("before-disconnect");
            if(guest)
            {
                session.StopClient();
                yield return Until(()=>!NetworkClient.active && session.LocalActor==null && hud.WorldDescriptionReady);
            }
            else yield return Until(()=>session.ServerWorld.actors.Count(a=>a.player && a.connected)==1);
            yield return Sync("offline");
            if(guest)
            {
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Connect();
                Require(session.World.worldId==evidence.worldId && session.LocalActor.id==player,"Смена мира или участника при повторном входе.");
            }
            yield return Until(()=>hud.Dialogue.Current==TunnelLesson.Jump && hud.Dialogue.PageIndex==2 && hud.Dialogue.Continue.interactable);
            yield return Sync("resumed");
            if(!guest)yield return Pages(TunnelLesson.Jump,2,3);
            yield return Until(()=>!hud.Dialogue.IsOpen && session.World.campaign.lesson==null &&
                ProgressionCatalog.PerkRank(session.LocalActor.progression,"levitation")==1);
            yield return Sync("learned");
            if(!guest)Visit("beginUp");
            yield return Pages(TunnelLesson.Exit,0,2);
            yield return ConfirmTogether(TunnelLesson.Exit,TunnelLesson.ConfirmExit);
            yield return Until(()=>hud.Dialogue.PageIndex==3 && hud.Dialogue.Continue.interactable);
            yield return Sync("paid");
            if(!guest)yield return Pages(TunnelLesson.Exit,3,CampaignCatalog.Load().Length(TunnelLesson.Exit));
            yield return Until(()=>!hud.Dialogue.IsOpen && hud.InventoryOpen);
            Require(session.LocalActor.progression.experience==personal+5000 &&
                session.World.campaign.objectives["toExit"].SequenceEqual(new[]{1}) &&
                session.World.campaign.completed.Contains("toExit"),"Неверная общая награда.");
            Capture("tunnel-skills");
            hud.ToggleInventory();
            yield return Sync("verified");
            if(guest)
            {
                session.StopClient();
                yield return Until(()=>!NetworkClient.active && session.LocalActor==null && hud.WorldDescriptionReady);
                // Дождаться выхода предыдущего хозяина. Проверить продолжение из настоящей
                // резервной копии гостя между выплатой и четвёртой репликой.
                Step("select-pause");
                yield return Until(()=>File.Exists(peer));
                // Ветка могла получить более позднюю копию до отключения гостя.
                var catalog=session.Saves.Catalog.Read();
                Require(!catalog.needsRebuild,"Библиотеке гостя нужно восстановление списка.");
                var copy=catalog.files.Where(e=>e.summary?.worldId==evidence.worldId &&
                        e.file.Contains("Snapshots"+Path.DirectorySeparatorChar))
                    .OrderByDescending(e=>e.summary.sequence)
                    .Select(e=>e.Load(session.Saves.WorldDirectoryPath))
                    .FirstOrDefault(s=>s.CreateLiveWorld().campaign.lesson?.phase==TunnelLesson.Phase.ExitPause);
                Require(copy!=null,"Гость не сохранил паузу после выплаты.");
                evidence.selectedSnapshot=copy.Id;
                session.Saves.SelectContinuation(copy);
                Step("resume-pause");
                yield return UiPointerProbe.Click(Rect(menu.Host));
                yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
                Require(NetworkServer.active && session.World.worldId==evidence.worldId && session.LocalActor.id==player &&
                    session.Lobby.Startup.Selected?.Id==copy.Id,"Запущена другая копия.");
                yield return Until(()=>hud.Dialogue.Current==TunnelLesson.Exit && hud.Dialogue.PageIndex==3);
                session.FinishDialogue(TunnelLesson.ConfirmExit);
                yield return Pages(TunnelLesson.Exit,3,CampaignCatalog.Load().Length(TunnelLesson.Exit));
                yield return Until(()=>!hud.Dialogue.IsOpen && hud.InventoryOpen);
                Require(session.LocalActor.progression.experience==personal+5000 &&
                    session.World.campaign.objectives["toExit"].SequenceEqual(new[]{1}) &&
                    session.World.campaign.lesson==null,"Награда изменилась после загрузки паузы.");
                hud.ToggleInventory();
                yield return null;
                yield return DetonateInTunnels(Pages);
                yield return LeaveWorld();
                Step("restored");
            }
            else
            {
                yield return Until(()=>session.ServerWorld.actors.Count(a=>a.player && a.connected)==1);
                yield return LeaveWorld();
            }
            Finish(true,"Совместное обучение, повторный вход и награды проверены.");
        }
    }
}
