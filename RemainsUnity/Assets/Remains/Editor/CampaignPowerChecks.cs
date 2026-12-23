using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignPowerChecks
    {
        public static void Run(WorldState world,string level)
        {
            var room=FactoryContentSources.Require(world,level);
            var layout=RoomNpcContent.Read(room,level);
            if(level=="encl")
            {
                var rollers=FactoryRandomEncounters.Plan(room.GetComponent<FactoryLevelRoot>()).Where(p=>p.Unit=="roller").ToArray();
                if(rollers.Any(p=>world.Find(level+":"+p.LocalId)?.actorType!="roller2"))
                    throw new InvalidOperationException("В биоме 6 ожидаются плазменные роллеры.");
                Debug.Log($"Плазменные роллеры Анклава, установлено {rollers.Length}");
                CampaignDroneChecks.Patrol(world,room.GetComponent<FactoryLevelRoot>());
                EnclaveFieldChecks.Run(world,room.GetComponent<FactoryLevelRoot>());
                HellhoundChecks.Patrol(world,room.GetComponent<FactoryLevelRoot>());
            }
            int eligible=0,parts=0;
            foreach(var binding in layout.loot)
            {
                var actor=world.Find(binding.actor);
                if(actor==null)continue;
                string type=actor.actorType.Split('-')[0];
                var grant=binding.table.entries.SingleOrDefault(e=>e.definition==PowerArmorLoot.Part);
                bool allowed=type is "ranger1" or "ranger2" or "ranger3" or "encl2" or "encl3" or "encl4";
                if(allowed!=(grant!=null))throw new InvalidOperationException("Право на деталь "+actor.id+" "+actor.actorType);
                if(!allowed)continue;
                if(grant.minimum!=1 || grant.maximum!=1 || grant.probability!=.7f)
                    throw new InvalidOperationException("Параметры детали "+actor.id);
                int count=actor.inventory.Where(i=>i.definition==PowerArmorLoot.Part).Sum(i=>i.count);
                if(count!=binding.table.Generate(world.worldId,actor.id).Count(i=>i.definition==PowerArmorLoot.Part))
                    throw new InvalidOperationException("Изменился бросок детали "+actor.id);
                if(actor.inventory.Any(i=>i.definition=="item:frag" && i.count>3))
                    throw new InvalidOperationException("Дублирование лута "+actor.id);
                eligible++;parts+=count;
            }
            if(eligible==0)throw new InvalidOperationException("Нет источников деталей силовой брони "+level);
            Debug.Log($"Детали силовой брони PASS — {level}, источников {eligible}, выдано {parts}");
        }
    }
}
