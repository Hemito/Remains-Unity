using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignWorkshopChecks
    {
        static void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Цех. "+context);
        }
        internal static void Run(WorldState source)
        {
            TeleportSightChecks.Run();
            WorkshopWallChecks.Run(source);
            WorkshopSignalChecks.Run(source);
            WorkshopTurretChecks.Run(source);
            var world=StateJson.Copy(source);
            var actor=world.actors.First(a=>a.player);
            actor.connected=true;
            var operations=new MechanismOperations(world);
            var catalog=MechanismCatalogAsset.Load();
            const string front="workshop",back="workshop:back:1";
            var platforms=world.movingPlatforms.Where(p=>p.level==front && p.definition==FactoryMechanismAdapter.WorkshopPlatformId).ToArray();
            var floor=RoomLayout.Load(front,world);
            var fixedMetal=floor.platforms.Where(p=>p.movementSound=="metal" && p.width==2.4f && p.height==.78f && !p.oneWay && !p.shotsPassThrough).ToArray();
            Check(fixedMetal.Length==2 && Mathf.Abs(fixedMetal[0].x-fixedMetal[1].x)<.001f &&
                Mathf.Abs(Mathf.Abs(fixedMetal[0].y-fixedMetal[1].y)-6.4f)<.001f,"Две неподвижные опоры над шахтой "+fixedMetal.Length);
            var controls=world.mechanismButtons.Where(b=>platforms.Any(p=>p.id==b.platformId)).ToArray();
            Check(platforms.Length==5 && controls.Length==5,$"Платформы {platforms.Length} и кнопки {controls.Length}");
            var auto=platforms.Single(p=>p.repeating);
            Check(auto.segment!=null && auto.waitSeconds==1 && auto.travelSeconds==2,"Автоматическая платформа");
            var type=catalog.Platform(auto.definition).CreateDefinition();
            actor.level=front;
            foreach(var group in controls.GroupBy(b=>b.platformId))
            {
                var button=group.First();
                var lead=platforms.Single(p=>p.id==group.Key);
                actor.Position=new Vector2(button.x,button.y);
                var use=operations.TryActivate(actor,button,lead,type,2,button.revision,
                    catalog.Button(button.definition).CreateDefinition().interactionRadius,"mechanism:test:"+button.id);
                Check(use.Changed,button.id+" "+use.Reason);
            }
            Check(platforms.All(p=>p.segment!=null) && platforms.Count(p=>p.segment.durationSeconds==350/30d)==2,
                "Запуск парных платформ");
            void Press(MechanismButtonState b)
            {
                actor.level=b.level;
                actor.Position=new Vector2(b.x,b.y);
                var use=operations.TryToggleDoors(actor,b,catalog.Button(b.definition).CreateDefinition().interactionRadius,
                    b.revision,"mechanism:test:"+b.id,10);
                Check(use.Changed,b.id+" "+use.Reason);
            }
            var fields=world.mechanismButtons.Where(b=>b.roomId=="factory-cell:1,2" &&
                b.groupId is "a2" or "a3" or "a4" && (b.level==front || b.level==back)).ToArray();
            Check(fields.Length==6,"Команды двух слоёв "+fields.Length);
            foreach(var b in fields)
            {
                var gate=world.doors.Single(d=>d.id==b.doors.Single());
                Check(!gate.interactive && gate.open==(b.level==back),"Исходное положение "+gate.id);
                Press(b);
                Check(gate.open==(b.level==front),"Состояние после команды "+b.id);
            }
            var timed=world.mechanismButtons.Single(b=>b.level==back && b.roomId=="factory-cell:0,1" && b.groupId=="a1");
            Press(timed);
            var door=world.doors.Single(d=>d.id==timed.doors.Single());
            Check(door.open && door.closeAt==13 && !TrialSwitch.Close(world,door,12.99) && TrialSwitch.Close(world,door,13)
                && door.Blocks,"Закрытие поля через 90 тактов "+door.id);
            var zones=world.mechanismButtons.Where(b=>b.level==front && b.trial?.platform!=null).ToArray();
            Check(zones.Length==4,"Зоны и мишень "+zones.Length);
            var shot=zones.Single(b=>b.trial.platform.action=="pop");
            var point=new Vector2(shot.x,shot.y);
            var clock=world.levelTimes.Single(t=>t.level==front);
            clock.elapsedSeconds=12;
            var shots=new TrialControls(world);
            var room=RoomLayout.Load(front,world);
            Check(shots.Flight(front,point-Vector2.right*.6f,point,DamageTypes.Bullet,room,10),"Попадание в кнопку движения");
            var moving=world.movingPlatforms.Single(p=>p.id==shot.trial.platform.targets.Single());
            var motion=new MovingPlatformMotion(catalog.Platform(moving.definition).CreateDefinition());
            var mid=motion.Evaluate(moving,12);
            Check(mid.Moving,"Платформа стоит после выстрела");
            foreach(var area in zones.Where(b=>b.IsArea))
                Check(operations.OpenArea(area) && !operations.OpenArea(area),"Однократная команда "+area.id);
            var frozen=motion.Evaluate(StateJson.Copy(moving),19);
            Check(!frozen.Moving && frozen.Anchor==mid.Anchor,"Смещение остановленной платформы");
            Check(world.movingPlatforms.Single(p=>p.id=="workshop:1,0:plat2").segment!=null,"Старт по зоне");
            foreach(var member in platforms.Where(p=>p.groupId=="a3"))
            {
                Check(member.segment.returnHome,"Нет команды возврата "+member.id);
                Check(operations.Complete(member,type,14,member.segment.sequence).Changed && member.segment?.toEndpoint==0,
                    "Обратный ход "+member.id);
            }
            var hatch=world.mechanismButtons.Single(b=>b.doors.Contains("workshop:1,0:hatch1"));
            Press(hatch);
            Check(world.FindDoor("workshop:1,0:hatch1").open,"Не открылся люк");
            Debug.Log("CampaignWorkshopChecks PASS, пять платформ, шесть команд на двух слоях и поле с таймером.");
        }
    }
}
