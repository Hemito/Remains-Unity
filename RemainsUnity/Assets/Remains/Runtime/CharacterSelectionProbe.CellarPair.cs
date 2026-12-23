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
        bool CellarPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".cellar-pair");
        string cellarDoor,cellarKey,cellarSpeaker;
        const string CellarStage="canter:stage:1";

        static ActorState CellarBuyer(WorldState world)=>world.actors.Single(a=>a.player && a.character=="pony-guest");

        IEnumerator HostCellarPair()
        {
            deadline=Time.unscaledTime+165;
            evidence.stage="cellar-host";
            var session=runtime.Session;
            var world=session.ServerWorld;
            var buyer=CellarBuyer(world);
            Require(world.seed==104 && buyer.progression.SkillPointsIn("barter")==0,"Нужна новая кампания seed 104.");
            // Skip earlier chapters. Provide money, experience and a rifle for the entrance loudspeaker.
            world.campaign.objectives.Add("storyCanter",new(){1,2});
            world.campaign.conversations.AddRange(new[]{ZebraEncounter.Dialogue,"dialCanter1","dialCanter3","dialCanter5"});
            FactoryPreparation.CreateRegion(world,"canter");
            GiveChiefLoadout(buyer);
            buyer.progression.AwardExperience(600000);
            InventoryStacks.Add(buyer,SharedInventory.Create("item:money",20000));
            buyer.revision++;
            WorldChanges.Mark(world,buyer);
            session.CommitWorld();
            yield return Until(()=>world.doors.Any(d=>d.campaignKey==CampaignKeys.Cellar && !d.switchLocked && !d.open && d.revision>=2));
            Require(InventoryJournal.Count(CellarBuyer(world),CampaignKeys.CellarItem)==1 &&
                InventoryJournal.Count(world.Find(session.LocalActor.id),CampaignKeys.CellarItem)==0,"Неверный владелец ключа.");
            Require(world.campaign.conversations.Contains(Transmitter.Intro) &&
                world.actors.Single(a=>a.level==Transmitter.IntroLevel && a.id.EndsWith(":canterTransm1",System.StringComparison.Ordinal))
                    is {down:true,health:<=0},"Хозяин не получил исход встречи с передатчиком.");
            CheckMovedShelf(world,"хост");
            Debug.Log("CellarHost PASS "+world.worldId);
        }

        IEnumerator GuestCellarPair()
        {
            deadline=Time.unscaledTime+150;
            var session=runtime.Session;
            evidence.stage="cellar-skill";
            yield return Until(()=>WorldFactories.Find(session.World,"canter")!=null &&
                session.LocalActor.progression.skillPoints>=14 && HubTrade.Caps(session.LocalActor)>=20000);
            session.RequestSkillAllocation(new[]{new SkillAllocation{id="barter",amount=14,expected=0}});
            yield return Until(()=>session.LocalActor.progression.SkillPointsIn("barter")==14);

            IEnumerator Visit(TravelPoint point,string region=null)
            {
                string destination=region??point.destination;
                evidence.stage="cellar-"+destination;
                PlacePairPlayer(point.kind==TravelPointKind.Exit?point.Bounds.center:point.Arrival);
                Require(point.Rejection(session.LocalActor)==null,"Недоступен переход "+point.id);
                if(point.holdSeconds>0)yield return new WaitForSecondsRealtime((float)point.holdSeconds);
                if(region!=null)session.Travel.RequestRegion(point.id,region);
                else session.Travel.RequestVia(point.id,point.holdSeconds);
                yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
                Require(session.LocalActor?.level==destination,$"Отклонён переход {point.id} в {destination}, сейчас {session.LocalActor?.level}");
                Debug.Log($"CellarPair переход {point.id} в {destination}");
            }

            yield return Visit(session.Travel.Find(CampRooms.Upper,"hub"));
            evidence.stage="cellar-talk";
            var shop=RoomLayout.Load(CampRooms.Bar,session.World).stations.Single(s=>s.kind==CampRooms.Maps);
            var room=FactoryContentSources.Require(session.World,CampRooms.Bar).GetComponent<FactoryLevelRoot>();
            PlacePairPlayer(Approach(room,room.Objects.Single(p=>p.Id==shop.id),session.LocalActor));
            var panel=FactoryContentSources.Security(session.World,CampRooms.Bar).Panel(shop.id);
            double hold=panel.HoldSeconds(session.LocalActor);
            if(hold>0)yield return new WaitForSecondsRealtime((float)hold);
            session.RequestPanel(shop.id,hold);
            yield return ReadPairLines("vendor_maps_key","CellarDialogue");
            evidence.stage="cellar-buy";
            var caps=HubTrade.Caps(session.LocalActor);
            var offer=HubTrade.Offers(session.LocalActor,TradePage.Buy,session.World,shop).Single();
            Require(offer is {id:CampaignKeys.CellarItem,caps:11600,stock:1,allowed:true},"Ошибка предложения ключа.");
            session.RequestCraft(shop,offer.key);
            yield return Until(()=>InventoryJournal.Count(session.LocalActor,CampaignKeys.CellarItem)==1);
            Require(HubTrade.Caps(session.LocalActor)==caps-offer.caps &&
                !HubTrade.Offers(session.LocalActor,TradePage.Buy,session.World,shop).Any(),"Цена или остаток ключа.");
            cellarKey=session.LocalActor.inventory.Single(i=>i.definition==CampaignKeys.CellarItem).id;
            Debug.Log($"CellarPurchase PASS {cellarKey} {caps} -> {HubTrade.Caps(session.LocalActor)}");
            yield return Visit(session.Travel.Find(CampRooms.Lower+":return",CampRooms.Bar));
            yield return Visit(session.Travel.Points("hub").Single(p=>p.kind==TravelPointKind.Map),"canter");
            yield return ShootEntranceSpeaker();
            yield return MoveTransmitterShelf();
            yield return Visit(session.Travel.Points("canter").Single(p=>WorldFactories.IsExitRoom(p.destination)));
            yield return Visit(session.Travel.Points(session.LocalActor.level).Single(p=>p.destination==CellarStage));
            yield return Visit(session.Travel.Points(CellarStage).Single(p=>p.trialId=="podval"));
            var gate=session.World.doors.Single(d=>d.campaignKey==CampaignKeys.Cellar && d.level==session.LocalActor.level);
            cellarDoor=gate.id;
            Require(gate.switchLocked && !gate.open,"Подвал уже отперт.");
            yield return MoveCellarDoor(true);
            yield return MoveCellarDoor(false);
            Debug.Log("CellarGuest PASS "+cellarDoor);
        }

        IEnumerator ShootEntranceSpeaker()
        {
            evidence.stage="canter-speaker";
            var session=runtime.Session;
            var root=FactoryContentSources.Require(session.World,Transmitter.IntroLevel).GetComponent<FactoryLevelRoot>();
            var trigger=root.Objects.Single(p=>p.Source.Id==Transmitter.IntroZone);
            cellarSpeaker=root.Objects.Single(p=>p.Source.Id=="canterTransm1").Id;
            PlacePairPlayer(Approach(root,trigger,session.LocalActor));
            var panel=runtime.Hud.Dialogue;
            for(int page=0;page<3;page++)
            {
                yield return Until(()=>panel.Current==Transmitter.Intro && panel.PageIndex==page && panel.Continue.interactable);
                var focus=CampaignMeeting.Focus(session.World.campaign,session.LocalActor,panel.Current,page);
                Require(page==1?focus==session.World.Find(cellarSpeaker).Position:!focus.HasValue,"Камера у рупора "+page);
                if(page==1)
                {
                    var screen=new Rect(0,0,1,1);
                    var camera=runtime.WorldCamera;
                    yield return Until(()=>screen.Contains(camera.WorldToViewportPoint(focus.Value)) &&
                        screen.Contains(camera.WorldToViewportPoint(session.LocalActor.Position+Vector2.up)));
                }
                yield return UiPointerProbe.Click(Rect(panel.Continue));
            }
            yield return Until(()=>session.World.campaign.conversations.Contains(Transmitter.Intro) &&
                session.World.Find(cellarSpeaker)?.owner==session.LocalOwner);
            evidence.stage="canter-wave";
            var effects=runtime.TransmitterVisuals;
            int waves=0,breaks=0,fragments=0;
            float peak=0;
            void Wave(string id,SpriteRenderer renderer)
            {
                if(id!=cellarSpeaker)return;
                float alpha=renderer.color.a;
                var origin=Transmitter.Origin(session.World.Find(id));
                Require(renderer.enabled && !renderer.forceRenderingOff && renderer.sprite.name=="1" &&
                    Vector2.Distance(renderer.transform.position,origin)<.001f && alpha>0 && alpha<=1,
                    $"Рупор {id}, неверная волна {renderer.transform.position}, яркость {alpha}.");
                waves++;peak=Mathf.Max(peak,alpha);
            }
            void Broken(string id,int count)
            {
                if(id==cellarSpeaker){breaks++;fragments+=count;}
            }
            effects.Emitted+=Wave;
            try
            {
                yield return Until(()=>waves>=2);
                if(File.Exists(runtime.Options.Report+".speaker-mix"))yield return MeasureSpeaker();
            }
            finally {effects.Emitted-=Wave;}
            evidence.stage="canter-fire";
            var rifle=session.LocalActor.inventory.Single(i=>i.definition==OriginalWeaponIds.Runtime("autor",0));
            runtime.Hud.EquipWeaponItem(rifle.id);
            yield return Until(()=>session.LocalActor.equippedWeaponItem==rifle.id);
            var saved=runtime.CommandSource;
            var shots=new System.Collections.Generic.HashSet<string>();
            bool killed=false;
            void Shot(AttackEvent shot)
            {
                if(shot.attacker==session.LocalActor.id && shot.weapon==rifle.definition)shots.Add(shot.id);
            }
            void Hit(DamageResult result)
            {
                if(result.actor==cellarSpeaker && shots.Contains(result.attack) && result.confirmedNpcDeath)killed=true;
            }
            session.AttackReceived+=Shot;
            runtime.Combat.DamageApplied+=Hit;
            effects.Broken+=Broken;
            try
            {
                runtime.CommandSource=()=>
                {
                    if(session.World.Find(cellarSpeaker) is not {down:false} device || runtime.Combat.Reload.Active)return default;
                    var magazine=WeaponAmmunition.Magazine(session.LocalActor,rifle.definition);
                    bool reload=magazine.rounds==0 || magazine.jammed;
                    bool steady=session.LocalActor.weaponRecoil==null || Mathf.Abs(session.LocalActor.weaponRecoil.angleDegrees)<1;
                    return new PlayerCommand {hasAim=true,aim=CampaignGunneryProbe.Aim(device),fire=!reload && steady,reload=reload};
                };
                yield return Until(()=>session.World.Find(cellarSpeaker).down || shots.Count>=48);
                Require(killed && ActorPresence.Hidden(session.World.Find(cellarSpeaker)),
                    $"Рупор {cellarSpeaker} не разрушен. Выстрелов {shots.Count}, позиция {session.LocalActor.Position}, цель {session.World.Find(cellarSpeaker).Position}.");
            }
            finally
            {
                effects.Broken-=Broken;
                runtime.CommandSource=saved;
                session.AttackReceived-=Shot;
                runtime.Combat.DamageApplied-=Hit;
            }
            Require(breaks==1 && fragments is >0 and <=4,$"Рупор {cellarSpeaker}, разрушений {breaks}, частиц {fragments}.");
            Debug.Log($"CellarSpeaker PASS {cellarSpeaker} shots={shots.Count} waves={waves} alpha={peak} fragments={fragments}");
        }

        // Opt-in offline probe. Only the guest in an isolated pair renders the actual game bus.
        IEnumerator MeasureSpeaker()
        {
            var source=runtime.Audio.TransmitterSource;
            Require(Application.isBatchMode && source.clip==Presentation.GameplayAudio.TransmitterClip() &&
                source.loop && source.volume>0 && source.mute,"Нет рабочего контура звука передатчика.");
            int rate=Time.captureFramerate;
            Require(AudioRenderer.Start(),"Не удалось запустить захват звука.");
            float mix=0,signal=0;
            var channel=new float[1024];
            try
            {
                Time.captureFramerate=30;
                runtime.Audio.SetOfflineCapture(true);
                const int channels=2;
                Require(AudioSettings.speakerMode==AudioSpeakerMode.Stereo,"Для проверки нужна стереоконфигурация Unity.");
                for(int frame=0;frame<15;frame++)
                {
                    yield return null;
                    int count=AudioRenderer.GetSampleCountForCaptureFrame()*channels;
                    if(count<=0)continue;
                    using var buffer=new Unity.Collections.NativeArray<float>(count,Unity.Collections.Allocator.Temp);
                    Require(AudioRenderer.Render(buffer),"Ошибка захвата звука передатчика.");
                    for(int i=0;i<count;i++)mix=Mathf.Max(mix,Mathf.Abs(buffer[i]));
                    source.GetOutputData(channel,0);
                    foreach(float sample in channel)signal=Mathf.Max(signal,Mathf.Abs(sample));
                }
            }
            finally
            {
                runtime.Audio.SetOfflineCapture(false);
                AudioRenderer.Stop();
                Time.captureFramerate=rate;
            }
            Require(signal>0 && mix>0,$"Нет сигнала, источник {signal}, микшер {mix}.");
            Debug.Log($"SpeakerMix PASS {cellarSpeaker} source={signal} mix={mix} volume={source.volume}");
        }

        IEnumerator MoveCellarDoor(bool open)
        {
            var session=runtime.Session;
            evidence.stage=open?"cellar-open":"cellar-close";
            var door=session.World.FindDoor(cellarDoor);
            long revision=door.revision;
            PlacePairPlayer(new Vector2(door.x-1,door.y));
            double hold=DoorRequestRules.HoldSeconds(session.World,door);
            if(hold>0)yield return new WaitForSecondsRealtime((float)hold);
            Require(session.Doors.Request(door.id,open,hold),"Не отправлена команда "+cellarDoor);
            yield return Until(()=>!session.Doors.Pending);
            var result=session.World.FindDoor(cellarDoor);
            Require(result.open==open && !result.switchLocked && result.revision>revision,"Не изменилась дверь "+cellarDoor);
        }

        IEnumerator ResumeCellarPair()
        {
            var session=runtime.Session;
            foreach(var world in new[]{session.Lobby.Startup.Selected.CreateLiveWorld(),session.ServerWorld})
            {
                Require(world.campaign.conversations.Contains(Transmitter.Intro) && world.Find(cellarSpeaker) is {down:true,health:<=0},
                    "После передачи восстановился передатчик или пропал разговор.");
                CheckMovedShelf(world,"преемник");
                var player=CellarBuyer(world);
                Require(player.inventory.Single(i=>i.definition==CampaignKeys.CellarItem).id==cellarKey &&
                    player.progression.trade.bought[CampaignKeys.CellarItem].count==1 &&
                    world.FindDoor(cellarDoor) is {open:false,switchLocked:false,campaignKey:CampaignKeys.Cellar} gate &&
                    gate.level==player.level,"После передачи изменился ключ, покупка или замок.");
            }
            yield return MoveCellarDoor(true);
            Require(session.ServerWorld.FindDoor(cellarDoor).open,"Новый хост не открыл дверь.");
            Debug.Log("CellarSuccessor PASS "+cellarDoor);
        }
    }
}
