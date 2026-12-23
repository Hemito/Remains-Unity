using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TrainingEnemyChecks
    {
        static void CheckRaider(WorldState world)
        {
            void Check(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException("Встреча на поверхности "+detail);
            }
            var actor=world.Find(SurfaceIntroduction.Raider);
            var shotFirst=StateJson.Copy(world);
            var controls=FactoryContentSources.CreateTrialControls(world);
            Check(!controls.OnActorChanged(actor),"ранняя реакция");
            actor.target="viewer";
            Check(controls.OnActorChanged(actor) && !controls.OnActorChanged(actor) &&
                SurfaceIntroduction.Wait(world.campaign,actor),"обнаружение");
            // Another member can defeat the raider while the first conversation is open.
            actor.down=true;
            actor.health=0;
            Check(controls.OnActorChanged(actor),"смерть при разговоре");
            var restored=StateJson.Copy(world);
            FactoryContentSources.CreateTrialControls(restored);
            var story=restored.campaign;
            var catalog=CampaignCatalog.Load();
            bool Finish(string id)=>CampaignProgress.Finish(story,"surf",id,catalog,out _);
            Check(!Finish(SurfaceIntroduction.Kill) && Finish(SurfaceIntroduction.Hello) && !Finish(SurfaceIntroduction.Hello)
                && Finish(SurfaceIntroduction.Kill) && CampaignProgress.Pending(story,"surf")==null,"очередь после загрузки");
            story.Validate();
            actor=shotFirst.Find(SurfaceIntroduction.Raider);
            story=shotFirst.campaign;
            controls=FactoryContentSources.CreateTrialControls(shotFirst);
            actor.damageSequence++;
            actor.target="viewer";
            Check(!controls.OnActorChanged(actor) && !SurfaceIntroduction.Wait(story,actor),"удар до обнаружения");
            actor.down=true;
            actor.health=0;
            Check(controls.OnActorChanged(actor) && !controls.OnActorChanged(actor) && !Finish(SurfaceIntroduction.Hello) &&
                Finish(SurfaceIntroduction.Kill) && !Finish(SurfaceIntroduction.Kill),"реплика после удара");
            story.Validate();
        }

        public static void Run(WorldState world,NpcLayout data,RoomLayout room)
        {
            void Check(bool success,string detail)
            {
                if(!success)throw new InvalidOperationException("Состав обучения "+room.id+" "+detail);
            }
            var extra=data.expansion?.additions;
            Check(data.patch.EndsWith(":creatures-v39",StringComparison.Ordinal) &&
                extra?.Length==(room.id=="surf"?13:3),data.patch+" "+extra?.Length);
            var active=extra.Select(id=>world.Find(id)??throw new InvalidOperationException("Нет "+id)).ToArray();
            if(room.id=="surf")
            {
                var encounter=active.Where(a=>a.id.StartsWith("surf:12,0:",StringComparison.Ordinal)).ToArray();
                Check(encounter.Length==6 && encounter.All(a=>a.facing==-1 && room.stationaryWhenCalm.Contains(a.id)) &&
                    encounter.Any(a=>a.id=="surf:12,0:surfRaider1" && a.actorType=="raider7-oldr") &&
                    encounter.Any(a=>a.actorType=="raider6-oldshot") && encounter.Any(a=>a.actorType=="raider5-p9mm") &&
                    room.ignoresBroadcast.Contains("surf:7,0:RssAVrC2dczOGGwL"),
                    string.Join(",",active.Select(a=>a.id+"="+a.actorType)));
            }
            else
            {
                var catalog=CreatureCatalog.Load();
                foreach(var actor in active)
                {
                    bool turret=actor.id.EndsWith(":bPi6mBmAXFXD6gL1",StringComparison.Ordinal);
                    bool nest=actor.id.EndsWith(":EJmvRSHt5ZV25ds8",StringComparison.Ordinal);
                    var multiplier=turret?6f:nest?.6f:1f;
                    var observation=room.ObservationOffset(actor.id);
                    float hp=catalog.Require(actor.actorType).spawn.InitialHealth*multiplier;
                    Check(Mathf.Approximately(actor.factoryEnemy?.baseHealth??actor.health,hp) &&
                        Mathf.Approximately(actor.health,actor.factoryEnemy?.maxHealth??hp) && observation==(turret?-15:nest?0:-6),
                        $"{actor.id} {actor.actorType} HP {actor.health}/{hp}, observ {observation}");
                    if(nest)continue;
                    var stats=ProgressionCatalog.Original;
                    var player=new CharacterProgression();
                    Check(stats.SneakObservationScale(player,actor.actorType,0,observation)<
                        stats.SneakObservationScale(player,actor.actorType),actor.id+" наблюдательность");
                }
            }
            var old=StateJson.Copy(world);
            old.actors.RemoveAll(a=>extra.Contains(a.id));
            old.contentPatches.Remove(data.patch);
            if(!old.contentPatches.Contains(data.expansion.previousPatch))old.contentPatches.Add(data.expansion.previousPatch);
            Check(NpcContentInstaller.Apply(old,data) && !NpcContentInstaller.Apply(old,data) &&
                extra.All(id=>old.actors.Count(a=>a.id==id)==1),"Восстановление пропущенных противников");
            if(room.id=="begin")
            {
                var nest=old.Find("begin:3,3:EJmvRSHt5ZV25ds8");
                var door=old.FindDoor("begin:3,3:trDoorNest");
                var controls=FactoryContentSources.CreateTrialControls(old);
                nest.health=1;
                Check(!controls.OnActorChanged(nest) && door.Locked,"Раннее снятие замка гнезда");
                nest.health=0;
                nest.down=true;
                var recovery=StateJson.Copy(old);
                Check(controls.OnActorChanged(nest) && !door.Locked && !door.open && !controls.OnActorChanged(nest),
                    "Команда гнезда должна снять только замок и только один раз");
                FactoryContentSources.CreateTrialControls(recovery);
                Check(!recovery.FindDoor(door.id).Locked,"Снятие замка при восстановлении");
            }
            else CheckRaider(old);
            Debug.Log($"TrainingEnemyChecks PASS {room.id} +{active.Length}");
        }
    }
}
