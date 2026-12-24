using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class CampaignTrapChecks
    {
        static void Require(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Ловушки кампании: "+context);
        }

        public static void Run(WorldState world,HazardLayout layout,RoomLayout room,int? expectedWires=null)
        {
            string level=layout.level;
            int count=expectedWires.HasValue?2*expectedWires.Value:level=="hql"?12:level=="art"?4:2;
            var old=new WorldState {seed=world.seed,worldId="cleared-"+level};
            if(level=="hql")
            {
                DoorTrapChecks.Run(world,layout);
                old.contentPatches.Add(layout.expansion.earlierVersions[0].previousPatch);
            }
            else old.contentPatches.Add(layout.expansion.previousPatch);
            var batch=new RoomContentBatch {hazards=layout};
            Require(RoomContentInstaller.Apply(old,batch),"Установка групп "+level);
            if(level=="hql")Require(old.hazards.RemoveAll(h=>h.id==DoorTrapChecks.Rack)==1,"Нет установки двери");
            Require(old.hazards.Count==count,$"{level} добавлено {old.hazards.Count}/{count}");
            var sensors=old.hazards.Where(h=>h.targets!=null).ToArray();
            Require(sensors.Length==(level=="hql"?5:count/2) &&
                sensors.Count(s=>s.definition=="trigplate")==(level=="hql"?2:0) &&
                sensors.SelectMany(h=>h.targets).Distinct().Count()==count-sensors.Length,"Состав групп "+level);
            foreach(var sensor in sensors)
            {
                var invalid=StateJson.Copy(sensor);
                invalid.targets=new[]{level+":99,99:foreign"};
                bool rejected=false;
                try {HazardRules.Validate(invalid);} catch(InvalidOperationException){rejected=true;}
                Require(rejected,"Принята связь с чужой комнатой "+sensor.id);
                var profile=HazardRules.Profile(sensor);
                bool plate=profile.kind==HazardRules.Plate;
                var players=new[]{"a","b"}.Select(id=>new ActorState {id=id,player=true,connected=true,health=100,
                    actorType="pony",level=level,Position=sensor.Position}).ToArray();
                bool Sample()=>LinkedTraps.Sample(sensor,profile,players,room);
                sensor.closed=true;
                Require(!Sample(),"Сработал обезвреженный датчик "+sensor.id);
                sensor.closed=false;
                Require(Sample() && sensor.occupied && !Sample(),$"Нет контакта {sensor.id} {sensor.Position}");
                players[0].x+=2;
                Require(!Sample() && sensor.occupied,"Повтор при уходе первого "+sensor.id);
                players[1].x+=2;
                Require(Sample()==plate && sensor.occupied!=plate,"Сброс датчика "+sensor.id);
                var targets=sensor.targets.Select(id=>old.hazards.Single(h=>h.id==id)).ToArray();
                string roomPrefix=sensor.id.Substring(0,sensor.id.IndexOf(':',level.Length+1)+1);
                Require(targets.Length==(plate?2:1) && targets.All(t=>t.id.StartsWith(roomPrefix,StringComparison.Ordinal) &&
                    t.definition==targets[0].definition),"Устройства соседней комнаты "+sensor.id);
                if(targets[0].definition=="damshot")
                    foreach(string variant in new[]{"lshot","hunt","assr","dartgun","flamer"})
                    {
                        var test=StateJson.Copy(old);
                        test.hazards.Single(h=>h.id==targets[0].id).launcher.profile="weapon:"+variant+":grade:0";
                        LinkedTraps.Signal(test,sensor,h=>throw new InvalidOperationException(h.id));
                        CheckBurst(test,targets[0].id);
                    }
                LinkedTraps.Signal(old,sensor,h=>HazardRules.Detonate(old,h,Array.Empty<string>()));
                foreach(var target in targets)
                {
                    if(target.definition=="damexpl1")
                        Require(!old.hazards.Contains(target),"Заряд не сработал "+target.id);
                    else CheckBurst(StateJson.Copy(old),target.id);
                }
            }
            var restored=StateJson.Copy(old);
            RoomContentInstaller.Apply(restored,batch);
            Require(restored.hazards.Count==old.hazards.Count && (level!="hql" ||
                restored.hazards.Count==9 && restored.hazards.Count(h=>h.definition=="damgren")==3 &&
                restored.hazards.Single(h=>h.definition=="damshot").launcher.direction==-1),"Повторная установка "+level);
            Debug.Log($"Trap224 PASS {level}, датчиков {sensors.Length}, устройств {count-sensors.Length}.");
        }

        static void CheckBurst(WorldState world,string id)
        {
            HazardState Device()=>world.hazards.Single(h=>h.id==id);
            var device=Device();
            var shots=new List<AttackEvent>();
            bool Fire(double now)=>LinkedTraps.Fire(world,Device(),now,"owner",shots.Add);
            var drops=SessionHazards.PrepareDisarmDrops(world,device,HazardRules.Profile(device));
            Require(device.launcher.pending>0 && Fire(1) && device.launcher.fired==1,"Первая очередь "+id);
            if(device.definition=="damshot")
            {
                var ammo=WeaponCatalog.Get(device.launcher.profile).ammo;
                Require(string.IsNullOrEmpty(ammo) || drops.Count==2 && drops[1].presentationItem==ammo &&
                    drops[1].items.Single().count==LinkedTraps.Remaining(device)+1,"Патроны "+device.launcher.profile);
                Require(SessionHazards.PrepareDisarmDrops(world,device,HazardRules.Profile(device),destroyed:true).Count==1,
                    "Патроны от разрушения "+device.launcher.profile);
                Require(shots.Count>0 && shots.All(s=>s.sourceOwner=="owner" && s.attacker==id &&
                    (s.endX-s.originX)*device.launcher.direction>0) && drops[0].presentationItem=="item:frag",
                    "Направление, автор или лом "+id);
                return;
            }
            Require(drops.Count==3 && drops.All(d=>d.presentationItem=="item:hgren") && device.launcher.pending==2,
                "Гранаты при обезвреживании "+id);
            Require(HazardRules.Blast(device,HazardRules.Profile(device)).progressionDamageMultiplier==
                2*(1+.05f*(device.factoryEnemy?.enemyLevel??0)),"Урон остатка "+id);
            world=StateJson.Copy(world);
            HazardRules.Validate(Device());
            Require(!Fire(1) && Fire(1.034) && Fire(1.068) && !Fire(2) && LinkedTraps.Remaining(Device())==0 &&
                world.grenades.Select(g=>g.id).Distinct().Count()==3 && world.grenades.All(g=>g.owner=="owner" &&
                    g.attacker==id && g.remaining==1.5f && g.Velocity.y<=0),"Очередь после загрузки "+id);
        }
    }
}
