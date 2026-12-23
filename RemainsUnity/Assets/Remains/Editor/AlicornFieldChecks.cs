using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class AlicornFieldChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Поля аликорнов. "+detail);
        }

        public static void Run(WorldState source,string level)
        {
            var root=FactoryContentSources.Require(source,level).GetComponent<FactoryLevelRoot>();
            var world=StateJson.Copy(source);
            var fields=root.Objects.Where(AlicornFields.IsField).ToArray();
            var casters=root.Objects.Where(p=>p.Source.Params.ContainsKey("pole")).ToArray();
            bool tower=level=="mtn";
            Check(fields.Length==(tower?7:8) && casters.Length==(tower?5:4),"Разметка "+level);
            var controls=new TrialControls(world);
            AlicornFields.Bind(root,world,controls);
            DoorState Door(FactoryPlacedObject p)=>world.FindDoor(p.Id);
            Check(fields.All(p=>Door(p)!=null && !Door(p).interactive),"Потеря поля при установке "+level);
            Check(fields.Count(p=>Door(p).open)==(tower?1:0),"Поля до входа "+level);
            var visitor=new ActorState {id="ward-visitor",actorType="pony",player=true,connected=true,level=level};
            int Hidden()=>world.actors.Count(a=>a.level==level && a.creature?.dormantUntil!=null && ActorPresence.Hidden(a));
            Check(Hidden()==(tower?7:2),"Скрытые аликорны "+Hidden());
            var arrivals=new Presentation.GuardArrivals();
            var guards=world.actors.Where(a=>a.level==level && a.creature?.dormantUntil!=null).ToArray();
            int Bursts()=>guards.Count(a=>arrivals.Observe(a.id,a,level));
            Check(Bursts()==0,"Искры до активации охраны");
            foreach(var zone in root.Objects.Where(p=>p.Source.Type=="remains:obj:area" &&
                (p.Source.Params.TryGetValue("allact",out var action) && action=="activate" ||
                p.Source.Extra?.Items?.Any(i=>i.Text.Contains("activate"))==true)))
            {
                var player=visitor;
                player.Position=zone.Position;
                int before=Hidden();
                Check(controls.Step(new[]{player},_=>0) && Hidden()==before-2,"Засада "+zone.Id);
                Check(Bursts()==2 && Bursts()==0,"Появление двух охранников "+zone.Id);
            }
            Check(fields.All(p=>!Door(p).open),"Поле ловушки осталось открытым");
            if(tower)
            {
                Check(Hidden()==3,"Охрана зала появилась до разговора");
                AlicornFields.WakeHall(world);
                Check(Bursts()==3 && Bursts()==0,"Появление трёх аликорнов зала");
            }
            Check(Hidden()==0,"Остались скрытые охранники");
            arrivals.Clear();
            Check(Bursts()==0,"Повтор эффекта после входа в открытый зал");
            int opened=0;
            foreach(var caster in casters)
            {
                var actor=world.Find(caster.Id);
                var group=fields.Where(f=>f.Room==caster.Room && f.Source.Params["allid"]==caster.Source.Params["pole"]).ToArray();
                Check(group.Length>0 && actor.creature.holdingField && group.All(p=>!Door(p).open),"Связь "+caster.Id);
                actor.health=(actor.factoryEnemy?.maxHealth??actor.health)*.7f;
                Check(!controls.ReleaseFields(actor) && group.All(p=>!Door(p).open),"Порог "+caster.Id);
                actor.health=opened==0?actor.health-1:0;
                opened+=group.Length;
                Check(controls.ReleaseFields(actor) && !actor.creature.holdingField && group.All(p=>Door(p).open) &&
                    fields.Count(p=>Door(p).open)==opened && !controls.ReleaseFields(actor),"Освобождение "+caster.Id);
            }
            world=StateJson.Copy(world);
            controls=new TrialControls(world);
            AlicornFields.Bind(root,world,controls);
            Check(!controls.Step(new[]{visitor},_=>1) &&
                fields.All(p=>Door(p).open) && Hidden()==0,"Повтор засады при загрузке");
            Debug.Log($"AlicornFieldChecks PASS {level}, полей {opened}, хранителей {casters.Length}");
        }
    }
}
