using Mirror;
using Remains.Content;
using Remains.Domain;

namespace Remains.Networking
{
    public struct DialogueRead : NetworkMessage
    {
        public string world,branch,actor,dialogue;
        public int generation,lifecycle;
    }
    public sealed partial class CoopSession
    {
        public void FinishDialogue(string dialogue)
        {
            var actor=LocalActor;
            if(actor==null || World?.campaign==null)return;
            SendToServer(new DialogueRead{world=World.worldId,branch=World.branchId,actor=actor.id,
                generation=actor.generation,lifecycle=actor.lifecycleSequence,dialogue=dialogue});
        }

        private System.Func<string,RoomLayout> campaignInteractionRoom;

        private void ObserveCampaign()
        {
            bool changed=false;
            bool boardingChecked=false,boarded=false;
            System.Collections.Generic.List<string> rewards=null;
            foreach(var actor in ServerPlayers)
            {
                if(!actor.connected || actor.down || actor.health<=0 || Pause.IsServerPaused(actor.level))continue;
                if(!boardingChecked && ServerWorld.campaign.boarding is {} scene && scene.Includes(actor))
                {
                    boardingChecked=true;
                    double clock=LevelTime.ReadServer(ThunderBoarding.Level);
                    if(scene.Ready(clock))
                    {
                        bool transfer=scene.phase==ThunderBoarding.Phase.Pulling;
                        bool advanced=scene.Advance(ServerWorld,ServerPlayers,clock,
                            transfer?CurrentServerInteractionRoom(ThunderBoarding.Level):null,
                            transfer?FactoryArrival.BoardingDeck(ServerWorld):null);
                        changed|=advanced;
                        boarded=transfer && advanced;
                    }
                }
                long revision=actor.revision;
                changed|=FactoryContentSources.EnterCampaignArea(ServerWorld,actor,Mechanisms.Trials,
                    actor.level==EnclavePostState.Level || CampaignMeeting.Dialogue(actor.level)!=null?LevelTime.ReadServer(actor.level):null,
                    campaignInteractionRoom??=CurrentServerInteractionRoom);
                if(actor.level=="begin" && TunnelFlashlight.For(ServerWorld.campaign,actor) is {collected:false} lamp &&
                    lamp.TryCollect(ServerWorld.campaign,actor,LevelTime.ReadServer("begin")))
                {
                    Remains.Gameplay.HeldItemPose.Aim(actor,actor.Position+new UnityEngine.Vector2(3,1),CurrentServerInteractionRoom("begin"));
                    changed=true;
                }
                // Advance awards the entry checkpoint to the whole party before individual observation.
                if(actor.revision==revision && !(boarded && actor.level==ThunderBoarding.Level))continue;
                progressionRecoveryPending=true;
                if(SharedHostWorld)(rewards??=new()).Add("actors:"+actor.id);
            }
            if(changed)CommitCampaignArea();
            if(rewards!=null)RaiseChanged(WorldChangeKind.Actors,rewards);
        }

        internal void CommitCampaignArea()
        {
            CommitWorld();
            if(SharedHostWorld)RaiseChanged(WorldChangeKind.Skeleton,null);
        }

