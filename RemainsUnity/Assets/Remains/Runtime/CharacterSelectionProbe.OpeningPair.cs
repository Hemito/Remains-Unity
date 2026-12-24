using System.Collections;
using System.IO;
using System.Linq;
using Mirror;
using Remains.Domain;
using Remains.Persistence;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        private IEnumerator OpeningPair(bool guest,System.Func<string,IEnumerator> sync,string peer,bool duringRise)
        {
            var session=runtime.Session;
            var hud=runtime.Hud;
            var player=session.LocalActor.id;
            int Tick()=>TunnelOpeningView.Tick(session);
            PonyVisual Local()=>hud.LocalActorVisual() as PonyVisual;
            bool Complete()=>session.World.campaign.conversations.Contains(TunnelOpening.Dialogue);
            bool Rising()=>Local() && Local().DrawnClip==TunnelOpening.Rise && Local().DrawnFrame>=20;
            IEnumerator FinishOpening()
            {
                yield return Until(()=>hud.Opening.Page==2 || Complete());
                Require(hud.Opening.Page==2,"Пропущена третья реплика.");
                yield return Until(Complete);
                Require(!hud.BlocksGameplayInput && !session.LocalActor.down && session.World.campaign.lesson==null,
                    "После пробуждения не вернулось управление.");
            }

            evidence.stage="opening-join";
            yield return Until(()=>session.LevelTime.HasLocal("begin") &&
                session.World.actors.Count(a=>a.player && a.connected && a.level=="begin")==2);
            Require(TunnelOpening.Protected(session.World.campaign,session.LocalActor) &&
                (duringRise?Tick()>=TunnelOpening.Stand && Tick()<TunnelOpening.Stand+97:Tick()<TunnelOpening.Stand),
                "Подключение вне выбранной фазы вступления.");
            var otherActor=session.World.actors.Single(a=>a.player && a.connected && a.id!=player);
            var other=otherActor.id;
            var arrival=session.LocalActor.Position;
            Debug.Log($"OpeningPair joined tick={Tick()} local={session.LocalActor.Position} remote={otherActor.Position}");
            Require(Mathf.Abs(otherActor.x-session.LocalActor.x)>=2.4f && Mathf.Abs(otherActor.y-session.LocalActor.y)<.02f,
                "Общая опора или расстояние между игроками при входе.");
            evidence.stage="opening-pause";
            if(guest)
            {
                yield return Until(()=>Rising() || Complete());
                Require(!Complete() && hud.Opening.Page>=1,"Нет подъёма во время реплики.");
                session.Pause.SetManual(true);
            }
            yield return Until(()=>session.Pause.IsPaused("begin"));
            yield return sync("opening-frozen");
            yield return new WaitForSecondsRealtime(.55f);
            int tick=Tick(),frame=Local().DrawnFrame;
            var remote=runtime.FindActorVisual(other) as PonyVisual;
            Debug.Log($"OpeningPair paused tick={tick} frame={frame} remote={remote?.DrawnClip}/{remote?.DrawnFrame}");
            Require(Rising() && remote && remote.DrawnClip==TunnelOpening.Rise && remote.DrawnFrame==frame &&
                hud.Opening.Page==TunnelOpening.Line(tick) && hud.BlocksGameplayInput,"Позы двух участников на паузе не совпали.");
            Capture("opening-paused");
            // Обычное периодическое сохранение приходит независимо от паузы.
            // Проверяем именно записанную копию гостя до возобновления сцены.
            string saved=null;
            void OnSaved(RecoverySnapshot snapshot)
            {
                if(snapshot.WorldId!=evidence.worldId)return;
                var world=snapshot.CreateLiveWorld();
                if(world.campaign.lesson?.dialogue==TunnelOpening.Dialogue &&
                    TunnelOpening.Tick(world.campaign.lesson,world.levelTimes.Single(t=>t.level=="begin").elapsedSeconds)==tick)
                    saved=snapshot.Id;
            }
            if(guest)
            {
                session.RecoveryPersisted+=OnSaved;
                try
                {
                    float deadline=Time.unscaledTime+12;
                    yield return Until(()=>saved!=null || Time.unscaledTime>=deadline);
                    Require(saved!=null,$"Не получена копия паузы на шаге {tick}.");
                }
                finally {session.RecoveryPersisted-=OnSaved;}
            }
            yield return sync("opening-saved");
            yield return new WaitForSecondsRealtime(1);
            Require(tick==Tick() && frame==Local().DrawnFrame && frame==remote.DrawnFrame && session.Pause.IsPaused("begin"),
                "На паузе изменился кадр подъёма.");
            yield return sync("opening-resume");
            if(guest)session.Pause.SetManual(false);
            yield return Until(()=>!session.Pause.IsPaused("begin"));
            yield return FinishOpening();
            var actor=session.LocalActor;
            var lamp=TunnelFlashlight.For(session.World.campaign,actor);
            Require(lamp is {collected:false} && actor.inventory.Count==0 && actor.weaponShortcuts.Count==0 &&
                Mathf.Abs(lamp.x-actor.x-1.6f)<.03f,"Нет фонарика у старта или персонаж получил вещи заранее.");
            Capture("opening-light");
            actor.x=lamp.x;
            actor.vx=actor.vy=0;
            actor.revision++;
            session.PublishActor(actor);
            yield return Until(()=>hud.Opening.Page==3 && session.LocalActor.heldItemPoseValid);
            actor=session.LocalActor;
            var light=HeldItemSelection.Selected(actor);
            Require(light?.definition==LightTestItems.Flashlight && light.count==1 && !actor.flashlightOff &&
                ItemShortcuts.Get(actor,"5")==light && TunnelFlashlight.For(session.World.campaign,actor).collected,
                "Фонарик не выбран или погашен после подбора.");
            Capture("opening-picked");
            Debug.Log("OpeningPair flashlight PASS "+actor.id);
            yield return sync("verified");
            if(guest)
            {
                session.StopClient();
                yield return Until(()=>!NetworkClient.active && session.LocalActor==null && hud.WorldDescriptionReady && File.Exists(peer));
                evidence.stage="opening-copy";
                var catalog=session.Saves.Catalog.Read();
                Require(!catalog.needsRebuild,"Библиотеке гостя нужно восстановление списка.");
                var copy=catalog.files.Where(e=>e.summary?.worldId==evidence.worldId &&
                        e.file.Contains("Snapshots"+Path.DirectorySeparatorChar))
                    .FirstOrDefault(e=>Path.GetFileNameWithoutExtension(e.file)==saved)?.Load(session.Saves.WorldDirectoryPath);
                Require(copy?.Id==saved,$"Нет копии гостя с паузы на шаге {tick}.");
                evidence.selectedSnapshot=copy.Id;
                session.Saves.SelectContinuation(copy);
                evidence.stage="opening-reload";
                yield return UiPointerProbe.Click(Rect(menu.Host));
                yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
                yield return Until(()=>Rising() || Complete());
                Require(NetworkServer.active && session.World.worldId==evidence.worldId && session.LocalActor.id==player &&
                    session.Lobby.Startup.Selected?.Id==copy.Id && !session.Pause.IsServerPaused("begin") && !Complete() &&
                    Tick()>=tick && Tick()<(duringRise?TunnelOpening.Control:TunnelOpening.Third) &&
                    hud.Opening.Page>=TunnelOpening.Line(tick) && hud.BlocksGameplayInput &&
                    Vector2.Distance(session.LocalActor.Position,arrival)<.02f,
                    "Гость не продолжил подъём с сохранённой позиции.");
                Debug.Log($"OpeningPair restored tick={Tick()} frame={Local().DrawnFrame}");
                Capture("opening-restored");
                yield return FinishOpening();
                yield return LeaveWorld();
                evidence.stage="restored";
            }
            else
            {
                yield return Until(()=>session.ServerWorld.actors.Count(a=>a.player && a.connected)==1);
                yield return LeaveWorld();
            }
            Finish(true,guest?"Проверено продолжение пробуждения из копии гостя.":"Проверена общая пауза при пробуждении.");
        }
    }
}
