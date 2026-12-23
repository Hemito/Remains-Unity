using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ThunderGunChecks
    {
        public static void Run()
        {
            WeaponCatalog.Load();
            WeaponRigs.Load();
            Presentation.ShotArtwork.Prepare();
            Test(1,140,200,30,120);
            Test(2,800,50,1,110,5);
            Test(3,400,2000,1,90);
            Test(4,100,50,4,300,blast:800);
            Test(5,100,15,1,150,blast:1100);
            Test(6,700,50,3,160);
            Salvo();
            Debug.Log("ThunderGunChecks PASS шесть стволов, залп плазмы, два взрыва и дульные точки.");
        }

        sealed class TimedRoll : System.Random
        {
            public int calls;
            public override double NextDouble()=>++calls==1?.3:.29;
        }

        static void Salvo()
        {
            var shot=new AttackEvent {id="salvo",attacker=CampaignFinal.ShipId,sourceOwner="owner",
                weapon=ThunderSalvo.Weapon,level="thunder",endX=1};
            var profile=WeaponCatalog.Get(shot.weapon);
            ProjectileLaunch.Prepare(shot,profile,30);
            var rolls=new TimedRoll();
            if(ThunderSalvo.Distance(shot,new Vector2(10.1f,4),3,rolls)!=0 || rolls.calls!=0)
                throw new InvalidOperationException("Подрыв за границей зоны цели.");
            shot.fuseDistance=ThunderSalvo.Distance(shot,new Vector2(10.1f,3.9f),3,rolls);
            if(rolls.calls!=2 || !Mathf.Approximately(shot.fuseDistance,56f/6))
                throw new InvalidOperationException($"Подрыв залпа на дистанции {shot.fuseDistance}, проверок {rolls.calls}.");
            var saved=ProjectileLaunch.Create(shot,profile);
            if(!ProjectileLifecycle.AcceptProgress(saved,"owner",1,1,3,false) ||
                ProjectileLifecycle.AcceptProgress(saved,"owner",1,2,10,true))
                throw new InvalidOperationException("Ракета пролетела за точку подрыва.");
            foreach(int rate in new[]{15,30,60,144})
            {
                var state=saved.Copy();
                state.owner="other";state.generation++;
                var path=state.Path();
                for(int i=0;i<rate && !path.Finished;i++)path.Advance(1f/rate,(_,_)=>null);
                if(!path.Finished || !ProjectileLifecycle.AcceptProgress(state,"other",2,2,path.Traveled,true) ||
                    !Mathf.Approximately(state.Path().Position.x,shot.fuseDistance))
                    throw new InvalidOperationException("Пропущен подрыв залпа после смены владельца, Гц "+rate);
            }
            var early=saved.Path();
            early.Advance(1,(_,_)=>.25f);
            if(!early.Finished || early.Position.x>=shot.fuseDistance)
                throw new InvalidOperationException("Залп пересёк препятствие до подрыва.");
        }

        static void Test(int number,float damage,float speed,int holder,int reload,int pellets=1,int blast=0)
        {
            string key=$"weapon:ttweap{number}:grade:0";
            var gun=WeaponCatalog.Get(key);
            var rig=WeaponRigs.Get(key);
            if(!Presentation.ShotArtwork.TryGet(key,out var effect) || effect.beam!=(number==3) ||
                (!effect.beam && !Mathf.Approximately(effect.speed,gun.projectileSpeed)))
                throw new InvalidOperationException($"Графика {key}, скорость {gun.projectileSpeed}.");
            if(gun.damage!=damage || !Mathf.Approximately(gun.projectileSpeed,speed*30/50) ||
                gun.Pellets!=pellets || gun.magazineSize!=holder || !Mathf.Approximately(gun.reloadSeconds,reload/30f) ||
                (number==2 && gun.projectileSpeedVariation!=0) ||
                !Mathf.Approximately(rig.muzzleX,129.45f/50) || rig.muzzleY!=0)
                throw new InvalidOperationException($"Параметры {key}, дуло {rig.muzzleX} / {rig.muzzleY}, скорость {gun.projectileSpeed}.");
            if(blast!=0)
            {
                var impact=WeaponCatalog.Get(gun.impactBlast);
                if(!impact.explosive || impact.damage!=blast || impact.range!=6)
                    throw new InvalidOperationException($"Взрыв {key}, урон {impact.damage}, радиус {impact.range}.");
            }
            var shot=new AttackEvent {id="tt-check:"+number,level="thunder",attacker=CampaignFinal.ShipId,weapon=key,endX=20};
            ProjectileLaunch.PrepareOwnerLaunch(shot,gun,.5f,.5f);
            var path=ProjectileLaunch.Create(shot,gun).Path();
            path.Advance(1f/30,(_,_)=>null);
            if(path.Position.x<=0 || path.Position.y!=0)throw new InvalidOperationException("Полёт "+key);
        }
    }
}
