using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TunnelChargeChecks
    {
        const string Level="begin",Id="begin:1,4:trExpl1";
        static void Check(bool success,string context)
        {
            if(!success)throw new InvalidOperationException($"Заряд {Id}. {context}");
        }

        static void CheckPassage(WorldState world,ActorState player,TunnelCharge link)
        {
            float direction=Mathf.Sign(link.Charge.Position.x-player.x);
            var toward=new Vector2(direction,0);
            using var route=new CampaignWalk(world,player);
            route.Move(toward,150);
            Check((route.walker.x-link.Charge.Position.x)*direction<1,"Проход доступен до взрыва.");
            foreach(var device in route.world.hazards.Where(h=>h.id.StartsWith("begin:1,4:") && h.definition=="damexpl1"))
            {
                var blast=HazardRules.Blast(device,HazardRules.Profile(device));
                StructuralBlast.Apply(route.world,route.room,blast,null,false);
            }
            int broken=route.world.wallBlocks.Count(b=>b.level==Level && b.Destroyed);
            Check(broken>0,"Взрывы не пробили бетон.");
            route.Refresh();
            route.Move(toward,150);
            Check((route.walker.x-link.Charge.Position.x)*direction>3.5f,
                $"Проход закрыт после взрыва, разрушено {broken}, позиция {route.walker.Position}, заряд {link.Charge.Position}.");
            Debug.Log($"TunnelPassage PASS, разрушено {broken}, путь от {player.Position} до {route.walker.Position}.");
        }

        public static void Run(WorldState source,ActorState player,FactoryLevelRoot root,HazardLayout layout)
        {
            var link=root.Explosives;
            Check(link.Button.Source.Code=="iNsO0TcTwnWxGEhO" && link.Charge.Id==Id &&
                link.Warning.Source.Id=="trExpl2" && CampaignCatalog.Load().Length(TunnelCharge.Dialogue)==4,"Связи комнаты.");
            var actor=player.Copy();
            var security=FactoryContentSources.Security(source,Level);
            var button=security.Panel(link.Button.Id);
            var room=RoomLayout.Load(Level,source);
            var world=StateJson.Copy(source);
            var target=world.hazards.Single(h=>h.id==Id);
            Check(target.definition=="damexpl1" && world.hazards.Count(h=>h.id.StartsWith("begin:1,4:") &&
                h.definition=="damexpl1")==3,"В комнате должно быть три заряда.");
            bool Warn(WorldState state)
            {
                actor.Position=CampaignAreas.AreaBounds(link.Warning).center;
                return FactoryContentSources.EnterCampaignArea(state,actor) &&
                    CampaignProgress.Pending(state.campaign,Level)==TunnelCharge.Dialogue;
            }
            Check(Warn(world) && CampaignProgress.Finish(world.campaign,Level,TunnelCharge.Dialogue,CampaignCatalog.Load(),out int xp) &&
                xp==0 && !Warn(world),"Четыре реплики без повторов и награды.");
            actor.Position=link.Button.Position;
            CheckPassage(world,actor,link);
            var towardSafety=Vector2.right*Mathf.Sign(link.Button.Position.x-link.Charge.Position.x);
            var controls=security.Panels.Select(p=>new MechanismInteractionPoint(p)).ToArray();
            var rules=GameplayRuleSet.CreateDefault();
            bool Select(float distance)
            {
                actor.Position=link.Button.Position+towardSafety*distance;
                return InteractionSelection.Select(world,actor,rules,button.area.center,
                    mechanismPoints:controls,room:room).panel==button;
            }
            Check(!Select(4.05f) && Select(4) && Select(3.75f),"Выбор детонатора с безопасной дистанции.");
            foreach(var charge in world.hazards.Where(h=>h.id.StartsWith("begin:1,4:") && h.definition=="damexpl1"))
            {
                var blast=HazardRules.Blast(charge,HazardRules.Profile(charge));
                Check(Vector2.Distance(blast.End,actor.BodyPosition)>ExplosionRules.Radius(blast),
                    "При нажатии с безопасного края актёр попадает в радиус "+charge.id);
            }
            Check(button.kind==PanelKind.Trigger && button.Available(world,actor,room) && !button.RequiresHold &&
                security.AttemptPanel(world,button,new PanelState(),actor,null)==FactoryPanel.Result.Success,"Доступ к детонатору.");
            security.ActivateSwitch(world,button.id,hazard=>
            {
                Check(hazard==target && HazardRules.Detonate(world,hazard,Array.Empty<string>())!=null,"Цель команды dam.");
                security.OnHazardEvent(world,hazard);
            });
            Check(!world.campaign.tunnelChargeDestroyed && !world.hazards.Contains(target) &&
                !button.Available(world,actor,room),"Детонатор сработал как попадание или доступен снова.");

            world=StateJson.Copy(source);
            target=world.hazards.Single(h=>h.id==Id);
            var profile=HazardRules.Profile(target);
            var drops=SessionHazards.PrepareDisarmDrops(world,target,profile,_=>Vector2.one);
            world.hazards.Remove(target);
            Check(!button.Available(world,actor,room) && drops.Count==3 && drops.All(d=>d.presentationItem=="item:dinamit") &&
                Warn(world),"Обезвреживание, добыча и отключение детонатора.");

            world=StateJson.Copy(source);
            target=world.hazards.Single(h=>h.id==Id);
            Check(HazardRules.Damage(target,profile,999) && HazardRules.Detonate(world,target,Array.Empty<string>())!=null,"Урон заряду.");
            security.OnHazardEvent(world,target);
            var saved=new RecoverySnapshot(StateJson.ToJson(world)).CreateLiveWorld();
            Check(saved.campaign.tunnelChargeDestroyed && !Warn(saved) &&
                !saved.campaign.conversations.Contains(TunnelCharge.Dialogue) && !HazardContentInstaller.Apply(saved,layout),
                "После загрузки предупреждение вернулось или было помечено прочитанным.");

            var old=new WorldState();
            old.contentPatches.Add(Level+":"+FactoryHazardAdapter.PatchV1);
            Check(HazardContentInstaller.Apply(old,layout) && old.hazards.Count==1 && old.hazards[0].id==Id &&
                !HazardContentInstaller.Apply(old,layout),"Обновление мира вернуло другие ловушки.");
            Debug.Log("TunnelChargeChecks PASS, три заряда, кнопка, четыре реплики, гибель, добыча и обновление мира.");
        }
    }
}
