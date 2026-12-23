using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Runtime;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignFortChecks
    {
        static void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Форт Рокс. "+context);
        }
        public static void Run(WorldState source)
        {
            var grates=source.doors.Where(d=>d.level=="art" && d.definition=="hgrate").ToArray();
            Check(grates.Length==8 && grates.All(d=>d.Blocks && !d.CanInteract && d.integrity?.health==1000 &&
                Mathf.Abs(d.width-2.4f)+Mathf.Abs(d.height-.8f)<.001f),"Горизонтальные решётки форта");
            CampaignFortWalkChecks.Run(source);
            var world=StateJson.Copy(source);
            var actor=world.actors.First(a=>a.player);
            actor.level="art";actor.connected=true;
            var catalog=MechanismCatalogAsset.Load();
            var operations=new MechanismOperations(world);
            var platforms=world.movingPlatforms.Where(p=>p.level=="art").ToArray();
            Check(platforms.Length==3 && platforms.All(p=>p.repeating),"Ожидались три циклические платформы");
            var auto=platforms.Single(p=>p.id=="art:7,0:plat2");
            Check(auto.segment!=null && Mathf.Abs(auto.endX-auto.startX+14.4f)<.001f && auto.startY==auto.endY,"Автоматическая платформа");
            var pair=platforms.Where(p=>p.roomId=="factory-cell:6,1").ToArray();
            Check(pair.Length==2 && pair.All(p=>p.segment==null) && pair[0].endY>pair[0].startY!= (pair[1].endY>pair[1].startY),"Парные платформы");
            var control=world.mechanismButtons.Single(b=>b.level=="art" && b.platformId!=null);
            actor.Position=new Vector2(control.x,control.y);
            var lead=pair.Single(p=>p.id==control.platformId);
            var result=operations.TryActivate(actor,control,lead,catalog.Platform(lead.definition).CreateDefinition(),12,control.revision,
                catalog.Button(control.definition).CreateDefinition().interactionRadius,"mechanism:fort-pair");
            Check(result.Changed,result.Reason);
            foreach(var p in StateJson.Copy(platforms))
            {
                double begin=p.segment.startElapsedSeconds;
                var motion=new MovingPlatformMotion(catalog.Platform(p.definition).CreateDefinition());
                double wait=(p.id==auto.id?10:30)/30d,duration=(p.id==auto.id?100:200)/30d;
                Check(p.waitSeconds==wait && p.travelSeconds==duration &&
                    motion.Evaluate(p,begin+wait*.5).Anchor==p.Start &&
                    motion.Evaluate(p,begin+wait+duration*.5).Anchor==(p.Start+p.End)*.5f &&
                    motion.Evaluate(p,begin+wait+duration).Anchor==p.End &&
                    motion.Evaluate(p,begin+2*(wait+duration)).Anchor==p.Start,"Ход "+p.id);
            }
            var buttons=world.mechanismButtons.Where(b=>b.level=="art" && b.roomId=="factory-cell:10,0").ToArray();
            Check(buttons.Length==2 && buttons.SelectMany(b=>b.doors).Distinct().Count()==2,"Две кнопки перед Каламити");
            foreach(var b in buttons)
            {
                var door=world.doors.Single(d=>d.id==b.doors.Single());
                Check(door.Blocks && (b.groupId!="2" || !door.interactive),"Начальное состояние "+door.id);
                actor.Position=new Vector2(b.x,b.y);
                var use=operations.TryToggleDoors(actor,b,catalog.Button(b.definition).CreateDefinition().interactionRadius,b.revision,"mechanism:"+b.id);
                Check(use.Changed && !door.Blocks,door.id+" "+use.Reason);
            }
            var loaded=StateJson.Copy(world);
            var room=RoomLayout.Load(actor.level,loaded);
            var sample=new MovingPlatformMotion(catalog.Platform(auto.definition).CreateDefinition()).Evaluate(auto,auto.segment.startElapsedSeconds+2);
            PlatformSimulation.RestoreSupport(loaded,room,actor.level,auto.segment.startElapsedSeconds+2);
            Vector2 feet=new(sample.SupportBounds.center.x,sample.SupportBounds.yMax);
            var hull=Anatomy.Movement(actor);
            Check(ActorTerrainMotion.IsClear(room,hull,feet) && ActorTerrainMotion.Supported(room,hull,feet),"Опора в середине пролёта "+feet);
            Debug.Log("CampaignFortChecks PASS, три платформы и две независимые кнопки, опора "+feet);
        }
    }
}
