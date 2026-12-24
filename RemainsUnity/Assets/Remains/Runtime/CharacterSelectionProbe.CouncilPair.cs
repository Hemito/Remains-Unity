using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool CouncilPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".council-pair");

        // Inspect the live overlay in the disposable client, including when a remote
        // reader closes the invitation. Do not derive the observed alpha from the clock.
        IEnumerator WatchCouncilFade(CouncilVisit.Phase phase)
        {
            var session=runtime.Session;
            evidence.stage="council-fade-"+phase;
            yield return Until(()=>session.World.campaign.council?.phase==phase && !runtime.Hud.Dialogue.IsOpen);
            bool opening=phase==CouncilVisit.Phase.Entering,captured=false;
            float prior=opening?1:0;
            int samples=0;
            while(session.World.campaign.council?.phase==phase)
            {
                yield return new WaitForEndOfFrame();
                if(session.World.campaign.council?.phase!=phase)break;
                float alpha=runtime.Hud.SceneDarkness;
                Require((opening?prior-alpha:alpha-prior)>=-.031f && runtime.Hud.BlocksGameplayInput,
                    $"Скачок затемнения совета {phase}, {prior:F2} → {alpha:F2} или разрешено движение.");
                if(Mathf.Abs(alpha-prior)>.005f)samples++;
                prior=alpha;
                if(!captured && alpha>.3f && alpha<.75f)
                {
                    Capture("council-"+phase);
                    captured=true;
                }
                if(opening && alpha==0 && captured)
                {
                    CheckCouncilView(true);
                    Capture("council-hall");
                    break;
                }
            }
            Require(captured && samples>=4 && (opening?prior<=.01f:prior>=.99f),
                $"Совет {phase}, последнее затемнение {prior:F2}, изменений {samples}.");
            Debug.Log($"CouncilFade PASS {phase} steps={samples} alpha={prior:F2}");
        }

        void CheckCouncilView(bool hall)
        {
            var actor=runtime.Session.LocalActor;
            var point=runtime.WorldCamera.WorldToViewportPoint(new Vector3(actor.x,actor.y+1,0));
            var weapon=runtime.Hud.LocalWeaponArtwork?.Invoke();
            Require(Mathf.Abs(point.x-.5f)<.05f && Mathf.Abs(point.y-.5f)<.05f &&
                !string.IsNullOrEmpty(actor.weapon) && weapon && weapon.gameObject.activeInHierarchy==!hall,
                $"Совет, зал={hall}, центр игрока на экране {point}, оружие {actor.weapon}, активно={weapon && weapon.gameObject.activeInHierarchy}.");
            Debug.Log($"CouncilView PASS hall={hall} center={point} weapon={actor.weapon} visible={weapon.gameObject.activeInHierarchy}");
        }

        void CheckCouncilPage(int page)
        {
            var panel=runtime.Hud.Dialogue.Continue.transform.parent;
            var portrait=panel.GetComponentInChildren<RawImage>();
            var labels=panel.GetComponentsInChildren<Text>();
            var atlas=DialoguePortraits.Load();
            const string id=CouncilVisit.Dialogue;
            var speakers=CampaignCatalog.Load().conversations[id].speakers;
            string who=speakers[page],reader=runtime.Session.LocalActor.character;
            string name=CampaignText.Speaker(id,who,reader,CampaignText.Read);
            string line=CampaignText.Line(id,page,reader);
            Require(runtime.Hud.SceneDarkness==0 && portrait && portrait.isActiveAndEnabled && portrait.texture==atlas.Texture &&
                portrait.uvRect==atlas.Resolve(who,CampaignSuit.Active(runtime.Session.LocalActor)) &&
                labels.Any(t=>t.enabled && t.text==name) && labels.Any(t=>t.enabled && t.text==line),
                $"Совет, страница {page+1}, неверно показан портрет или текст {who}.");
            if(!speakers.Take(page).Contains(who))Capture($"council-page-{page+1:00}");
        }

        IEnumerator AttendCouncil(bool host)
        {
            const string level=CouncilVisit.Level;
            deadline=Time.unscaledTime+140;
            var session=runtime.Session;
            evidence.stage="council-consent";
            if(host)
            {
                yield return Until(()=>session.Handoff.Ready);
                var world=session.ServerWorld;
                var state=world.campaign;
                // Skip the earlier chapters. Use the actual map, NPC trigger, dialogue and scene clocks.
                Require(world.seed==104 && !state.objectives.ContainsKey(CampaignAllies.Community),$"Ожидался seed 104 до совета. Получен seed {world.seed}, задание начато {state.objectives.ContainsKey(CampaignAllies.Community)}.");
                state.objectives.Add("storyRanger",new(){4,7});
                state.objectives.Add(CampaignAllies.Community,new(){1});
                state.conversations.AddRange(new[]{ZebraEncounter.Dialogue,"dialVelvet1","dialRanger9","vendor_armor_help2"});
                FactoryPreparation.CreateRegion(world,level);
                session.CommitWorld();
            }
            else yield return ConsentToHandoff();
            evidence.stage="council-map";
            yield return Until(()=>session.World.campaign.Done(CampaignAllies.Community,1) && WorldFactories.Find(session.World,level)!=null);
            var map=session.Travel.Points("hub").Single(p=>p.kind==TravelPointKind.Map);
            PlacePairPlayer(map.Arrival);
            session.Travel.RequestRegion(map.id,level);
            yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
            Require(session.LocalActor?.level==level,$"Отклонён переход {map.id} в {level}, игрок в {session.LocalActor?.level}.");
            yield return Until(()=>session.World.actors.Count(a=>a.player && a.connected && a.level==level)==2);
            evidence.stage="council-invitation";
            if(!host)
            {
                var root=FactoryContentSources.Require(session.World,level).GetComponent<FactoryLevelRoot>();
                var askari=root.Objects.Single(p=>p.Source.Params.TryGetValue("npc",out string id) && id=="askari2");
                PlacePairPlayer(Approach(root,askari,session.LocalActor));
            }
            yield return Until(()=>runtime.Hud.Dialogue.Current==CouncilVisit.Invitation);
            if(host)yield return ReadPairLines(CouncilVisit.Invitation,"CouncilRead");
            else
            {
                yield return WatchCouncilFade(CouncilVisit.Phase.Leaving);
                yield return WatchCouncilFade(CouncilVisit.Phase.Entering);
            }
            evidence.stage="council-enter";
            yield return Until(()=>session.World.campaign.council is {phase:CouncilVisit.Phase.Entering} &&
                !runtime.Hud.Dialogue.IsOpen);
            // The outgoing host opens the menu while the hall fades in. Esc during the
            // actual conversation would acknowledge the dialogue for the entire party.
            if(host)
            {
                runtime.Hud.ToggleMenu();
                Require(runtime.Hud.PauseMenu.IsOpen,"Не открыто меню для передачи мира в зале.");
            }
            evidence.stage="council-hall";
            yield return Until(()=>session.World.campaign.council is {phase:CouncilVisit.Phase.Talking});
            if(!host)yield return Until(()=>runtime.Hud.Dialogue.Current==CouncilVisit.Dialogue);
            CheckCouncilRoom(session.World,true);
            Debug.Log($"CouncilPair PASS {session.LocalActor.character} {session.LocalActor.Position}");
        }

        void CheckCouncilRoom(WorldState world,bool hall)
        {
            var state=world.campaign;
            var room=FactoryContentSources.Require(runtime.Session.World,CouncilVisit.Level).GetComponent<FactoryLevelRoot>();
            var anchor=room.Objects.Single(p=>hall ?
                p.Source.Params.TryGetValue("scr",out string script) && script=="sovietStory":
                p.Source.Params.TryGetValue("npc",out string npc) && npc=="askari2");
            var point=room.Objects.Single(p=>p.Room==anchor.Room && p.Source.Type=="remains:obj:player");
            var players=world.actors.Where(p=>p.player).ToArray();
            Require(players.Length==2 && players.All(p=>p.level==CouncilVisit.Level &&
                Mathf.Abs(p.y-point.Position.y)<.05f && ActorTerrainMotion.SupportedByStaticSurface(room.Prepared.Physics,Anatomy.Movement(p),p.Position)) &&
                Mathf.Abs(players[0].x-players[1].x)>2 &&
                Vector2.Distance((players[0].Position+players[1].Position)*.5f,point.Position)<.05f,"Потерян участник у "+point.Id+" "+string.Join(", ",players.Select(p=>p.id+" "+p.Position)));
            Require(state.conversations.Count(x=>x==CouncilVisit.Invitation)==1 &&
                state.conversations.Count(x=>x==CouncilVisit.Dialogue)==(hall?0:1) &&
                state.Done(CampaignAllies.Community,2)==!hall &&
                (hall?state.council is {phase:CouncilVisit.Phase.Talking} && players.All(state.council.Includes):state.council==null),
                "Не совпала фаза совета "+point.Id);
        }

        IEnumerator FinishTransferredCouncil()
        {
            var session=runtime.Session;
            evidence.stage="council-resume";
            CheckCouncilRoom(session.Lobby.Startup.Selected.CreateLiveWorld(),true);
            CheckCouncilRoom(session.ServerWorld,true);
            yield return ReadPairLines(CouncilVisit.Dialogue,"CouncilRead",CheckCouncilPage);
            yield return WatchCouncilFade(CouncilVisit.Phase.Returning);
            evidence.stage="council-return";
            yield return Until(()=>session.ServerWorld.campaign.council==null && !runtime.Hud.Dialogue.IsOpen);
            CheckCouncilRoom(session.ServerWorld,false);
            yield return Until(()=>!runtime.Hud.BlocksGameplayInput);
            Require(runtime.Hud.SceneDarkness==0,"Затемнение осталось после возвращения с совета.");
            CheckCouncilView(false);
            Capture("council-return");
            Debug.Log($"CouncilTransfer PASS {session.LocalActor.character} {session.LocalActor.Position}");
        }
    }
}
