using System;
using System.Collections.Generic;
using System.Reflection;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;

namespace Remains.Editor
{
    public static class LocalProjectileChecks
    {
        private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        public static void Run()
        {CheckSpeedSelection();CheckPlasmaProgressionFlight();Check(false);Check(true);}

        public static void CheckPlasmaProgressionFlight()
        {
            WeaponCatalog.Load();
            const string weapon="weapon:plap:grade:0";
            var definition=WeaponCatalog.Get(weapon);
            var progress=new CharacterProgression {perks={["plasma"]=1}};
            var catalog=ProgressionCatalog.Original;
            float multiplier=catalog.ProjectileSpeedMultiplier(progress,weapon);
            Require(Mathf.Approximately(multiplier,1.5f) &&
                catalog.ProjectileSpeedMultiplier(progress,"energy")==1f,"Бонус скорости должен действовать только на оружие с меткой plasma.");
            var shot=new AttackEvent {id="plasma-test",weapon=weapon,attacker="player",sourceOwner="owner",level="hub",endX=10};
            ProjectileLaunch.PrepareOwnerLaunch(shot,definition,.5f,.5f,new UniformAngularShotDirectionRule(),1f,multiplier);
            var flight=ProjectileLaunch.Create(shot,definition,multiplier);
            flight.traveled=1f;
            var restored=flight.Copy();
            Require(restored.Path().Speed==shot.speed && restored.traveled==1f && restored.launch.End==shot.End,
                "Сохранение потеряло скорость, путь или дальность плазмы.");
            bool rejected=false;
            try {ProjectileLaunch.Create(shot,definition);}
            catch(ArgumentException) {rejected=true;}
            Require(rejected,"Хост принял ускоренный снаряд без перка.");
            Debug.Log("Плазма: PASS — применение бонуса, проверка запуска и сохранение полёта.");
        }
        private static void CheckSpeedSelection()
        {
            foreach(var weapon in new[]{"npc-shot","pistol","energy"})
            {
                var definition=WeaponCatalog.Get(weapon);var bounds=definition.ProjectileSpeedRange;
                for(int i=0;i<=1000;i++)
                {
                    float speed=ProjectileLaunch.SelectSpeed(definition,i/1000f);
                    Require(speed>=bounds.x && speed<=bounds.y,"Выбранная скорость вышла за пределы оружия: "+weapon);
                    if(bounds.x==bounds.y) Require(speed==definition.projectileSpeed,"Постоянная скорость изменилась при выборе: "+weapon);
                    var attack=new AttackEvent {id="speed-"+i,weapon=weapon,attacker="source",sourceOwner="owner",level="hub",endX=8,endY=3};
                    ProjectileLaunch.Prepare(attack,definition,speed);
                    ProjectileLaunch.Create(Remains.Serialization.StateJson.Copy(attack),definition);
                }
            }
            Debug.Log("Выбор скорости: PASS — постоянная скорость, границы разброса, сериализация и валидация запуска.");
        }
        private static void Check(bool playerTarget)
        {
            var root=new GameObject("Проверка немедленного выстрела");
            try
            {
                var session=root.AddComponent<CoopSession>();var world=new WorldState();
                var observer=new ActorState {id="observer",owner="b",player=true,connected=true,level="hub",x=-5};
                var target=new ActorState {id="target",owner="b",level="hub",x=2,player=playerTarget,connected=playerTarget};
                world.actors.Add(observer);world.actors.Add(target);
                typeof(CoopSession).GetProperty("World").SetValue(session,world);
                var geometry=new SimulationGeometry(_=>new RoomLayout {platforms=Array.Empty<RoomSurface>()});
                geometry.Reconcile(world);
                int hits=0,created=0;ProjectileFlight flight=null;
                var controller=new ProjectileController(session,geometry,(_,_,_)=>hits++);
                controller.Created+=value=>{flight=value;created++;};
                var definition=WeaponCatalog.Get("pistol");
                AttackEvent Attack(string id)
                {
                    var attack=new AttackEvent {id=id,attacker="source",sourceOwner="a",sourcePlayer=true,
                        weapon="pistol",level="hub",originY=.7f,endX=20,endY=.7f};
                    ProjectileLaunch.Prepare(attack,definition,definition.projectileSpeed);return attack;
                }
                var attack=Attack("immediate");var confirmed=ProjectileLaunch.Create(attack,definition);
                session.Projectiles.BeginLocal(attack);
                Require(created==1 && flight.path.Origin==attack.Origin && flight.path.Speed==confirmed.flightSpeed,
                    "Полёт не появился сразу или отличается от подтверждаемой траектории");
                controller.Step(.1f);
                int earlyReports=playerTarget?0:1;
                Require(hits==earlyReports && flight.path.Finished && flight.awaitingConfirmation,
                    "NPC ждёт лишнее подтверждение, либо игрок обошёл подтверждение правил урона");
                float position=flight.path.Traveled;
                var paused=(HashSet<string>)typeof(SessionPause).GetField("pausedLevels",Private).GetValue(session.Pause);
                paused.Add("hub");
                void Confirm(ProjectileState state)=>typeof(SessionProjectiles).GetMethod("ReceiveLaunch",Private).Invoke(session.Projectiles,new object[]{state});
                Confirm(confirmed);Confirm(confirmed);controller.Step(.1f);
                Require(created==1 && hits==earlyReports && !flight.awaitingConfirmation && flight.path.Traveled==position,
                    "Подтверждение перезапустило полёт или применило урон на паузе");
                paused.Clear();controller.Step(.1f);controller.Step(.1f);
                Require(hits==1,"Раннее попадание потеряно или повторено после подтверждения");
                Require(!session.Projectiles.AcceptEcho(attack.id),"Собственная сетевая вспышка не подавлена");
                var rejected=Attack("rejected");session.Projectiles.BeginLocal(rejected);controller.Step(.1f);
                var cancelled=flight;
                typeof(SessionProjectiles).GetMethod("ReceiveRejection",Private).Invoke(session.Projectiles,
                    new object[]{new ProjectileRejectedMessage {id=rejected.id,reason="Проверочная отмена"}});
                controller.Step(.1f);
                // NPC's early report still requires the server's accepted launch before
                // delivery to its owner. Rejection cancels the flight, not a health change.
                Require(cancelled.cancelled && hits==1+earlyReports && !session.Projectiles.IsPending(rejected.id),"Отмена повторила контакт или сохранила ожидание запуска");
                var restored=Attack("recovery");session.Projectiles.BeginLocal(restored);
                var newer=ProjectileLaunch.Create(restored,definition);newer.generation=2;newer.owner="c";newer.traveled=1;
                world.projectiles.RemoveAll(p=>p.launch.id==restored.id);world.projectiles.Add(newer);
                Confirm(ProjectileLaunch.Create(restored,definition));
                Require(flight.state.generation==2 && flight.state.owner=="c" && flight.path.Traveled==1,
                    "Позднее подтверждение затёрло восстановленного владельца");
                bool invalid=false;var malformed=Attack("bad");malformed.speed=float.NaN;
                try {ProjectileLaunch.Create(malformed,definition);} catch(ArgumentException) {invalid=true;}
                Require(invalid,"Не отклонена некорректная скорость владельца");
                Debug.Log($"Собственный выстрел: PASS — playerTarget={playerTarget}, немедленный полёт, одна доставка контакта, подтверждение, пауза, отмена и восстановление.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }
        private static void Require(bool value,string reason)
        {if(!value) throw new InvalidOperationException(reason);}
    }
}
