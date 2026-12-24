using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEngine;
using static UnityEngine.Vector2;

namespace Remains.Editor
{
    internal static class CanterPlatformWalkChecks
    {
        internal static void Cross(WorldState source,FactoryPlacedObject placement,FactoryPlacedObject[] controls)
        {
            var actor=new ActorState {id="drains-walker",owner="local",level="begin",player=true,connected=true,
                health=100,actorType="pony",progression=new CharacterProgression {skills={["repair"]=2}}};
            CampaignProgress.TeachAirJump(actor);
            actor.level=source.movingPlatforms.Single(p=>p.id==placement.Id).level;
            var near=controls.Single(c=>c.Source.Code=="rCNEGWllFCzR7X4t");
            var far=controls.Single(c=>c.Source.Code=="r0R5zesNfZXl8KHF");
            var dir=placement.Room.Cell.Mirror?left:right;
            var first=source.mechanismButtons.Single(b=>b.id==near.Id);
            actor.Position=new Vector2(first.x,first.y)-dir*3;
            using var route=new CampaignWalk(source,actor);
            var walker=route.walker;
            var world=route.world;
            var platform=world.movingPlatforms.Single(p=>p.id==placement.Id);
            route.SyncPlatforms();
            MovingPlatformSample Deck()=>route.PlatformPose(platform.id);
            var ops=new MechanismOperations(world);
            void Use(string id,bool repair)
            {
                var button=world.mechanismButtons.Single(b=>b.id==id);
                var type=MechanismCatalogAsset.Load().Button(button.definition).CreateDefinition();
                if(repair)
                {
                    var hold=new ButtonRepairProgress();
                    var attempt="mechanism:repair:"+id;
                    var result=hold.Begin(attempt,walker,button,button.RepairDuration(type.repairDurationSeconds),type.interactionRadius);
                    for(int i=0;result.Outcome==ButtonRepairOutcome.InProgress && i<300;i++)
                    {
                        route.Move(zero,1);
                        result=hold.Step(walker,button,true,false,1d/60);
                    }
                    route.Check(result.Outcome==ButtonRepairOutcome.Completed &&
                        ops.ApplyRepair(walker,button,result.Candidate,type.interactionRadius,attempt).Changed &&
                        !button.pressed,"Ремонт "+id+" "+result.Reason);
                }
                var use=ops.TryToggleDoors(walker,button,type.interactionRadius,button.revision,
                    "mechanism:press:"+id+":"+button.revision,route.Elapsed);
                route.Check(use.Changed && button.pressed==repair,"Нажатие "+id+" "+use.Reason);
                route.SyncPlatforms();
            }

            void Ride(bool returning)
            {
                var start=Deck();
                float offset=walker.x-start.Anchor.x;
                route.Check(Mathf.Abs(offset)<start.SupportBounds.width/2,"Вне платформы "+start.SupportBounds);
                for(int i=0;i<540;i++)
                {
                    route.Move(zero,1);
                    var sample=Deck();
                    route.Check(Mathf.Abs(walker.y-sample.SupportBounds.yMax)<.01f &&
                        Mathf.Abs(walker.x-sample.Anchor.x-offset)<.01f,"Потеря опоры "+sample.SupportBounds);
                    if((returning?sample.Progress<=.03:sample.Progress>=.96) &&
                        Mathf.Abs(sample.Anchor.x-start.Anchor.x)>10)return;
                }
                route.Check(false,"Платформа не довезла пассажира "+platform.id);
            }

            void Leap(Vector2 direction,float stop)
            {
                float height=Deck().SupportBounds.yMax;
                route.Move(direction,20,sprint:true);
                route.Move(direction,40,jump:true,sprint:true);
                route.Check(!walker.airJumpUsed && walker.y>height && walker.vy<0,"Первый прыжок");
                route.Move(direction,18,jump:true,sprint:true);
                route.Check(walker.airJumpUsed && walker.y>height && walker.vy>0,"Прыжок в воздухе");
                route.Move(direction,102,stop,sprint:true);
                route.Move(zero,40);
                route.Check(Mathf.Abs(walker.y-height)<.01f && walker.vy==0,"Приземление после прыжка");
            }

            route.Move(zero,60);
            route.Move(dir,110,first.x-dir.x*.35f);
            route.Move(zero,30);
            Use(near.Id,true);
            route.Move(dir,90,platform.Start.x-dir.x*.25f);
            route.Move(zero,30);
            Ride(false);
            Leap(dir,far.Position.x-dir.x*.5f);
            var landing=walker.Position;
            Use(far.Id,true);
            route.Check(platform.segment?.pausedAt!=null && platform.revision==2,"Не остановлена платформа с другого берега");
            route.Move(zero,60);
            Use(far.Id,false);
            // Прыгаем навстречу платформе на следующем рейсе.
            for(int i=0;i<840 && Deck().Progress<.82;i++)route.Move(zero,1);
            route.Check(Deck().Progress>=.82 && Deck().Progress<.84,"Не дождались платформы");
            Leap(-dir,platform.End.x+dir.x);
            Ride(true);
            route.Move(-dir,90,first.x+dir.x*.35f);
            route.Move(zero,30);
            Use(near.Id,false);
            route.Check(platform.segment?.pausedAt!=null && platform.revision==4,"Не остановлена платформа после возвращения");
            Debug.Log($"CanterPlatformWalk PASS {platform.id} {actor.Position} -> {landing} -> {walker.Position}");
        }
    }
}
