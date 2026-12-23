using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        // Isolated campaign smoke. Assist travel and health, use the normal door request and grenade simulation.
        private IEnumerator ObserveDoorTrap(Action<Vector2> place)
        {
            const string level="hql",doorId="hql:4,0:w6PlxPqelOBYvOmb",rack="hql:4,0:hqlDam1";
            var session=runtime.Session;
            evidence.stage="door-trap-travel";
            session.ServerWorld.campaign.objectives.Add(CampaignAllies.Community,new(){1,2,3});
            session.CommitWorld();
            var map=session.Travel.Find("original:hub:worldMap","hub");
            place(map.Arrival);
            yield return Until(()=>map.Rejection(session.LocalActor)==null);
            session.Travel.RequestRegion(map.id,level);
            yield return Until(()=>session.LocalActor?.level==level && !runtime.Hud.RoomPresentationPending && !session.Travel.Pending);
            var door=session.World.FindDoor(doorId);
            Require(door!=null && !door.open && session.World.hazards.Any(h=>h.id==rack && h.launcher.profile=="item:plagr"),
                "Нет двери или плазменной установки.");
            var position=new Vector2(door.x-1,door.y);
            place(position);
            yield return Until(()=>Vector2.Distance(session.ServerWorld.Find(session.LocalActor.id).Position,position)<.15f);
            var flights=new HashSet<string>();
            var hits=new HashSet<string>();
            float loss=0;
            void Hit(DamageResult damage)
            {
                if(session.LocalActor is not {} player || damage.actor!=player.id)return;
                RestoreTestShooter(player);
                if(damage.amount>0 && damage.attack?.StartsWith(rack+":drop:",StringComparison.Ordinal)==true)
                {
                    Require(hits.Add(damage.attack),"Повторный урон от "+damage.attack);
                    loss+=damage.amount;
                }
            }
            var input=runtime.CommandSource;
            runtime.CommandSource=()=>default;
            runtime.Combat.DamageApplied+=Hit;
            try
            {
                evidence.stage="door-trap-fire";
                Require(session.Doors.Request(doorId,true),"Не отправлен запрос открытия.");
                float until=Time.unscaledTime+18;
                while(Time.unscaledTime<until)
                {
                    foreach(var grenade in session.World.grenades)
                        if(grenade.attacker==rack && grenade.weapon=="item:plagr" && flights.Add(grenade.id))
                        {
                            Debug.Log($"DoorTrap225 Windows {grenade.id} {grenade.Position} запал {grenade.remaining}");
                            if(flights.Count==3)Capture("door-plasma");
                        }
                    if(flights.Count==3 && !session.ServerWorld.grenades.Any(g=>g.attacker==rack) && hits.Count>0)break;
                    yield return null;
                }
                Debug.Log($"DoorTrap225 Windows дверь {session.ServerWorld.FindDoor(doorId).open}, полётов {flights.Count}, попаданий {hits.Count}, урон {loss}, игрок {session.LocalActor.Position}.");
                Require(flights.Count==3 && hits.Count>0 && hits.IsSubsetOf(flights) && loss>0 &&
                    !session.ServerWorld.hazards.Any(h=>h.id==rack) && !session.ServerWorld.grenades.Any(g=>g.attacker==rack),
                    "Нет трёх полётов, расхода или попадания плазмы.");
            }
            finally
            {
                runtime.Combat.DamageApplied-=Hit;
                runtime.CommandSource=input;
            }
            evidence.stage="door-trap-load";
            var original=session.World.worldId;
            deadline=Time.unscaledTime+90;
            yield return LeaveWorld();
            yield return UiPointerProbe.Click(Rect(menu.Host));
            yield return Until(()=>session.LocalActor!=null && !runtime.Hud.RoomPresentationPending);
            Require(session.World.worldId==original && session.LocalActor.level==level &&
                !session.World.hazards.Any(h=>h.id==rack) && !session.ServerWorld.hazards.Any(h=>h.id==rack) &&
                !session.World.grenades.Any(g=>g.attacker==rack),"После загрузки вернулись гранаты двери.");
            Debug.Log("DoorTrap225 Windows reload PASS "+original);
        }
    }
}
