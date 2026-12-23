using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ThunderHullChecks
    {
        public static void Run()
        {
            WeaponCatalog.Load();
            var ship=new ThunderFlight {entered=true,expanded=true};
            var actor=new ActorState {id=CampaignFinal.ShipId,actorType="thunderhead",level="thunder",health=200000,
                creature=new NpcCreatureState {thunder=ship},Position=new Vector2(57.6f,0)};
            var shot=new AttackEvent {sourcePlayer=true,id="flight",level=actor.level,weapon=OriginalWeaponIds.Runtime("a_fire",0)};
            var start=ship.Sky.center;
            var trace=new ThunderHullTrace();
            void Check(bool ok,string part)
            {
                if(!ok)throw new InvalidOperationException($"Обшивка Тандерхеда, {part}, остаток {trace.Remaining}, проба {shot.hullSample}.");
            }
            float Shoot(float dt,float range=8)
            {
                var path=new LinearProjectilePath(start,Vector2.right,120,range);
                while(!path.Finished)
                    path.Advance(dt,(from,to)=>
                    {
                        shot.originX=from.x;shot.originY=from.y;shot.endX=to.x;shot.endY=to.y;
                        trace.Prepare(actor,shot,path);
                        int before=trace.Remaining;
                        string hit=Anatomy.Contact(actor,shot,out float fraction);
                        Check(Anatomy.Contact(actor,shot)==hit && trace.Remaining==before,"повторный запрос");
                        trace.Finish(shot,hit!=null?fraction:1);
                        return hit!=null?fraction:null;
                    });
                return path.Traveled;
            }
            float baseline=Shoot(1f/30);
            Check(Mathf.Abs(baseline-20*4f/23)<.0001f && trace.Remaining is >=10 and <40,"20 замеров");
            foreach(int rate in new[]{15,60,144})
            {
                trace.Reset();
                Check(Mathf.Abs(Shoot(1f/rate)-baseline)<.0001f,"частота "+rate);
            }
            trace.Reset();
            Shoot(1f/30,1);
            Check(trace.Remaining==15,"короткая очередь");
            Check(Mathf.Abs(Shoot(1f/30)-15*4f/23)<.0001f,"общий счётчик");
            trace.Reset();
            start.y=ship.VisibleHull(actor).yMax+.1f;
            Check(Shoot(1f/30)==8 && trace.Remaining==20,"промах");
            Check(ship.Blast(actor,ship.Sky.center,null)==0,"взрыв внутри");
            ship.battery=ThunderBattery.Start(new System.Random(104));
            start=ThunderBattery.Pivot(actor,12)-Vector2.right*(.3f*ship.Scale+.7f);
            Check(Shoot(1f/30)<1 && trace.Remaining==16,"ближняя турель");
            Debug.Log($"ThunderHull PASS, первая пуля {baseline:F4} м, 15/30/60/144 Гц, очередь, турель, взрыв.");
        }
    }
}