        private void ReceiveDialogue(NetworkConnectionToClient connection,DialogueRead message)
        {
            var actor=PurchaseActor(connection,message.world,message.actor,message.generation,message.lifecycle);
            if(actor==null || ServerWorld.campaign==null || ServerWorld.branchId!=message.branch)return;
            if(message.dialogue==TutorialStation.Confirm)
            {
                if(actor.level=="begin" && !Pause.IsServerPaused(actor.level) &&
                    TutorialStation.Acknowledge(ServerWorld.campaign,actor,LevelTime.ReadServer(actor.level)))
                    CommitCampaignArea();
                return;
            }
            if(message.dialogue==TunnelLesson.ConfirmExit)
            {
                if(actor.level!="begin" || Pause.IsServerPaused(actor.level) ||
                    !TunnelLesson.Confirm(ServerWorld.campaign,actor,LevelTime.ReadServer(actor.level),CampaignCatalog.Load(),out int reward))return;
                if(reward>0)AwardSharedExperience(actor.level,reward,TunnelLesson.Exit);
                CommitCampaignArea();
                return;
            }
            if(message.dialogue==CampaignFinal.Descent)
            {
                if(CampaignRoute.Accompanies(actor,CampaignFinal.Reactor) && !Pause.IsServerPauseRequested(actor.level) &&
                    CampaignFinal.BeginDescent(ServerWorld.campaign,actor.level))CommitCampaignArea();
                return;
            }
            if(CampaignRoute.Departure(message.dialogue)!=null)
            {
                if(Travel.FinishDeparture(actor,message.dialogue))CommitCampaignArea();
                return;
            }
            if(message.dialogue==ThunderBoarding.Dialogue && Pause.IsServerPaused(actor.level))return;
            bool legacyHall=message.dialogue=="dialAlicorn1" && CampaignMeeting.Find(ServerWorld.campaign,actor.level)==null;
            int xp;
            if(message.dialogue==PhoenixFriendship.Greeting)
            {
                if(!PhoenixFriendship.Befriend(ServerWorld.campaign,actor.level,actor,CampaignCatalog.Load(),out xp))return;
                WorldChanges.Mark(ServerWorld,actor);
            }
            else if(!CampaignProgress.Finish(ServerWorld.campaign,actor.level,message.dialogue,CampaignCatalog.Load(),out xp,
                message.dialogue is EnclavePostState.Dialogue or TunnelLesson.Jump or MentorVisit.First or
                    ObserverDeparture.First or ObserverDeparture.Last or CouncilVisit.Invitation or CouncilVisit.Dialogue or ThunderBoarding.Dialogue
                    ?LevelTime.ReadServer(actor.level):null,actor.id,ServerPlayers))return;
            if(message.dialogue=="dialCanter5")Mechanisms.Trials.Supply.CanterMeeting(ServerWorld.campaign,actor.level);
            if(legacyHall)AlicornFields.WakeHall(ServerWorld);
            if(message.dialogue==LostPistol.Offer)
                foreach(var member in ServerPlayers)
                    if(member.inventory.Exists(i=>i.definition==LostPistol.Pistol && i.weaponState!=null))
                        LostPistol.Found(ServerWorld.campaign,LostPistol.Pistol);
            CampaignOrders.GrantPickup(ServerWorld,actor,message.dialogue);
            if(message.dialogue==CampaignPatient.Report)CampaignPatient.Grant(ServerWorld,actor);
            if(message.dialogue==Hydroponics.Report)
            {
                Hydroponics.Grant(actor,CampaignCatalog.Load());
                WorldChanges.Mark(ServerWorld,actor);
            }
            if(message.dialogue=="begDialCP")CampaignProgress.UnlockDoors(ServerWorld,"begin","begDoor");
            if(message.dialogue==TunnelLesson.Jump)
            {
                foreach(var member in ServerPlayers)
                    if(CampaignProgress.TeachAirJump(member))
                    {
                        WorldChanges.Mark(ServerWorld,member);
                        if(SharedHostWorld)RaiseChanged(WorldChangeKind.Actors,new[]{"actors:"+member.id});
                    }
            }
            if(message.dialogue=="dialFin1")CampaignFinal.OpenFields(ServerWorld,"pi_atk","piF2");
            CampaignStorm.Apply(ServerWorld,actor,message.dialogue);
            PiConversations.Grant(ServerWorld,actor,message.dialogue);
            if(message.dialogue==GraveOpening.Dialogue)GraveOpening.Award(ServerWorld,ServerPlayers);
            if(message.dialogue=="dialEncl4")CampaignKeys.UnlockDepot(ServerWorld);
            if(message.dialogue is "vendor_armor_help2" or "dialHelpCovert4")
            {
                if(message.dialogue=="vendor_armor_help2")InventoryStacks.Add(actor,SharedInventory.Create("item:money",10000));
                else
                {
                    InventoryStacks.Add(actor,SharedInventory.Create("item:potHP",1));
                    InventoryStacks.Add(actor,SharedInventory.Create("item:potMP",1));
                }
                actor.revision++;
                WorldChanges.Mark(ServerWorld,actor);
            }
            if(message.dialogue=="vendor_bar_mane")
            {
                InventoryStacks.Add(actor,SharedInventory.Create("item:money",5000));
                InventoryStacks.Add(actor,SharedInventory.Create("item:binoc",1));
                actor.revision++;
                WorldChanges.Mark(ServerWorld,actor);
            }
            if(xp>0)AwardSharedExperience(actor.level,xp,message.dialogue);
            CommitWorld();
            if(SharedHostWorld)RaiseChanged(WorldChangeKind.Skeleton,null);
        }
    }
}
