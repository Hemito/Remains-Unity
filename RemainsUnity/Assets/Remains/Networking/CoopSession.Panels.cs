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
            if(layout==null || string.IsNullOrEmpty(message.id)) return;
            var panel=layout.Panel(message.id)??FactoryPanel.AttachedTo(world,actor.level,message.id);
            if(!message.interaction.MatchesPanel(world,actor,panel,CurrentServerInteractionRoom(actor.level))) return;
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
                if(result==FactoryPanel.Result.Triggered)
                    FactorySecurity.Signal(world,new FactorySignal {id=panel.id,level=actor.level,x=panel.area.center.x,
                        y=panel.area.yMin,started=LevelTime.ReadServer(actor.level)});
                if(result==FactoryPanel.Result.Success)
                {
                    if(!panel.Attached && (panel.kind is PanelKind.Cell or PanelKind.Alarm)) world.disabledDeviceCount++;
                    if(panel.kind==PanelKind.Robots) layout.Control(world,panel.id,state.allied,AwardCreatureExperience);
                    if(panel.kind==PanelKind.Locks) layout.Unlock(world,panel.id);
                    if(first && panel.kind==PanelKind.Data) layout.ReadData(world,actor,panel.id);
                    if(first && panel.kind==PanelKind.Trigger)layout.ActivateSwitch(world,panel.id,Hazards.TriggerScript);
                    else if(first && !usedTool) AwardSkillPractice(actor,panel.kind==PanelKind.Alarm?"sneak":"science");
                }
                CommitWorld();
            }
            if(panel.kind==PanelKind.Trigger)return;
            connection.Send(new PanelReply {kind=panel.kind,allied=state.allied,result=result,remaining=state.remaining});
        }

        private void ShowPanelResult(PanelReply reply)
        {
            string Text(string key,string source)=>GameLocalization.Text("info:"+key+"[0]/n[0]",source,nameof(CoopSession));
            ShowNotice(reply.kind==PanelKind.Alarm?reply.result switch
            {
                FactoryPanel.Result.Triggered=>Text("signalZhopa","Сработала сигнализация!"),
                FactoryPanel.Result.Retry=>Text("signalFail","Не удалось отключить сигнализацию."),
                _=>Text("signalOff","Сигнализация отключена.")
            }:reply.result!=FactoryPanel.Result.Success?LockAttemptNotice(false,reply.remaining==0,reply.remaining):
                reply.allied?GameLocalization.Text("eff:security[0]/n[0]","Эксперт по безопасности",nameof(CoopSession)):
                reply.kind==PanelKind.Robots?Text("term1Act","Системы безопасности отключены"):
                reply.kind==PanelKind.Locks?Text("term2Act","Замки отключены."):LockAttemptNotice(true,false,null));
        }
    }
}
