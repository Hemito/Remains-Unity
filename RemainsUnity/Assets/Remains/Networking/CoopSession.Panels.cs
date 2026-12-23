using Mirror;
using Remains.Content;
using Remains.Domain;

namespace Remains.Networking
{
    public struct InteractionAttempt
    {
        public string world,branch,actor,level;
        public int generation,lifecycle,attempt;
        public double heldSeconds;

        public InteractionAttempt(WorldState state,ActorState player,int revision,double duration)
        {
            world=state.worldId;branch=state.branchId;actor=player.id;level=player.level;
            generation=player.generation;lifecycle=player.lifecycleSequence;
            attempt=revision;heldSeconds=duration;
        }

        public bool Current(WorldState state,ActorState player)=>
            state!=null && world==state.worldId && branch==state.branchId &&
            player is {player:true,connected:true,down:false,health:>0} && actor==player.id && level==player.level &&
            generation==player.generation && lifecycle==player.lifecycleSequence &&
            double.IsFinite(heldSeconds) && heldSeconds>=0 && attempt>=0 && attempt<int.MaxValue;

        public bool MatchesPanel(WorldState state,ActorState player,FactoryPanel panel,RoomLayout room)
        {
            if(!Current(state,player) || panel==null || panel.kind==PanelKind.TrialHelp ||
                !panel.AcceptsDuration(player,heldSeconds))return false;
            state.factoryPanels.TryGetValue(panel.id,out var current);
            return attempt==(current?.attempts??0) && panel.Available(state,player,room);
        }
    }

    public struct PanelRequest : NetworkMessage
    {
        public string id;
        public InteractionAttempt interaction;
    }

    public struct PanelReply : NetworkMessage
    {
        public PanelKind kind;
        public bool allied;
        public FactoryPanel.Result result;
        public int? remaining;
    }

    public sealed partial class CoopSession
    {
        public void RequestPanel(string id,double heldSeconds)
        {
            var actor=LocalActor;
            if(FactoryContentSources.Security(World,actor.level)?.Panel(id) is {kind:PanelKind.TrialHelp} help)
            {
                if(World.trials==null || !World.trials.TryGetValue(actor.level,out var progress))
                {
                    UnityEngine.Debug.LogWarning($"Терминал {id}: нет прогресса испытания {actor.level}.");
                    return;
                }
                var room=FactoryContentSources.Require(World,actor.level).GetComponent<FactoryLevelRoot>().Prepared.Physics;
                ShowNotice(TrialInstructions.Read(progress,room,help.area.center));
                return;
            }
            World.factoryPanels.TryGetValue(id,out var state);
            SendToServer(new PanelRequest {id=id,interaction=new InteractionAttempt(World,actor,state?.attempts??0,heldSeconds)});
        }

        private void ReceivePanel(NetworkConnectionToClient connection,PanelRequest message)
        {
            var world=ServerWorld;
            var actor=ConnectedActor(connection);
            if(!message.interaction.Current(world,actor) || Pause.IsServerPaused(actor.level)) return;
            var layout=FactoryContentSources.Security(world,actor.level);
            if(string.IsNullOrEmpty(message.id))return;
            bool camp=actor.level=="hub" && world.campaign!=null;
            if(!camp && layout==null)return;
            var panel=camp?CampResidents.Load(world).Find(message.id):
                layout.Panel(message.id)?.ForWorld(world)??FactoryPanel.AttachedTo(world,actor.level,message.id);
            if(panel==null)return;
            var room=CurrentServerInteractionRoom(actor.level);
            if(!message.interaction.MatchesPanel(world,actor,panel,room))return;
            if(panel.kind==PanelKind.Phoenix)
            {
                if(!PhoenixFriendship.Feed(world,actor,panel,room,out bool fed))return;
                CommitWorld();
                if(SharedHostWorld)RaiseChanged(WorldChangeKind.Skeleton,null);
                if(!fed || world.campaign.phoenix.fed.Count<PhoenixFriendship.Required)
                    connection.Send(new PanelReply {kind=PanelKind.Phoenix,result=fed?FactoryPanel.Result.Success:FactoryPanel.Result.Retry});
                return;
            }
            if(panel.kind is PanelKind.Conversation or PanelKind.Pulse or PanelKind.DarkSphere or PanelKind.RetreatingSafe)
            {
                if(panel.kind==PanelKind.RetreatingSafe)
                {
                    if(!AwaySafe.Touch(world,panel,actor,room,LevelTime.ReadServer(actor.level)))return;
                }
                else if(panel.kind==PanelKind.DarkSphere)
                {
                    if(!panel.BindSphere(world,actor,room))return;
                }
                else if(panel.kind==PanelKind.Pulse)
                {
                    if(!panel.Discharge(world,actor,room))return;
                }
                else if(!panel.BeginConversation(world,actor,room))return;
                CommitWorld();
                if(SharedHostWorld)RaiseChanged(WorldChangeKind.Skeleton,null);
                return;
            }
            CompletePanel(connection,actor,layout,panel,false);
        }

