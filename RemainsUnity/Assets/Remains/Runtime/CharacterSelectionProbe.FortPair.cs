using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool FortPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".fort-pair");
        const string FortShuttle="art:7,0:plat2";
        const string FortTerminal="art:9,1:ev5s0w485hvrddJO";

        static void CheckFortTurrets(WorldState world,FactoryLevelRoot room)
        {
            var mounts=room.Objects.Where(o=>o.Source.Type=="remains:obj:cturret").ToArray();
            Require(mounts.Length==14 && world.actors.Count(a=>a.level=="art" &&
                a.actorType.StartsWith("turret4-",System.StringComparison.Ordinal))==mounts.Length,
                "В форте должно быть 14 боевых потолочных турелей.");
            foreach(var mount in mounts)
            {
                var fields=mount.Source.Params;
                int factor=fields.TryGetValue("multhp",out var value)?int.Parse(value):1;
                string gun=fields["tr"];
                var actor=world.Find(mount.Id);
                Require(actor?.actorType=="turret4-"+gun && actor.factoryEnemy?.baseHealth==85*factor &&
                    actor.inventory.Any(i=>i.definition=="weapon:turret"+gun+":grade:0"),
                    $"Турель {mount.Id}, ожидались ствол {gun} и базовое здоровье {85*factor}, получено {actor?.actorType}, {actor?.factoryEnemy?.baseHealth}.");
            }
        }

        static bool FortReady(WorldState world)
        {
            var fields=world.doors.Where(d=>d.level=="art" && d.campaignKey=="fortRocks2").ToArray();
            var lifts=world.movingPlatforms.Where(p=>p.level=="art").ToArray();
            return world.campaign.Done(CampaignStorm.Quest,4) && world.campaign.conversations.Contains("dialStorm3") &&
                fields.Length==3 && fields.All(d=>!d.Blocks) &&
                lifts.Length==3 && lifts.All(p=>p.repeating && p.segment!=null) &&
                world.campaign.fortPotionRecipients?.Count(id=>id=="player:pony-guest")==1;
        }

        IEnumerator HostFortPair()
        {
            deadline=Time.unscaledTime+155;
            evidence.stage="fort-guest";
            var session=runtime.Session;
            var world=session.ServerWorld;
            // Start immediately after Steelhooves. The guest has to receive their own potion on entry.
            world.campaign.objectives.Add(CampaignStorm.Quest,new(){1,2});
            world.campaign.conversations.AddRange(new[]{"dialStorm1","dialStorm2"});
            CampaignStorm.Apply(world,session.LocalActor,"dialStorm2");
            session.CommitWorld();
            yield return Until(()=>FortReady(world));
            Require(world.actors.Single(a=>a.player && a.character=="pony-guest").level=="art" &&
                session.LocalActor.level=="hub","Хозяин и гость должны находиться на разных картах.");
            Debug.Log("FortHost PASS "+world.worldId);
        }

        IEnumerator GuestFortPair()=>WithFortHealing(VisitFort());
        IEnumerator ResumeFortPair()=>WithFortHealing(ReachCalamity());

        // The combat service is replaced at handoff. Bind the test guard to each session separately.
        IEnumerator WithFortHealing(IEnumerator route)
        {
            var session=runtime.Session;
            var combat=runtime.Combat;
            float restored=0;
            void Hit(DamageResult damage)
            {
                if(session.LocalActor is {} player && damage.actor==player.id)restored+=RestoreTestShooter(player);
            }
            combat.DamageApplied+=Hit;
            try{yield return route;}
            finally
            {
                combat.DamageApplied-=Hit;
                Debug.Log($"FortHeal восстановлено {restored:F1} здоровья.");
            }
        }

        IEnumerator VisitFort()
        {
            deadline=Time.unscaledTime+130;
            evidence.stage="fort-map";
            var session=runtime.Session;
            yield return Until(()=>session.World.campaign.Done(CampaignStorm.Quest,2));
            Require(InventoryJournal.Count(session.LocalActor,RatForm.Item)==0,"Зелье получено до входа.");
            var map=session.Travel.Find("original:hub:worldMap","hub");
            PlacePairPlayer(map.Arrival);
            session.Travel.RequestRegion(map.id,"art");
            yield return Until(()=>session.LocalActor.level=="art" && !session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
            var room=FactoryContentSources.Require(session.World,"art").GetComponent<FactoryLevelRoot>();
            CheckFortTurrets(session.World,room);
            var zone=room.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out var key) && key=="fortRocks1");
            PlacePairPlayer(Approach(room,zone,session.LocalActor));
            yield return Until(()=>session.World.campaign.Done(CampaignStorm.Quest,3));
            Require(InventoryJournal.Count(session.LocalActor,RatForm.Item)==1,"Нет личного зелья при входе.");
            var saved=runtime.CommandSource;
            runtime.CommandSource=()=>default;
            try
            {
                yield return AlertDefenders(room);
                yield return RideFortPlatforms();
                evidence.stage="fort-terminal";
                var terminal=room.Objects.Single(o=>o.Id==FortTerminal);
                var panel=FactoryContentSources.Security(session.World,"art").Panel(terminal.Id);
                Require(panel?.Dialogue=="dialStorm3" && session.World.doors.Count(d=>d.level=="art" &&
                    d.campaignKey=="fortRocks2" && d.Blocks)==3,"До активации терминала ожидались три преграды.");
                PlacePairPlayer(Approach(room,terminal,session.LocalActor));
                double hold=panel.HoldSeconds(session.LocalActor);
                if(hold>0)yield return new WaitForSecondsRealtime((float)hold);
                session.RequestPanel(terminal.Id,hold);
                yield return ReadPairLines("dialStorm3","FortTerminal");
                yield return Until(()=>FortReady(session.World) && !runtime.Hud.Dialogue.IsOpen);
                Debug.Log("FortGuest PASS "+session.World.worldId);
            }
            finally{runtime.CommandSource=saved;}
        }

        IEnumerator AlertDefenders(FactoryLevelRoot room)
        {
            evidence.stage="fort-defenders";
            var session=runtime.Session;
            var guards=session.World.actors.Where(a=>a.level=="art" && a.actorType==GutsyAttack.Defender).Select(a=>a.id).ToArray();
            Require(guards.Length==4 && session.World.Find("art:4,2:3GGjO5RHSxyqXL7a")?.actorType=="scorp3",
                "Неверная охрана форта, Защитников "+guards.Length);
            var patrol=guards.Where(id=>id.StartsWith("art:6,0:",System.StringComparison.Ordinal)).ToArray();
            string fired=null;
            void Shot(AttackEvent attack)
            {
                if(patrol.Contains(attack.attacker))fired=attack.attacker+" "+attack.weapon;
            }
            session.AttackReceived+=Shot;
            try
            {
                Require(patrol.Length==3,"Ожидались три Защитника у окна.");
                foreach(var id in patrol)
                {
                    var target=session.World.Find(id);
                    if(!RiflePosition(room.Prepared.Physics,Anatomy.Movement(session.LocalActor),target,out var point))continue;
                    PlacePairPlayer(point);
                    yield return Until(()=>session.World.Find(id).owner==session.LocalOwner);
                    float until=Time.unscaledTime+4;
                    yield return Until(()=>fired!=null || Time.unscaledTime>=until);
                    if(fired!=null)break;
                }
                Require(fired!=null,"Стражи у окна не атаковали гостя.");
                Debug.Log("FortDefense PASS "+fired);
            }
            finally{session.AttackReceived-=Shot;}
        }

        IEnumerator RideFortPlatforms()
        {
            var session=runtime.Session;
            evidence.stage="fort-lifts";
            var pair=session.World.movingPlatforms.Where(p=>p.level=="art" && p.roomId=="factory-cell:6,1").ToArray();
            Require(pair.Length==2 && pair.All(p=>p.segment==null),"Парные платформы запущены до нажатия.");
            var control=session.World.mechanismButtons.Single(b=>b.level=="art" && b.platformId!=null);
            PlacePairPlayer(new Vector2(control.x,control.y-.5f));
            Require(session.Mechanisms.RequestActivation(control.id),"Не отправлена команда "+control.id);
            yield return Until(()=>!session.Mechanisms.Pending);
            var rising=pair.Single(p=>p.endY>p.startY);
            var falling=pair.Single(p=>p.endY<p.startY);
            yield return Until(()=>runtime.Platforms.TrySample(rising.id,out var a) && a.Anchor.y>rising.startY+1 &&
                runtime.Platforms.TrySample(falling.id,out var b) && b.Anchor.y<falling.startY-1);
            evidence.stage="fort-shuttle";
            MovingPlatformSample Sample()
            {
                Require(runtime.Platforms.TrySample(FortShuttle,out var sample),"Нет платформы "+FortShuttle);
                return sample;
            }
            yield return Until(()=>Sample().Moving && Sample().Progress>.28 && Sample().Progress<.55);
            var boarding=Sample().SupportBounds;
            PlacePairPlayer(new Vector2(boarding.center.x,boarding.yMax));
            float end=Time.unscaledTime+3;
            yield return Until(()=>Mathf.Abs(Sample().SupportBounds.center.x-boarding.center.x)>3 || Time.unscaledTime>end);
            var current=Sample().SupportBounds;
            var player=session.LocalActor;
            Require(Mathf.Abs(player.x-boarding.center.x)>2.7f && Mathf.Abs(player.x-current.center.x)<.3f &&
                Mathf.Abs(player.y-current.yMax)<.1f,"Потеря опоры "+boarding+" -> "+current+", игрок "+player.Position);
            Capture("fort-shuttle");
            Debug.Log($"FortRide PASS {rising.id} {falling.id} {boarding.center.x:F2} -> {player.Position}");
        }

        IEnumerator ReachCalamity()
        {
            evidence.stage="fort-gates";
            var session=runtime.Session;
            Require(FortReady(session.Lobby.Startup.Selected.CreateLiveWorld()) && FortReady(session.ServerWorld) &&
                FortReady(session.World) && session.LocalActor.level=="art" &&
                InventoryJournal.Count(session.LocalActor,RatForm.Item)==1,"Потеряно состояние форта при передаче.");
            CheckFortTurrets(session.World,FactoryContentSources.Require(session.World,"art").GetComponent<FactoryLevelRoot>());
            var buttons=session.World.mechanismButtons.Where(b=>b.level=="art" && b.roomId=="factory-cell:10,0")
                .OrderByDescending(b=>b.groupId).ToArray();
            Require(buttons.Length==2 && buttons.Select(b=>b.doors.Single()).Distinct().Count()==2 &&
                buttons.All(b=>session.World.FindDoor(b.doors.Single()).Blocks),"Нет независимых преград перед Каламити.");
            PlacePairPlayer(new Vector2(buttons[0].x,48));
            for(int i=0;i<buttons.Length;i++)
            {
                var button=buttons[i];
                Require(session.Mechanisms.RequestActivation(button.id),"Нет команды "+button.id);
                yield return Until(()=>!session.Mechanisms.Pending);
                for(int j=0;j<buttons.Length;j++)
                    Require(session.World.FindDoor(buttons[j].doors.Single()).Blocks==(j>i),"Неверное переключение "+button.id);
            }
            evidence.stage="fort-calamity";
            var saved=runtime.CommandSource;
            try
            {
                float start=session.LocalActor.x;
                runtime.CommandSource=()=>new PlayerCommand{movement=runtime.Hud.Dialogue.IsOpen?Vector2.zero:Vector2.right};
                float end=Time.unscaledTime+10;
                yield return Until(()=>runtime.Hud.Dialogue.Current=="dialStorm4" || session.LocalActor.level!="art" || Time.unscaledTime>end);
                Require(runtime.Hud.Dialogue.Current=="dialStorm4","Каламити не встретил игрока "+session.LocalActor.level+" "+session.LocalActor.Position);
                Require(session.LocalActor.x-start>10 && Mathf.Abs(session.LocalActor.y-48)<.1f,"Нет прохода к Каламити.");
                Capture("fort-calamity");
                runtime.CommandSource=()=>default;
                yield return ReadPairLines("dialStorm4","FortCalamity");
                yield return Until(()=>!runtime.Hud.Dialogue.IsOpen);
                Debug.Log($"FortRestore PASS {start:F2} -> {session.LocalActor.Position}");
            }
            finally{runtime.CommandSource=saved;}
        }
    }
}
