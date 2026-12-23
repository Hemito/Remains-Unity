using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Presentation;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class DarkSphereChecks
    {
        internal static void Run(WorldState world,string level,FactoryLevelRoot root)
        {
            var points=root.Objects.Where(o=>o.Source.Type=="remains:obj:dsph").ToArray();
            var security=FactoryContentSources.Security(world,level);
            var room=root.Prepared.Physics;
            if(points.Length!=11)throw new InvalidOperationException("Сферы "+points.Length);
            var actor=new ActorState{id="sphere-test",player=true,connected=true,level=level,health=100,
                progression=new CharacterProgression()};
            var button=world.mechanismButtons.Single(b=>b.level==level && b.groupId=="a1");
            var platform=world.movingPlatforms.Single(p=>p.id==button.platformId && p.level==level);
            if(platform.travelSeconds!=3 || Vector2.Distance(platform.End-platform.Start,Vector2.right*16.8f)>.001f)
                throw new InvalidOperationException("Маршрут платформы "+platform.id);
            var water=new WaterContact();
            actor.x=16;actor.y=.81f;
            var depth=room.WaterAt(actor.Position,1.5f);
            var contact=water.Advance(room,actor,depth,.1f);
            if(contact.amount!=30 || contact.type!=DamageTypes.Pink || water.Advance(room,actor,depth,.8f).amount!=0 ||
                water.Advance(room,actor,depth,.2f).amount!=30 || water.Advance(room,actor,WaterDepth.Dry,2).amount!=0)
                throw new InvalidOperationException($"Вода {depth}, {contact.type} {contact.amount}, {actor.Position}");
            var other=StateJson.Copy(actor);
            other.id="other";
            var rules=GameplayRuleSet.CreateDefault();
            var mechanisms=security.Panels.Select(p=>new MechanismInteractionPoint(p)).ToArray();
            foreach(var point in points)
            {
                var panel=security.Panel(point.Id);
                var center=point.Position+Vector2.up*.4f;
                if(panel?.kind!=PanelKind.DarkSphere || panel.area.center!=center || panel.RequiresHold ||
                    !room.IsLevitationDisabledAt(center) || !room.IsSpatialMagicDisabledAt(center))
                    throw new InvalidOperationException("Геометрия или запреты "+point.Id);
                var request=new InteractionAttempt(world,actor,0,0);
                actor.x=center.x+5;actor.y=center.y-.6f;
                if(request.MatchesPanel(world,actor,panel,room))throw new InvalidOperationException("Удалённая сфера "+point.Id);
                if(point.Source.Id=="XHpeSLbd9oHtSBP6")
                {
                    actor.x=center.x-3.95f;actor.y=point.Position.y;
                    if(!request.MatchesPanel(world,actor,panel,room))throw new InvalidOperationException("Дальность сферы "+point.Id);
                }
                actor.x=center.x+.3f;actor.y=center.y-.6f;
                if(InteractionSelection.Select(world,actor,rules,center,mechanismPoints:mechanisms,room:room).panel!=panel)
                    throw new InvalidOperationException("Выбор сферы "+point.Id);
                if(!request.MatchesPanel(world,actor,panel,room) || !panel.BindSphere(world,actor,room) ||
                    request.MatchesPanel(world,actor,panel,room) || !new InteractionAttempt(world,actor,1,0).MatchesPanel(world,actor,panel,room))
                    throw new InvalidOperationException("Активация "+point.Id);
                actor=StateJson.Copy(actor);
                var effects=actor.progression.stimulants;
                effects.Validate();
                var chain=effects.effects.Single(e=>e.id=="fetter");
                if(chain.seconds!=10 || chain.tether.level!=level ||
                    new Vector2(chain.tether.x,chain.tether.y)!=center || CurseEffects.Fettered(other))
                    throw new InvalidOperationException("Привязка "+point.Id);
                actor.x=center.x+2.7f;
                if(CurseEffects.Pull(actor,1f/30).x>=0)throw new InvalidOperationException("Натяжение "+point.Id);
                effects.Advance(9.9,actor);
                if(!CurseEffects.Fettered(actor))throw new InvalidOperationException("Длительность "+point.Id);
            }
            var pony=new GameObject("Проверка оков");
            try
            {
                var image=FetterView.Create(pony.transform);
                var target=CurseEffects.Chain(actor);
                foreach(int facing in new[]{1,-1})
                {
                    pony.transform.localScale=new Vector3(facing,1,1);
                    FetterView.Draw(image,actor);
                    var tip=image.transform.TransformPoint(Vector3.right*2);
                    if(!image.enabled || Vector2.Distance(tip,new Vector2(target.x,target.y))>.001f)
                        throw new InvalidOperationException("Поворот оков "+facing);
                }
                actor.progression.stimulants.Advance(.11,actor);
                FetterView.Draw(image,actor);
                if(image.enabled)throw new InvalidOperationException("Осталось изображение оков");
            }
            finally {UnityEngine.Object.DestroyImmediate(pony);}
            if(CurseEffects.Fettered(actor))throw new InvalidOperationException("Цепь осталась");
        }
    }
}
