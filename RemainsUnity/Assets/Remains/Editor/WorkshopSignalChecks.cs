using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class WorkshopSignalChecks
    {
        internal static readonly string[] GuardSequence={"pNkBKDQDnl3AZqWB","DpHcOovj6a3uXTg0","nJlSFD4AWttlVu0U","lbrEDnoTOG84L8J7"};
        const string Shaft="workshop:0,2:";
        const string Barrier="workshop:1,2:55m15bf5kzaxlC23";
        const string Sensor=Shaft+"4UpknQvr8F8Byo6W";
        static void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Нижний цех. "+context);
        }

        public static void Run(WorldState source)
        {
            var world=StateJson.Copy(source);
            var actor=world.actors.First(a=>a.player);
            actor.level="workshop";
            actor.connected=true;
            var controls=FactoryContentSources.CreateTrialControls(world);
            var operations=new MechanismOperations(world);
            foreach(string id in new[]{Shaft+"plat5",Shaft+"plat6",Barrier})
            {
                var door=world.FindDoor(id);
                Check(door is {Blocks:true,CanInteract:false,definition:"door4",alarmLevel:0},id);
                actor.Position=door.Bounds.center;
                Check(DoorOperations.SetOpen(door,actor,door.revision,true,new NearbyDoorAccess(),false,out _)==DoorChange.Rejected,
                    "Ручное открытие "+id);
            }
            string[] gates={"plat1m","plat2m","plat3m","plat4","plat5","plat6"};
            Check(gates.All(id=>world.FindDoor(Shaft+id).Blocks),"Начальное положение");
            void Defeat(string id,params string[] opened)
            {
                var guard=world.Find(Shaft+id);
                Check(guard!=null && guard.health>0 && guard.orders.HasFlag(NpcOrders.IgnoreFootsteps) &&
                    !controls.OnActorChanged(guard),"Страж "+id);
                guard.down=true;
                guard.health=0;
                Check(controls.OnActorChanged(guard) && !controls.OnActorChanged(guard) &&
                    gates.All(key=>world.FindDoor(Shaft+key).open==opened.Contains(key)),"Команды после гибели "+id);
            }
            Defeat(GuardSequence[0],"plat1m");
            Defeat(GuardSequence[1],"plat1m","plat2m");
            Defeat(GuardSequence[2],"plat1m","plat2m","plat3m");
            Defeat(GuardSequence[3],"plat1m","plat2m","plat3m","plat4","plat5");
            var button=world.mechanismButtons.Single(b=>b.id==Shaft+"RgXmQQes6yxJJcIT");
            var radius=MechanismCatalogAsset.Load().Button(button.definition).CreateDefinition().interactionRadius;
            actor.Position=new Vector2(button.x,button.y);
            var result=operations.TryToggleDoors(actor,button,radius,button.revision,"mechanism:open-plat6");
            Check(result.Changed &&
                world.FindDoor(Shaft+"plat6").open && world.FindDoor(Barrier).Blocks,"Кнопка нижнего поля "+result.Reason);

            var zone=world.mechanismButtons.Single(b=>b.id==Sensor);
            var plate=world.FindDoor(Shaft+"plat7");
            actor.Position=new Vector2(zone.x,zone.y);
            Check(plate.Blocks && plate.closeDelay==2 && !operations.OpenArea(zone) &&
                !operations.TryToggleDoors(actor,zone,radius,zone.revision,"mechanism:not-button").Changed,"Зона над настилом");
            Check(controls.Step(new[]{actor},_=>10) && plate.open && plate.closeAt==12 && zone.pressed,"Вход в зону");
            string visitor=actor.id;
            world=StateJson.Copy(world);
            controls=FactoryContentSources.CreateTrialControls(world);
            actor=world.Find(visitor);
            zone=world.mechanismButtons.Single(b=>b.id==Sensor);
            plate=world.FindDoor(Shaft+"plat7");
            var guest=actor.Copy();
            guest.id="workshop-observer";
            guest.owner="second";
            world.actors.Add(guest);
            controls.Step(new[]{actor,guest},_=>11.99);
            Check(plate.open && plate.closeAt==12 && world.FindDoor(Barrier).Blocks,"Загрузка и второй участник");
            actor.Position+=Vector2.right*4;
            controls.Step(new[]{actor,guest},_=>12);
            Check(plate.open && plate.closeAt==12 && DoorOccupancy.IsOccupied(world,plate),"Занятый проём");
            guest.Position=new Vector2(zone.x+.7f,zone.y);
            controls.Step(new[]{actor,guest},_=>12.1);
            Check(plate.Blocks && zone.pressed,$"Закрытие после освобождения {plate.Bounds}, гость {guest.Position}, зона {zone.pressed}");
            guest.connected=false;
            controls.Leave(actor.level,new[]{actor});
            guest.connected=true;
            Check(!zone.pressed && controls.Step(new[]{guest},_=>15) && plate.open && plate.closeAt==17,"Повторный вход");
            Debug.Log("WorkshopSignalChecks PASS, четыре стража, кнопка, три поля, зона, загрузка и повторный вход.");
        }
    }
}
