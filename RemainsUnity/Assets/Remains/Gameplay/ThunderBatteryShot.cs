using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    internal static class ThunderBatteryShot
    {
        public static RangedWeaponPose Pose(ActorState ship,int slot)
        {
            float angle=ship.creature.thunder.battery.angle[slot];
            return new RangedWeaponPose(ThunderBattery.Pivot(ship,slot),angle,Mathf.Cos(angle*Mathf.Deg2Rad)<0,
                WeaponRigs.Get(ThunderBattery.At(slot).weapon),ship.creature.thunder.BarrelScale);
        }
        public static RangedWeaponPose Check(ActorState ship,AttackEvent shot)
        {
            if(ship.id==CampaignFinal.ShipId && !ship.down && ThunderFlight.Of(ship)?.battery is {} battery)
            {
                var root=new Vector2(shot.rangedPose.rootX,shot.rangedPose.rootY);
                int i=shot.rangedPose.batterySlot-1;
                if(i>=0 && i<ThunderBattery.Count && ThunderBattery.At(i).weapon==shot.weapon && battery.health[i]>0 &&
                    (root-ThunderBattery.Pivot(ship,i)).sqrMagnitude<.000001f)return Pose(ship,i);
            }
            throw new InvalidOperationException($"Нет действующей установки {shot.weapon} для выстрела {shot.id} у {ship.id}.");
        }
        public static AttackEvent Create(ActorState ship,int slot)
        {
            var pose=Pose(ship,slot);
            var end=pose.Muzzle+pose.Direction;
            var sample=pose.Capture(ship);
            sample.batterySlot=slot+1;
            var mount=ThunderBattery.At(slot);
            return new AttackEvent {id=Guid.NewGuid().ToString("N"),attacker=ship.id,level=ship.level,weapon=mount.weapon,
                guidedTarget=GuidedCourse.Guided(mount.weapon)?ship.creature.thunder.battery.aimedAt:null,
                factoryEnemy=FactoryEnemyScaling.Capture(ship.factoryEnemy),originX=pose.Muzzle.x,originY=pose.Muzzle.y,
                endX=end.x,endY=end.y,rangedPose=sample};
        }
    }
}
