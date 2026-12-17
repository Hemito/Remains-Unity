using System;
using Mirror;
using Remains.Content;
using Remains.Domain;

namespace Remains.Networking
{
    public struct CraftRequest : NetworkMessage
    {
        public string world,station,scheme,operation;
        public int generation,lifecycle;
    }

    public sealed partial class CoopSession
    {
        public void RequestCraft(CraftingStation point,string scheme)
        {
            var actor=LocalActor;
            if(actor==null || !NetworkClient.isConnected || Travel.Pending || point.level!=actor.level) return;
            SendToServer(new CraftRequest {world=World.worldId,station=point.id,scheme=scheme,
                operation=Guid.NewGuid().ToString("N"),generation=actor.generation,lifecycle=actor.lifecycleSequence});
        }

        private void ReceiveCraft(NetworkConnectionToClient connection,CraftRequest message)
        {
            var actor=ConnectedActor(connection);
            if(ServerWorld==null || ServerWorld.worldId!=message.world || actor is not {player:true,connected:true,down:false} ||
                !Guid.TryParseExact(message.operation,"N",out _) || actor.generation!=message.generation ||
                actor.lifecycleSequence!=message.lifecycle || actor.health<=0) return;
            if(Pause.IsServerPaused(actor.level) || string.IsNullOrEmpty(message.scheme)) return;
            var room=CurrentServerInteractionRoom(actor.level);
            var point=CraftingStation.Resolve(ServerWorld,actor,room,message.station);
            if(point==null)return;
            if(message.scheme.StartsWith(AutoDoc.Prefix,StringComparison.Ordinal))
            {
                if(AutoDoc.TryCommit(ServerWorld,actor,point,room,message.scheme,"craft:"+message.operation))
                    PublishProgression(actor,alreadyMarked:true);
                return;
            }
            if(message.scheme.StartsWith(HubTrade.Prefix,StringComparison.Ordinal))
            {
                if(HubTrade.TryCommit(ServerWorld,actor,point,room,message.scheme,"craft:"+message.operation))
                    PublishProgression(actor,alreadyMarked:true);
                return;
            }
            if(message.scheme.StartsWith(ModelParts.Salvage,StringComparison.Ordinal) ||
                message.scheme.StartsWith(ModelParts.Restore,StringComparison.Ordinal))
            {
                if(ModelParts.TryCommit(ServerWorld,actor,point,room,message.scheme,"craft:"+message.operation))
                {
                    PublishHostWeaponState(actor);
                    QueueProgressionRecovery();
                }
                return;
            }
            if(message.scheme.StartsWith(WorkbenchRepair.Upgrade,StringComparison.Ordinal))
            {
                if(WorkbenchRepair.Improve(ServerWorld,actor,point,room,message.scheme,"craft:"+message.operation))
                {
                    PublishHostWeaponState(actor);
                    QueueProgressionRecovery();
                }
                return;
            }
            if(message.scheme.StartsWith(WorkbenchRepair.Prefix,StringComparison.Ordinal))
            {
                if(WorkbenchRepair.TryCommit(ServerWorld,actor,point,room,message.scheme.Substring(WorkbenchRepair.Prefix.Length),"craft:"+message.operation))
                {
                    PublishHostWeaponState(actor);
                    QueueProgressionRecovery();
                }
                return;
            }
            var recipe=CraftingCatalog.Load().Find(message.scheme);
            if(recipe==null || !recipe.TryCommit(ServerWorld,actor,point,room,"craft:"+message.operation)) return;
            QueueProgressionRecovery();
            if(SharedHostWorld) RaiseChanged(WorldChangeKind.Actors,new[]{"actors:"+actor.id});
        }
    }
}
