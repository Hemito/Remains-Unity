using System.Collections;
using System.IO;
using System.Linq;
using Mirror;
using Remains.Networking;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool UltraPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".ultra-pair");
        static readonly string TalismanDrop=CampaignKeys.Drop(CampaignKeys.Ultra,"tmed");

        // Guest only. Transport callbacks count batches once, before KCP framing.
        sealed class UltraTraffic : System.IDisposable
        {
            // LatencySimulation copies receive handlers at Connect and queues
            // sends. Subscribe to its actual KCP endpoint after the warm-up.
            readonly Transport transport=Transport.active is LatencySimulation simulation?simulation.wrap:Transport.active;
            readonly double start=Time.realtimeSinceStartupAsDouble;
            long sent,received,actorBytes,tickBytes;
            int actorMessages,ticks,full;

            readonly CoopSession session;
            readonly WeaponDefinition rifle;
            readonly System.Collections.Generic.HashSet<string> requests=new();
            int peakPending,overdraws,accepted,rejected;
            internal UltraTraffic(CoopSession session,string weapon)
            {
                this.session=session;
                rifle=WeaponCatalog.Get(weapon);
                transport.OnClientDataSent+=Sent;
                transport.OnClientDataReceived+=Received;
                NetworkDiagnostics.InMessageEvent+=Incoming;
                NetworkDiagnostics.OutMessageEvent+=Outgoing;
            }

            void Sent(System.ArraySegment<byte> data,int channel)=>sent+=data.Count;
            void Received(System.ArraySegment<byte> data,int channel)=>received+=data.Count;
            void Incoming(NetworkDiagnostics.MessageInfo info)
            {
                if(info.message is WorldTickMessage tick)
                {
                    if(tick.offset==0)ticks++;
                    tickBytes+=tick.data.Length;
                }
                else if(info.message is ActorMessage)Actor(info);
                else if(info.message is AttackMessage ack && requests.Remove(ack.Read().id))accepted++;
                else if(info.message is ProjectileRejectedMessage failure && requests.Remove(failure.id))
                {
                    rejected++;
                    Debug.Log($"UltraRifleReject shot={failure.id} reason={failure.reason}");
                }
            }
            void Outgoing(NetworkDiagnostics.MessageInfo info)
            {
                Actor(info);
                if(info.message is not AttackMessage message)return;
                var shot=message.Read();
                var actor=session.LocalActor;
                if(shot.attacker!=actor?.id || shot.weapon!=rifle.id || shot.volley!=null)return;
                var magazine=WeaponAmmunition.Magazine(actor,rifle.id);
                requests.Add(shot.id);
                peakPending=System.Math.Max(peakPending,requests.Count);
                if(requests.Count*rifle.ammoPerShot>magazine.rounds)overdraws++;
                if(magazine.rounds<=requests.Count*rifle.ammoPerShot || magazine.rounds==rifle.magazineSize)
                    Debug.Log($"UltraRifle shot={shot.id} rounds={magazine.rounds} revision={magazine.revision} inFlight={requests.Count}");
            }
            void Actor(NetworkDiagnostics.MessageInfo info)
            {
                if(info.message is not ActorMessage state || state.actor!=CampaignKeys.Ultra)return;
                actorMessages++;
                actorBytes+=info.bytes;
                if(state.baseSequence==0)full++;
            }
            public void Dispose()
            {
                NetworkDiagnostics.OutMessageEvent-=Outgoing;
                NetworkDiagnostics.InMessageEvent-=Incoming;
                transport.OnClientDataReceived-=Received;
                transport.OnClientDataSent-=Sent;
                long ms=(long)((Time.realtimeSinceStartupAsDouble-start)*1000);
                Debug.Log($"UltraRifleTotals accepted={accepted} rejected={rejected} pending={requests.Count} peak={peakPending} overdraws={overdraws}");
                Debug.Log($"UltraTraffic ms={ms} sent={sent} received={received} actorMessages={actorMessages} full={full} actorBytes={actorBytes} ticks={ticks} tickBytes={tickBytes}");
            }
        }

        IEnumerator UltraTogether(bool host)
        {
            deadline=Time.unscaledTime+165;
            evidence.stage="ultra-map";
            var session=runtime.Session;
            var rifle=OriginalWeaponIds.Runtime("autor",0);
            yield return PrepareRiflePair(host,"core",rifle);
            var root=FactoryContentSources.Require(session.World,"core").GetComponent<FactoryLevelRoot>();
            var catacombs=session.Travel.Points("core").Single(p=>p.id==CampaignKeys.CatacombDoor);
            Require(!catacombs.Available(session.World),"Катакомбы доступны до ключа");
            VerifyCoreFields(session.World,false,false);
            evidence.stage="ultra-terminal";
            if(host)
            {
                var point=root.Objects.Single(p=>p.Source.Id==CampaignInteraction.CoreTerminal ||
                    p.Source.Params.TryGetValue("scr",out string key) && key==CampaignInteraction.CoreTerminal);
                PlacePairPlayer(Approach(root,point,session.LocalActor));
                var panel=FactoryContentSources.Security(session.ServerWorld,"core").Panel(point.Id);
                yield return Until(()=>panel.Available(session.ServerWorld,session.ServerWorld.Find(session.LocalActor.id),
                    session.CurrentServerInteractionRoom("core")));
                double hold=panel.HoldSeconds(session.LocalActor);
                if(panel.RequiresHold)yield return new WaitForSecondsRealtime((float)hold);
                session.RequestPanel(point.Id,hold);
                yield return ReadPairLines(FactoryPanel.CoreReport,"UltraRead");
            }
            yield return Until(()=>session.World.campaign.conversations.Contains(FactoryPanel.CoreReport));
            VerifyCoreFields(session.World,true,false);
            evidence.stage="ultra-cogitator";
            if(host)
            {
                var safe=InventorySource.Resolve(session.ServerWorld,CampaignProgress.CogitatorSafe);
                if(safe.Part is ContainerState {AlarmArmed:true})
                {
                    Debug.Log("Проверка Стойла 88 снимает сигнализацию с "+safe.id);
                    FactoryPanel.AttachedTo(session.ServerWorld,safe.level,safe.id).ClearProtection(session.ServerWorld);
                    session.CommitWorld();
                    yield return Until(()=>InventorySource.Resolve(session.World,safe.id).Part is ContainerState {AlarmArmed:false});
                }
                yield return ClaimPairItem(safe.id,"item:kogit");
                yield return ReadPairLines("stableDialKogit","UltraRead");
            }
            yield return Until(()=>session.World.campaign.conversations.Contains("stableDialKogit") && !runtime.Hud.Dialogue.IsOpen);
            VerifyCoreFields(session.World,true,true);
            Debug.Log("UltraFields PASS coreD1…3, coreD4, coreD5");
            var rear=session.Travel.Points("core").First(p=>p.destination==UltraOrdnance.Level && p.Available(session.World));
            yield return CrossPairGate(rear);
            var arena=FactoryContentSources.Require(session.World,UltraOrdnance.Level).GetComponent<FactoryLevelRoot>();
            yield return FightRiflePair(arena,rifle,host,CampaignKeys.Ultra);
            // The final volley can land after the boss stops firing. Keep the same
            // test-only healing active through the loot transactions and return gate.
            var combat=runtime.Combat;
            float restored=0;
            void LastVolley(DamageResult result)
            {
                if(result.actor==session.LocalActor.id)restored+=RestoreTestShooter(session.LocalActor);
            }
            combat.DamageApplied+=LastVolley;
            try
            {
                yield return CollectUltraDrops(host,catacombs);
                yield return CrossPairGate(session.Travel.Find(rear.arrivalPoint,UltraOrdnance.Level));
            }
            finally{combat.DamageApplied-=LastVolley;}
            Debug.Log($"UltraLoot PASS {session.LocalActor.id} restored={restored:F1}");
            yield return CrossPairGate(session.Travel.Find(CampaignKeys.CatacombDoor,"core"));
            VerifyUltraWorld(session.World);
            Debug.Log("UltraExit PASS "+session.LocalActor.level);
        }

        IEnumerator CollectUltraDrops(bool host,TravelPoint catacombs)
        {
            var session=runtime.Session;
            deadline=Time.unscaledTime+90;
            evidence.stage="ultra-breakup";
            var previous=runtime.CommandSource;
            try
            {
                runtime.CommandSource=()=>default;
                yield return Until(()=>session.World.Find(CampaignKeys.Ultra).creature.breakup<80);
                var boss=session.World.Find(CampaignKeys.Ultra);
                bool key=InventorySource.Resolve(session.World,CampaignKeys.CatacombDrop)!=null;
                bool talisman=InventorySource.Resolve(session.World,TalismanDrop)!=null;
                bool open=catacombs.Available(session.World);
                Require(MachineDestruction.Pending(boss) && !key && !talisman && !open,
                    $"Разрушение Ультра-стража, поколение {boss.generation}, здоровье {boss.health}, остаток {boss.creature.breakup}, ключ {key}, талисман {talisman}, дверь {open}.");
                yield return Until(()=>InventorySource.Resolve(session.World,CampaignKeys.CatacombDrop)!=null &&
                    InventorySource.Resolve(session.World,TalismanDrop)!=null);
                Require(ActorPresence.Hidden(session.World.Find(CampaignKeys.Ultra)) && !catacombs.Available(session.World),
                    "Страж ещё виден или дверь уже открылась");
            }
            finally{runtime.CommandSource=previous;}
            evidence.stage="ultra-loot";
            if(!host)
            {
                yield return ClaimPairItem(TalismanDrop,"item:tmed");
                Require(!catacombs.Available(session.World),"Талисман открыл катакомбы");
                yield return ClaimPairItem(CampaignKeys.CatacombDrop,"item:key_cat");
            }
            yield return Until(()=>session.World.campaign.catacombKey && InventorySource.Resolve(session.World,CampaignKeys.CatacombDrop)==null);
            Require(catacombs.Available(session.World),"Дверь не открылась после подбора ключа");
        }

        IEnumerator CrossPairGate(TravelPoint gate)
        {
            var session=runtime.Session;
            evidence.stage="pair-gate-"+gate.id;
            Require(gate.Available(session.World),"Закрыт переход "+gate.id);
            PlacePairPlayer(gate.kind==TravelPointKind.Exit && gate.destination=="hub"
                ?new Vector2(gate.Bounds.center.x,gate.Bounds.yMin):gate.Arrival);
            yield return new WaitForSecondsRealtime(.4f+(float)gate.holdSeconds);
            Require(gate.Rejection(session.LocalActor)==null,"Недоступен переход "+gate.id);
            session.Travel.RequestVia(gate.id,gate.holdSeconds);
            yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending &&
                session.World.actors.Count(p=>p.player && p.connected && p.level==gate.destination)==2);
        }

        void VerifyCoreFields(WorldState world,bool terminal,bool cogitator)
        {
            for(int i=1;i<=4;i++)
            {
                var door=world.FindDoor("core:3,0:coreD"+i);
                bool closed=i==4 || !terminal;
                Require(door.Blocks==closed && door.Locked==closed,"Неверное состояние coreD"+i);
            }
            Require(world.FindDoor(CampaignProgress.CogitatorField).Blocks!=cogitator &&
                world.campaign.Done("storyStable",3)==cogitator,"Поле coreD5 и этап когитатора");
        }

        void VerifyUltraWorld(WorldState world)
        {
            VerifyCoreFields(world,true,true);
            Require(world.campaign.catacombKey && ActorPresence.Hidden(world.Find(CampaignKeys.Ultra)) &&
                InventorySource.Resolve(world,CampaignKeys.CatacombDrop)==null && InventorySource.Resolve(world,TalismanDrop)==null &&
                world.containers.Single(c=>c.id==CampaignKeys.UltraSafe).lockLevel==0 &&
                world.containers.Single(c=>c.id==CampaignKeys.UltraCase).lockLevel==0,
                "Не сохранились добыча и открытие тайников Ультра-стража");
        }

        void VerifyRestoredUltra()
        {
            var session=runtime.Session;
            VerifyUltraWorld(session.Lobby.Startup.Selected.CreateLiveWorld());
            VerifyUltraWorld(session.ServerWorld);
            VerifyUltraWorld(session.World);
            Require(InventoryJournal.Count(session.LocalActor,"item:key_cat")==1 &&
                InventoryJournal.Count(session.LocalActor,"item:tmed")==1,"Потеря или повтор добычи Ультра-стража");
            Debug.Log("UltraRestore PASS "+session.World.worldId);
        }
    }
}