        private void CompletePanel(NetworkConnectionToClient connection,ActorState actor,FactorySecurity layout,
            FactoryPanel panel,bool usedTool)
        {
            var world=ServerWorld;
            if(!world.factoryPanels.TryGetValue(panel.id,out var state)) state=new PanelState();
            bool first=!state.resolved;
            var result=layout.AttemptPanel(world,panel,state,actor,lockRolls,usedTool);
            if(result!=FactoryPanel.Result.Locked)
            {
                if(panel.Mechanical && result==FactoryPanel.Result.Retry)
                    state.lockHealth=ApplyFailedLockCost(actor,panel.LockKind,panel.Difficulty,state.lockHealth,panel.id,state.attempts-1,lockRolls);
                if(result==FactoryPanel.Result.Triggered)
                    FactorySecurity.Signal(world,new FactorySignal {id=panel.id,level=actor.level,x=panel.area.center.x,
                        y=panel.area.yMin,started=LevelTime.ReadServer(actor.level)});
                if(result==FactoryPanel.Result.Success)
                {
                    if(!panel.Attached && (panel.kind is PanelKind.Cell or PanelKind.Alarm)) world.disabledDeviceCount++;
                    if(panel.kind==PanelKind.Robots) layout.Control(world,panel.id,state.allied,AwardCreatureExperience);
                    if(first && panel.kind==PanelKind.Locks) layout.Unlock(world,panel.id);
                    if(first && panel.kind==PanelKind.Data) layout.ReadData(world,actor,panel.id);
                    if(first && panel.Mechanical)
                    {
                        if(panel.kind==PanelKind.Captive)
                        {
                            var award=CampaignCaptives.Rescue(world.campaign,panel.id);
                            AwardGroup(actor.level,award.experience,panel.id,award.points);
                        }
                        if(panel.RequiresHold && !usedTool)AwardSkillPractice(actor,LockSkillRules.SkillId(panel.LockKind));
                    }
                    else if(first && panel.kind==PanelKind.Trigger)layout.ActivateSwitch(world,panel.id,Hazards.TriggerScript);
                    else if(first && !usedTool && !panel.OpenTerminal) AwardSkillPractice(actor,panel.kind==PanelKind.Alarm?"sneak":"science");
                }
                CommitWorld();
            }
            if(panel.Mechanical)
            {
                if(panel.RequiresHold)connection.Send(new ContainerUnlockReply{unlocked=result==FactoryPanel.Result.Success,jammed=state.lockHealth==0});
                return;
            }
            if(panel.kind==PanelKind.Trigger || panel.OpenTerminal)return;
            connection.Send(new PanelReply {kind=panel.kind,allied=state.allied,result=result,remaining=state.remaining});
        }

        private void ShowPanelResult(PanelReply reply)=>ShowNotice(PanelNotice(reply));

        internal static string PanelNotice(PanelReply reply)
        {
            if(reply.kind==PanelKind.Phoenix)
                return reply.result==FactoryPanel.Result.Success?GameLocalization.Original("txt:phoenixFeed2[0]/n[0]"):
                    GameLocalization.Original("txt:phoenixFeed1[0]/n[0]");
            if(reply.kind==PanelKind.Alarm)
                return reply.result switch
                {
                    FactoryPanel.Result.Triggered=>GameLocalization.Original("info:signalZhopa[0]/n[0]"),
                    FactoryPanel.Result.Success=>GameLocalization.Original("info:signalOff[0]/n[0]"),
                    _=>GameLocalization.Original("info:signalFail[0]/n[0]")
                };
            if(reply.result!=FactoryPanel.Result.Success)
                return reply.remaining.HasValue?LockAttemptNotice(false,false,reply.remaining):
                    GameLocalization.Original("info:unTermLockFail2[0]/n[0]");
            return reply.kind switch
            {
                PanelKind.Robots when reply.allied=>GameLocalization.Original("eff:security[0]/n[0]"),
                PanelKind.Robots=>GameLocalization.Original("info:term1Act[0]/n[0]"),
                PanelKind.Locks=>GameLocalization.Original("info:term2Act[0]/n[0]"),
                PanelKind.Cell=>GameLocalization.Original("info:robocellOff[0]/n[0]"),
                _=>GameLocalization.Original("info:unTermLock[0]/n[0]")
            };
        }
    }
}
