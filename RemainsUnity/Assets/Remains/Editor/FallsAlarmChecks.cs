using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class FallsAlarmChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Тревога Фолс Спрингс. "+detail);
        }

        internal static void Run(WorldState source,FactoryLevelRoot root,ActorState player)
        {
            Check(RoomAlarmRoster.Schedule(5,()=>0).Length==0,"Нулевой старт");
            int roll=0;
            Check(RoomAlarmRoster.Schedule(5,()=>++roll==1?.5:0).SequenceEqual(new[]{37}),"Остановка после первого вызова");
            Check(RoomAlarmRoster.Schedule(5,()=>.999).SequenceEqual(new[]{75,104,133,162,191}),"Верхний предел");
            var point=root.Objects.Single(p=>p.Source.Id==FallsAlarm.Trigger);
            var position=CampaignAreas.AreaBounds(point).center;
            var spawn=root.Objects.Single(p=>p.Room==point.Room && p.Source.Type=="remains:obj:enspawn");
            var world=new WorldState {seed=source.seed,worldId=source.worldId,campaign=StateJson.Copy(source.campaign)};
            var alarm=new FallsAlarm(world,root);
            var hero=player.Copy();
            hero.Position=position;hero.connected=true;hero.down=false;hero.health=100;
            var guest=hero.Copy();guest.id="player:second";guest.connected=false;
            var players=new[]{hero,guest};
            world.campaign.fallsGateBypassed=true;
            Check(!alarm.Step(world,players,2) && world.campaign.fallsAlarm==null,"Обход");
            world.campaign.fallsGateBypassed=false;
            hero.down=true;
            Check(!alarm.Step(world,players,3),"Бессознательный и отключённый игрок");
            hero.down=false;guest.connected=true;
            Check(alarm.Step(world,players,4) && !alarm.Step(world,players,4) && world.actors.Count==0,"Общая задержка");
            world.campaign.Validate();
            for(int t=1;t<=75 && world.actors.Count==0;t++)alarm.Step(world,players,4+t/30d);
            Check(world.actors.Count==Math.Min(1,alarm.Capacity),"Первая волна");
            world=StateJson.Copy(world);
            world.campaign.Validate();
            world.campaign.fallsGateBypassed=true;
            alarm=new FallsAlarm(world,root);
            alarm.Step(world,players,11);
            Check(world.actors.Count==alarm.Capacity && world.actors.All(p=>p.Position==spawn.Position &&
                p.actorType.StartsWith("slaver",StringComparison.Ordinal) && p.target==null && !p.perception.hasKnownPosition &&
                p.inventory.Any(item=>item.id==p.equippedWeaponItem)),"Состав, оружие, цель или координаты");
            world.levelTimes.Add(new LevelSimulationTime{level=CampaignCaptives.Level,elapsedSeconds=13.99});
            var rune=InventoryStacks.Add(hero,SharedInventory.Create("item:retr",1));
            Check(ReturnRune.Rejection(world,hero,rune.id)==TravelNotice.Combat,"Ранний уход");
            hero.Position=new Vector2(world.campaign.fallsAlarm.right+1,position.y);
            Check(ReturnRune.Rejection(world,hero,rune.id)==null,"Другая комната");
            hero.Position=position;
            world.levelTimes[0].elapsedSeconds=14;
            Check(ReturnRune.Rejection(world,hero,rune.id)==null,"Истечение тревоги");
            Check(!new FallsAlarm(world,root).Step(world,players,100) && world.campaign.fallsAlarm.started==4,"Повторный вызов");
            Debug.Log("FallsAlarm PASS. Охранников после загрузки: "+world.actors.Count);
        }
    }
}
