using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class AwaySafeChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Сейф на рельсе. "+detail);
        }

        public static void Run(WorldState world,string level,FactoryLevelRoot root)
        {
            TimedDoorChecks.Check(world,level,AwaySafe.Trial);
            string key=AwaySafe.Key(level);
            var box=(ContainerState)WorldProps.Find(world,key);
            var plate=world.FindDoor(AwaySafe.Hatch(level));
            var area=root.Prepared.Physics;
            var panel=FactoryContentSources.Security(world,level).Panel(key);
            var actor=new ActorState{id="rail",owner="test",level=level,health=100,player=true,connected=true,
                progression=new CharacterProgression(),anatomy="pony"};
            world.actors.Add(actor);
            Check(box is {trialSealed:true,retreat:{ticks:60}} && Mathf.Approximately(box.retreat.drop,5.6f) &&
                plate is {open:false} && panel?.kind==PanelKind.RetreatingSafe,$"Установка {key}, закрыт={box?.trialSealed}, кадры={box?.retreat?.ticks}, ход={box?.retreat?.drop}, платформа={plate?.open}, действие={panel?.kind}");
            float y=box.y;
            actor.Position=box.Position;
            ContainerInspectChange Inspect()=>ContainerInspectionRules.Apply(world,actor,
                new ContainerInspectionContext(world,actor,box),false,null,null,out _);
            Check(Inspect()==ContainerInspectChange.Rejected && AwaySafe.Touch(world,panel,actor,area,10) &&
                !AwaySafe.Touch(world,panel,actor,area,10) && !box.appearance.opened,"Первое касание и повтор");
            var copy=StateJson.Copy(world);
            var savedBox=(ContainerState)WorldProps.Find(copy,key);
            var resume=new TrialControls(copy);
            var players=new[]{copy.Find(actor.id)};
            Check(Mathf.Approximately(savedBox.retreat.Offset(11),2.8f) &&
                !resume.Step(players,_=>12) && savedBox.trialSealed && !copy.FindDoor(plate.id).open,
                "Загрузка с незавершённым диалогом");
            bool Finish(WorldState target)=>CampaignProgress.Finish(target.campaign,level,AwaySafe.Dialogue,CampaignCatalog.Load(),out _);
            Check(Finish(copy) && resume.Step(players,_=>13) && !copy.FindDoor(plate.id).open &&
                resume.Step(players,_=>13.1) && Mathf.Approximately(savedBox.y,y-5.6f) &&
                copy.FindDoor(plate.id).open && !savedBox.trialSealed,"Продолжение");
            var controls=new TrialControls(world);
            Check(Finish(world) && !Finish(world) && controls.Step(new[]{actor},_=>11) && !plate.open &&
                controls.Step(new[]{actor},_=>11.1) && plate.open &&
                box.trialSealed && Inspect()==ContainerInspectChange.Rejected && !world.trials[level].completed,"Открытие платформы");
            Check(controls.Step(new[]{actor},_=>12) && !box.trialSealed && box.retreat==null &&
                Mathf.Approximately(box.y,y-5.6f) && Inspect()==ContainerInspectChange.Rejected &&
                !world.trials[level].completed,"Осмотр со старой позиции");
            actor.Position=box.Position;
            Check(Inspect()==ContainerInspectChange.Changed && box.appearance.opened && world.trials[level].completed &&
                !AwaySafe.Touch(world,panel,actor,area,14),"Осмотр внизу");
            var snapshot=StateJson.Copy(world);
            var visitor=snapshot.Find(actor.id);
            var trigger=root.Objects.Single(p=>p.Source.Code==AwayAlarm.Trigger);
            visitor.Position=CampaignAreas.AreaBounds(trigger).center;
            var alarms=FactoryContentSources.CreateTrialControls(snapshot);
            Check(alarms.Step(new[]{visitor},_=>14) && snapshot.factorySignals.Count(s=>s.id==trigger.Id)==1,"Тревога");
            snapshot=StateJson.Copy(snapshot);
            visitor=snapshot.Find(actor.id);
            alarms=FactoryContentSources.CreateTrialControls(snapshot);
            alarms.Step(new[]{visitor},_=>17);
            visitor.Position=box.Position;
            alarms.Step(new[]{visitor},_=>18);
            visitor.Position=CampaignAreas.AreaBounds(trigger).center;
            alarms.Step(new[]{visitor},_=>22);
            Check(snapshot.factorySignals.Count(s=>s.id==trigger.Id)==1 &&
                snapshot.actors.Count(a=>a.level==level && a.id.EndsWith(":alarm") && a.perception.securityAlert)==1,
                "Одно подкрепление и повторный вход");
            Debug.Log($"AwaySafeChecks PASS {key} {y} → {box.y}");
        }
    }
}
