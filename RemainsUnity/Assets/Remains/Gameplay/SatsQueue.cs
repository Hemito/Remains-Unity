using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Gameplay
{
    // Plans are ephemeral. Only the host's confirmed expenditure survives reconnects.
    public sealed class SatsQueue
    {
        private readonly List<SatsTarget> targets=new();
        private string world,player,level,item;
        private int generation,lifecycle,remaining,steps;
        private float price;
        public bool Active=>player!=null;
        public bool Planning {get;private set;}
        public ActorState Inspected {get;private set;}
        public int Count=>targets.Count;
        public float Reserved=>Count==0?0:price*(Count-1+remaining/(float)steps);

        public void Cancel(CoopSession session,ActorState actor)
        {
            if(Count>0 && actor?.id==player && session.World?.worldId==world) session.ReservePlan(actor,false);
            Reset();
        }

        internal void Reset()
        {
            Inspected=null;targets.Clear();player=null;Planning=false;remaining=0;
        }

        public void Step(CoopSession session,CombatController combat,RoomLayout room,ActorState actor,IReadOnlyList<ActorState> frame,ref PlayerCommand command)
        {
            Inspected=null;
            if(!Active && !command.sats) return;
            if(Active && (session.World.worldId!=world || actor.id!=player || actor.level!=level ||
                actor.generation!=generation || actor.lifecycleSequence!=lifecycle || actor.equippedWeaponItem!=item ||
                command.strike || command.grenade || command.reload || command.telekinesis))
            {Cancel(session,actor);return;}
            if(actor.down || Stimulants.AttackBlocked(actor) || actor.health<=0 || BedRest.Active(actor) || ActorHoldRules.Active(actor) ||
                HeldItemSelection.HasSelection(actor) || WeaponInventory.Selected(actor) is not { } selected)
            {Cancel(session,actor);return;}
            command.fire=false;
            var definition=WeaponCatalog.Get(selected.definition);
            if(!session.HostSpendsShot(actor,definition) ||
                !ProgressionCatalog.Original.PlanPrice(actor.progression,definition.id,out price,out steps))
            {
                if(command.sats) session.ShowNotice(GameLocalization.Text("info:noSats[0]/n[0]","Оружие не поддерживается З.П.С.",nameof(SatsQueue)));
                Cancel(session,actor);return;
            }
            if(!Active)
            {
                world=session.World.worldId;player=actor.id;level=actor.level;item=selected.id;
                generation=actor.generation;lifecycle=actor.lifecycleSequence;Planning=true;
                return;
            }
            if(command.sats)
            {
                if(!Planning || Count==0) {Cancel(session,actor);return;}
                Planning=false;
            }
            if(Planning)
            {
                if(command.hasAim && actor.progression?.installedModules.Contains("item:mod_analis")==true)
                {
                    var hovered=SatsTarget.UnderCursor(frame,actor,command.aim,room);
                    if(hovered!=null && SatsTarget.Reachable(actor,room,definition.range,InventorySource.BodyBounds(hovered).center))
                        Inspected=hovered;
                }
                if(command.planUndo && Count>0)
                {
                    targets.RemoveAt(Count-1);
                    if(Count==0) session.ReservePlan(actor,false);
                }
                else if(command.planClick && command.hasAim && Reserved+price<=SatsPoints.Available(actor)+.0001f)
                {
                    var target=SatsTarget.Pick(session.World,actor,command.aim,room);
                    if(!target.Resolve(session.World,actor,room,definition.range,out _)) return;
                    if(Count==0) {session.ReservePlan(actor,true);remaining=steps;}
                    targets.Add(target);
                }
                return;
            }
            if(combat.ShotCooldownRemaining>0 || session.HasPendingWeaponShots(item) || combat.Reload.Active) return;
            int index=SatsTarget.FirstAvailable(targets,session.World,actor,room,definition.range,out var point);
            if(index<0) {Cancel(session,actor);return;}
            if(index>0) {targets.RemoveRange(0,index);remaining=steps;}
            if(price/steps>SatsPoints.Available(actor)+.0001f) {Cancel(session,actor);return;}
            if(!combat.Fire(actor,point,sats:targets[0]))
            {
                if(!combat.Preparing) Cancel(session,actor);
                return;
            }
            if(--remaining==0) RemoveFirst(session,actor);
        }

        private void RemoveFirst(CoopSession session,ActorState actor)
        {
            if(Count==1) {Cancel(session,actor);return;}
            targets.RemoveAt(0);remaining=steps;
        }
    }
}
