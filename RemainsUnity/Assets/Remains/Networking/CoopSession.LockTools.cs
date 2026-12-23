using System;
using Mirror;
using Remains.Content;
using Remains.Domain;

namespace Remains.Networking
{
    public struct LockToolRequest : NetworkMessage
    {
        public InteractionAttempt interaction;
        public InteractionKind kind;
        public string target,item,operation;
        public long doorRevision;
    }

    public sealed partial class CoopSession
    {
        public static string LockToolPrompt()=>GameLocalization.UiText("items.unlock.target",
            "Наведите курсор на подходящий замок или терминал и нажмите клавишу взаимодействия.",nameof(CoopSession));

        public void RequestLockTool(string item,InteractionTarget target)
        {
            var actor=LocalActor;
            if(actor==null || World==null || !NetworkClient.isConnected || Pause.IsPaused(actor.level))return;
            var kind=target.terminalBox!=null?InteractionKind.Container:target.kind;
            string id=target.terminalBox?.id??target.id;
            int attempts=0;long revision=0;
            if(kind==InteractionKind.Door && World.FindDoor(id) is {Locked:true} door) revision=door.revision;
            else if(kind==InteractionKind.Container && InventorySource.Resolve(World,id) is {HasSkillLock:true} box)
                attempts=box.LockAttempts;
            else if(kind==InteractionKind.Panel && target.panel?.RequiresHold==true)
            {
                World.factoryPanels.TryGetValue(id,out var state);
                attempts=state?.attempts??0;
            }
            else {ShowNotice(LockToolRejected());return;}
            PublishActor(actor);
            SendToServer(new LockToolRequest{kind=kind,target=id,item=item,doorRevision=revision,
                interaction=new InteractionAttempt(World,actor,attempts,0),operation=Guid.NewGuid().ToString("N")});
        }

        private static string LockToolRejected()=>GameLocalization.UiText("items.unlock.rejected",
            "Этот инструмент здесь не подходит или цель уже недоступна.",nameof(CoopSession));

        private void ReceiveLockTool(NetworkConnectionToClient connection,LockToolRequest message)
        {
            var world=ServerWorld;
            var actor=ConnectedActor(connection);
            if(!message.interaction.Current(world,actor) || Pause.IsServerPaused(actor.level) ||
                !Guid.TryParseExact(message.operation,"N",out _) || string.IsNullOrEmpty(message.target) ||
                InventoryTransactions.Contains(world,message.operation))return;
            bool accepted=false;
            if(message.kind==InteractionKind.Door)
                accepted=LockTools.TryDoor(world,actor,world.FindDoor(message.target),Rules.DoorAccess,
                    message.doorRevision,message.item,message.operation);
            else if(message.kind==InteractionKind.Container &&
                InventorySource.Resolve(world,message.target)?.Part is ContainerState box)
                accepted=LockTools.TryContainer(world,actor,box,CurrentServerInteractionRoom(actor.level),
                    message.interaction.attempt,message.item,message.operation);
            else if(message.kind==InteractionKind.Panel)
            {
                var layout=FactoryContentSources.Security(world,actor.level);
                var panel=layout?.Panel(message.target)?.ForWorld(world);
                if(LockTools.TryTerminal(world,actor,panel,CurrentServerInteractionRoom(actor.level),
                    message.interaction.attempt,message.item,message.operation))
                {
                    CompletePanel(connection,actor,layout,panel,true);
                    return;
                }
            }
            if(!accepted){connection.Send(new NoticeMessage{text=LockToolRejected()});return;}
            CommitWorld();
            connection.Send(new ContainerUnlockReply{unlocked=true});
        }
    }
}
