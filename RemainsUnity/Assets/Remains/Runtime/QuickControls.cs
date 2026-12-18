using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Runtime
{
    internal sealed class QuickControls
    {
        private readonly QuickWheel wheel=new();
        private readonly QuickConsumables items=new(ExportedContentCatalog.Load());
        private readonly CoopSession session;
        private readonly ItemShortcutActions actions;
        private readonly InputPreferences input;
        private readonly CameraZoom zoom;
        private double deadline;
        private string shownItem;
        private bool waitForRelease,waitForTelekinesisRelease;

        internal QuickControls(CoopSession session,ItemShortcutActions actions,InputPreferences input,CameraZoom zoom)
        {this.session=session;this.actions=actions;this.input=input;this.zoom=zoom;}

        internal void Cancel(QuickSelectionView view)
        {
            if(wheel.Active || shownItem!=null)view?.Hide();
            wheel.Clear();shownItem=null;
        }

        public void Step(ActorState actor,QuickSelectionView view,InteractionTarget target,bool blocked,ref PlayerCommand command)
        {
            if(waitForRelease)
            {
                waitForRelease=command.fire && !command.planClick;
                if(waitForRelease)command.fire=false;
            }
            if(waitForTelekinesisRelease)
            {
                waitForTelekinesisRelease=command.telekinesis;
                command.telekinesis=false;
            }
            if(blocked || command.inventory || command.pip!=PipShortcut.None || command.sats ||
                actor.down || actor.health<=0 || !actor.connected || !actor.player || actor.stunRemaining>0)
            {Cancel(view);return;}
            if(command.fullScreen && !Screen.fullScreen)Screen.fullScreen=true;
            if(command.cycleZoom)zoom.Cycle();

            if(command.telekinesis || command.menu || command.weaponShortcut!=null || command.weaponItem!=null ||
                command.strike || command.grenade || command.reload || command.interact || command.teleport)
            {
                bool choosing=wheel.Active;
                Cancel(view);
                if(choosing)
                {
                    waitForTelekinesisRelease=command.telekinesis;
                    command.telekinesis=command.menu=false;
                }
                return;
            }
            double now=Time.unscaledTimeAsDouble;
            if(command.itemStep!=0 || command.useItem || command.manaPotion || command.quickUnlock)
            {
                if(wheel.Active)Cancel(view);
                if(command.quickUnlock)
                {
                    if(!command.revive && LockTools.QuickTool(session.World,actor,target) is {} tool)
                        session.RequestLockTool(tool.id,target);
                    return;
                }
                if(command.manaPotion)
                {
                    Cancel(view);
                    if(items.ManaPotion(actor) is {} dose)actions.ActivateItem(dose.id);
                    else if(actor.progression!=null && ManaHealth.Maximum(actor.progression)-ManaHealth.Current(actor.progression)>=1)
                        session.ShowNotice(GameLocalization.Text("info:noSuitablePot[0]/n[0]","Медикаменты отсутствуют",nameof(QuickControls)));
                    return;
                }
                var item=items.Select(actor,command.itemStep)??items.Select(actor,1);
                if(item==null){Cancel(view);return;}
                if(command.useItem && command.itemStep==0 && shownItem==item.id && now<deadline)
                {
                    Cancel(view);
                    actions.ActivateItem(item.id,command.hasAim?command.aim:null);
                }
                else
                {
                    shownItem=item.id;deadline=now+200d/30;
                    view?.Show(actor,wheel,input.Current.Label(PlayerBinding.UseItem),item);
                }
                return;
            }
            if(shownItem!=null && now>=deadline)Cancel(view);
            if(wheel.Active && !wheel.Current(actor))Cancel(view);
            if(command.wheel!=0)
            {
                shownItem=null;
                if(!wheel.Scroll(actor,command.sprint,command.wheel)){view?.Hide();return;}
                deadline=now+2;
                view?.Show(actor,wheel);
            }
            if(!wheel.Active)return;
            bool confirm=command.planClick;
            if(command.fire)waitForRelease=true;
            command.fire=command.planClick=false;
            if(!confirm && now<deadline)return;
            view?.Hide();
            var choice=wheel.Confirm(actor);
            if(choice==null)return;
            if(wheel.Ammo)session.SelectAmmo(choice);
            else command.weaponItem=choice.id;
        }
    }
}
