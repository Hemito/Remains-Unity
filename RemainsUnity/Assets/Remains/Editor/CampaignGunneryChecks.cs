using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Runtime;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignGunneryChecks
    {
        internal static void Run(WorldState world,ActorState pilot,ActorState target)
        {
            if(target.id==CampaignFinal.ShipId)
            {
                ThunderGunChecks.Run();
                ThunderHullChecks.Run();
            }
            else WeaponRigs.Load();
            using var geometry=new SimulationGeometry(id=>RoomLayout.Load(id,world));
            var room=geometry.InteractionRoom(world,new[]{pilot},target.level);
            var nearby=world.actors.Where(a=>a.level==target.level && !a.player && a.id!=target.id)
                .Append(target).ToList();
            var gun=WeaponCatalog.Get(pilot.weapon);
            if(!CampaignArmory.Issued(pilot.equippedWeaponItem) || gun.id!=OriginalWeaponIds.Runtime("a_fire",0))
                throw new InvalidOperationException("Проверка требует выданный пулемёт.");
            if(target.id==CampaignFinal.CoreId)TravelRules.Apply(pilot,room.id,room);
            ThunderFlight ship=null;
            if(target.id==CampaignFinal.ShipId)
            {
                ThunderFlightChecks.Run(target.Copy(),room);
                ThunderBatteryChecks.Exercise(target.Copy(),room);
                ship=(target.creature??=new NpcCreatureState()).thunder=new ThunderFlight();
                ship.Step(target,room,0);
            }
            var station=CampaignGunneryProbe.Station(room,pilot,target,nearby);
            if(target.id==CampaignFinal.ShipId)CampaignFlightChecks.Run(room,pilot.Copy(),station.position);
            pilot.Position=station.position;
            var random=new System.Random(104);
            var trace=ship!=null?new ThunderHullTrace():null;
            int fired=0,hits=0,reloads=0;
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            while(!target.down && fired<8000)
            {
                if(WeaponAmmunition.Magazine(pilot,gun.id).rounds==0)
                {
                    if(!WeaponAmmunition.CompleteReload(pilot,gun))throw new InvalidOperationException("Пустой магазин в бою");
                    reloads++;
                }
                if(!WeaponAmmunition.SpendHostShot(pilot,gun,out string error))throw new InvalidOperationException(error);
                ship?.Step(target,room,1f/30);
                var shot=CampaignGunneryProbe.Trace(room,pilot,target,nearby,ship==null?station.aim:CampaignGunneryProbe.Aim(target),"mounted:"+fired++,
                    (float)random.NextDouble(),(float)random.NextDouble(),trace);
                if(shot==null)continue;
                float before=target.health;
                if(!receiver.Apply(target,shot,true) || target.health>=before || receiver.Apply(target,shot,true))
                    throw new InvalidOperationException($"Обработка попадания {shot.id} по {target.id}.");
                hits++;
            }
            if(!target.down || target.health!=0 || hits<2 || reloads==0)
                throw new InvalidOperationException($"Цель {target.id}, остаток {target.health}, попаданий {hits}/{fired}.");
            Debug.Log($"CampaignGunnery PASS {target.id} at {station.position}, aim {station.aim}, hits {hits}/{fired}, reloads {reloads}");
        }
    }
}
