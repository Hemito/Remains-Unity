using Mirror;
using Remains.Domain;

namespace Remains.Networking
{
    public struct ReturnToPony : NetworkMessage
    {
        public string world,branch,actor;
        public int generation,lifecycle;
    }

    public sealed partial class CoopSession
    {
        public void RequestReturnToPony()
        {
            var actor=LocalActor;
            if(!RatForm.Active(actor) || Travel.Pending || !NetworkClient.isConnected)return;
            SendToServer(new ReturnToPony {world=World.worldId,branch=World.branchId,actor=actor.id,
                generation=actor.generation,lifecycle=actor.lifecycleSequence});
        }

        private void ReceiveReturn(NetworkConnectionToClient connection,ReturnToPony request)
        {
            var actor=PurchaseActor(connection,request.world,request.actor,request.generation,request.lifecycle);
            if(actor==null || ServerWorld.branchId!=request.branch || Pause.IsServerPaused(actor.level))return;
            EndTransformation(actor);
        }

        internal void EndTransformation(ActorState actor)
        {
            if(RatForm.Active(actor) && RatForm.TryReturn(actor,CurrentServerInteractionRoom(actor.level)))
                PublishProgression(actor);
        }
    }
}
