using System;
using Mirror;
using Remains.Content;
using Remains.Domain;

namespace Remains.Networking
{
    public struct WeaponRepairRequest : NetworkMessage
    {
        public string world,kit,weapon,operation;
        public int generation,lifecycle;
    }

    public enum WeaponRepairResult : byte { Unavailable, Unsupported, Full, Repaired }
    public struct WeaponRepairReply : NetworkMessage
    {
        public WeaponRepairResult result;
        public string weapon;
        public int percent;
    }

    public sealed partial class CoopSession
    {
        public void RequestWeaponRepair(string kit)
        {
            if(LocalActor is not {connected:true,down:false} actor || actor.health<=0 ||
                World==null || !NetworkClient.isConnected || Travel.Pending) return;
            SendToServer(new WeaponRepairRequest {world=World.worldId,kit=kit,weapon=actor.equippedWeaponItem,
                generation=actor.generation,lifecycle=actor.lifecycleSequence,operation=Guid.NewGuid().ToString("N")});
        }

        private void ReceiveWeaponRepair(NetworkConnectionToClient connection,WeaponRepairRequest request)
        {
            if(ServerWorld==null || ServerWorld.worldId!=request.world ||
                !Guid.TryParseExact(request.operation,"N",out _)) return;
            var actor=ConnectedActor(connection);
            if(
                actor is not {player:true,connected:true,down:false} || actor.health<=0 ||
                actor.generation!=request.generation || actor.lifecycleSequence!=request.lifecycle ||
                Pause.IsServerPaused(actor.level)) return;
            string transaction="weapon-repair:"+request.operation;
            if(InventoryTransactions.Contains(ServerWorld,transaction)) return;

            var kit=InventoryStacks.Find(actor,request.kit);
            if(kit?.definition is not ("rep" or "item:rep") || InventoryAvailability.Count(actor,kit)==0) return;
            var weapon=WeaponInventory.Selected(actor);
            if(weapon?.id!=request.weapon || weapon?.weaponState==null ||
                !WeaponInventory.Available(actor,weapon.definition) ||
                OriginalWear(actor,WeaponCatalog.Get(weapon.definition)) is not {CanRepair:true} profile)
            {
                connection.Send(new WeaponRepairReply {result=WeaponRepairResult.Unsupported});
                return;
            }

            var result=ApplyWeaponRepairKit(actor,kit,weapon,profile,transaction);
            if(result==WeaponRepairResult.Unavailable) return;
            int percent=0;
            if(result==WeaponRepairResult.Repaired)
            {
                percent=(int)Math.Round(weapon.weaponState.conditionFraction.Value*100,MidpointRounding.AwayFromZero);
                actor.revision++;
                ServerWorld.completedTransactions.Add(transaction);
                PublishHostWeaponState(actor);
                QueueProgressionRecovery();
            }
            connection.Send(new WeaponRepairReply {result=result,weapon=weapon.definition,percent=percent});
        }

        internal static WeaponRepairResult ApplyWeaponRepairKit(ActorState actor,ItemStack kit,ItemStack weapon,
            WeaponWear profile,string transaction)
        {
            if(!profile.CanRepair) return WeaponRepairResult.Unsupported;
            var state=weapon.weaponState;
            state.InitializeCondition(weapon);
            double condition=state.conditionFraction.Value;
            if(condition==1) return WeaponRepairResult.Full;
            double repaired=profile.AfterRepair(condition,ProgressionCatalog.Original.WeaponRepairMultiplier(actor.progression));
            if(repaired<=condition) return WeaponRepairResult.Unsupported;
            if(!SharedInventory.Consume(actor,kit.definition,kit.id,transaction)) return WeaponRepairResult.Unavailable;
            state.conditionFraction=repaired;
            return WeaponRepairResult.Repaired;
        }

        private void ShowWeaponRepair(WeaponRepairReply reply)
        {
            const string context=nameof(CoopSession);
            switch(reply.result)
            {
                case WeaponRepairResult.Repaired:
                    ShowNotice(GameLocalization.Text("info:repairWeapon[0]/n[0]","@1 отремонтировано (состояние @2%)",context)
                        .Replace("@2",reply.percent.ToString(System.Globalization.CultureInfo.CurrentCulture))
                        .Replace("@1",ItemTextCatalog.Load().Name(reply.weapon,context)));
                    break;
                case WeaponRepairResult.Full:
                    ShowNotice(GameLocalization.Text("info:noRepair[0]/n[0]","Ремонт не требуется",context));
                    break;
                case WeaponRepairResult.Unsupported:
                    ShowNotice(GameLocalization.Text("info:noRepair2[0]/n[0]","Это оружие не получится отремонтировать",context));
                    break;
            }
        }
    }
}
