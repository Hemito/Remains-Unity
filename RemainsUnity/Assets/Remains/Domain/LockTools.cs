using System;
using UnityEngine;

namespace Remains.Domain
{
    // A selected stack is spent only after the coordinator has checked the exact target.
    public static class LockTools
    {
        public static int Kind(string definition)=>definition switch
        {
            "runa" or "item:runa"=>LockSkillRules.Mechanical,
            "reboot" or "item:reboot"=>LockSkillRules.Electronic,
            _=>0
        };

        // Interact.needRuna: never spend a consumable on a routine attempt via the hotkey.
        internal static bool NeedsQuickTool(int kind,int difficulty,int tier,CharacterProgression progress)=>
            kind is LockSkillRules.Mechanical or LockSkillRules.Electronic &&
            (difficulty-LockSkillRules.AttemptRating(kind,progress)>1 || tier>LockSkillRules.Mastery(kind,progress));

        public static ItemStack QuickTool(WorldState world,ActorState actor,InteractionTarget target)
        {
            if(actor?.progression==null || world==null || actor.down || actor.health<=0)return null;
            int kind;
            if(target.kind==InteractionKind.Door && world.FindDoor(target.id) is
                {Locked:true,CanInteract:true,open:false,alarmLevel:0,skillLock:{blocksRune:false} doorLock})
            {
                kind=doorLock.kind;
                if(!NeedsQuickTool(kind,doorLock.difficulty,doorLock.masterRank,actor.progression))return null;
            }
            else if((target.terminalBox ?? (target.kind==InteractionKind.Container?
                InventorySource.Resolve(world,target.id)?.Part as ContainerState:null)) is {trialSealed:false,AlarmArmed:false} box &&
                LockSkillRules.IsLocked(box) && !BlocksRune(box))
            {
                kind=LockSkillRules.Type(box);
                if(!NeedsQuickTool(kind,box.lockLevel,LockSkillRules.MasterRank(box),actor.progression))return null;
            }
            else if(target.kind==InteractionKind.Panel && target.panel?.NeedsQuickTool(actor.progression)==true)
                kind=target.panel.LockKind;
            else return null;
            foreach(var stack in actor.inventory)
                if(Kind(stack.definition)==kind && InventoryAvailability.Count(actor,stack)>0)return stack;
            return null;
        }

        private static bool Spend(WorldState world,ActorState actor,string itemId,string operation,int kind)
        {
            if(actor is not {player:true,connected:true,down:false,health:>0} || actor.revision==long.MaxValue ||
                kind is not (LockSkillRules.Mechanical or LockSkillRules.Electronic) ||
                string.IsNullOrEmpty(itemId) || InventoryTransactions.Contains(world,operation))return false;
            var stack=InventoryStacks.Find(actor,itemId);
            if(stack==null || Kind(stack.definition)!=kind ||
                !InventoryJournal.Debit(actor,operation,itemId,1))return false;
            WeaponInventory.ClearConsumedSelection(actor,stack.id);
            world.completedTransactions.Add(operation);
            actor.revision++;
            WorldChanges.Mark(world,actor);
            return true;
        }

        public static bool TryDoor(WorldState world,ActorState actor,DoorState door,IDoorAccessRule access,
            long revision,string itemId,string operation)
        {
            if(door is not {Locked:true,CanInteract:true,open:false,alarmLevel:0} || door.revision!=revision ||
                door.skillLock.blocksRune || revision==long.MaxValue || door.level!=actor.level || access.Rejection(actor,door)!=null ||
                !Spend(world,actor,itemId,operation,door.skillLock.kind))return false;
            door.skillLock.unlocked=true;
            door.revision++;
            WorldChanges.Mark(world,door);
            return true;
        }

        private static bool BlocksRune(ContainerState box)=>
            box.extensions!=null && box.extensions.TryGetValue("sourcePlacementParameters",out var source) &&
            source is Newtonsoft.Json.Linq.JObject data && data["noruna"]!=null;

        public static bool TryContainer(WorldState world,ActorState actor,ContainerState box,RoomLayout room,
            int attempt,string itemId,string operation)
        {
            if(box==null || BlocksRune(box) || box.trialSealed || box.AlarmArmed || !LockSkillRules.IsLocked(box) ||
                box.level!=actor.level || !(Vector2.SqrMagnitude(actor.Position-box.Position)<=4) ||
                attempt<0 || attempt==int.MaxValue || (box.lockAttempts??0)!=attempt ||
                FactoryPanel.InformationLock(box) && !FactoryPanel.Information(box).Available(world,actor,room) ||
                !Spend(world,actor,itemId,operation,LockSkillRules.Type(box)))return false;
            box.lockAttempts=attempt+1;
            box.lockLevel=0;
            WorldChanges.Mark(world,box);
            return true;
        }

        internal static bool TryTerminal(WorldState world,ActorState actor,FactoryPanel panel,RoomLayout room,
            int attempt,string itemId,string operation)
        {
            if(panel==null || panel.kind is PanelKind.Lift or PanelKind.Conversation or PanelKind.Pulse || !panel.RequiresHold || !panel.Available(world,actor,room))return false;
            world.factoryPanels.TryGetValue(panel.id,out var state);
            return state?.resolved!=true && (state?.attempts??0)==attempt && attempt>=0 && attempt<int.MaxValue &&
                Spend(world,actor,itemId,operation,panel.LockKind);
        }
    }
}
