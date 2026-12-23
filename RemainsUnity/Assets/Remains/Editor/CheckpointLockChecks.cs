using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Presentation;
using Remains.Persistence;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CheckpointLockChecks
    {
        // Фиксируем только удачный бросок, сложность и ранг задаёт сама станция.
        sealed class WinningRoll : System.Random
        {
            public override double NextDouble()=>0;
        }

        const string Code="ElpYx7ahUVyXr01V";
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException($"Форт Рокс, контрольная точка {Code}, {detail}.");
        }

        public static void Run(WorldState world,FactoryLevelRoot view,TravelPointVisuals visuals,ActorState viewer)
        {
            var station=view.Checkpoints.Values.Single(p=>p.checkpointCode==Code);
            var server=FactoryContentSources.Require(world,"art").GetComponent<FactoryLevelRoot>();
            var source=server.Checkpoints.Single(p=>p.Key.Source.Type=="remains:obj:checkpoint1");
            var layout=FactoryContentSources.Security(world,"art");
            var panel=layout.Panel(station.id);
            var room=server.Prepared.Physics;
            Check(source.Value.checkpointCode==Code && panel!=null && panel==source.Value.checkpointLock &&
                panel.kind==PanelKind.Checkpoint && panel.area==station.Bounds && panel.LockKind==LockSkillRules.Mechanical &&
                panel.RequiresHold && panel.Difficulty==station.checkpointLock.Difficulty &&
                panel.Difficulty>=4 && panel.Difficulty<=24,"связь зоны, изображения и замка");
            var block=new MaterialPropertyBlock();
            var image=visuals.Find(station.id);
            image.GetPropertyBlock(block);
            Check(block.GetFloat("_Locked")==1 && station.Locked(world),"нет замка на изображении");
            var actor=new ActorState {id="locksmith",level="art",player=true,connected=true,health=100,
                x=station.arrivalX,y=station.arrivalY,progression=new CharacterProgression()};
            var guest=actor.Copy();
            guest.id="witness";
            var observer=new CampaignAreas(server);
            observer.Observe(world,actor,null);
            Check(CampaignCheckpoints.Current(world.campaign,actor.id,"art")==null &&
                !CampaignCheckpoints.Select(world,actor,station,true) && !station.CanSelect(world,actor),"обход без взлома");
            var rules=GameplayRuleSet.CreateDefault();
            var points=server.Authoring.TravelPoints("art",world);
            var targets=layout.Panels.Select(p=>new MechanismInteractionPoint(p)).ToArray();
            InteractionTarget Focus()=>InteractionSelection.Select(world,actor,rules,station.Bounds.center,points,targets,room:room);
            Check(Focus().panel==panel,"выбор замка курсором");
            var attempt=new InteractionAttempt(world,actor,0,1);
            Check(attempt.MatchesPanel(world,actor,panel,room) &&
                !new InteractionAttempt(world,actor,0,.1).MatchesPanel(world,actor,panel,room),"длительность и контакт");
            actor.x-=5;
            Check(!attempt.MatchesPanel(world,actor,panel,room),"взлом издалека");
            actor.x=station.arrivalX;
            var rolls=new System.Random(104);
            var state=new PanelState();
            Check(layout.AttemptPanel(world,panel,state,actor,rolls)==FactoryPanel.Result.Locked &&
                !world.factoryPanels.ContainsKey(station.id),"отсутствие отвёртки");
            actor.inventory.Add(SharedInventory.Create("item:screwdriver",1));
            actor.progression.skills["lockpick"]=20;
            Check(panel.Attempt(new PanelState{lockHealth=0},actor,rolls)==FactoryPanel.Result.Locked,"заклинивание");
            var hold=new TerminalHold();
            Check(!hold.Step(world,actor,panel,0,true,true,false,0,out _) &&
                hold.Step(world,actor,panel,0,false,true,false,1,out var duration) &&
                new InteractionAttempt(world,actor,0,duration).MatchesPanel(world,actor,panel,room) &&
                panel.Attempt(new PanelState(),actor,new WinningRoll())==FactoryPanel.Result.Success,"взлом отвёрткой");
            var rune=SharedInventory.Create("item:runa",2);
            guest.inventory.Add(rune);
            const string operation="checkpoint-lock-243";
            Check(!LockTools.TryTerminal(world,guest,panel,room,1,rune.id,operation) &&
                LockTools.TryTerminal(world,guest,panel,room,0,rune.id,operation) &&
                layout.AttemptPanel(world,panel,state,guest,rolls,true)==FactoryPanel.Result.Success &&
                !LockTools.TryTerminal(world,guest,panel,room,0,rune.id,operation+"-duplicate") &&
                !attempt.MatchesPanel(world,actor,panel,room) && rune.count==1,"расход руны или повтор");
            var snapshot=RecoverySnapshot.FromWorld(world);
            var restored=RecoverySnapshot.FromReceived(snapshot.Json).CreateLiveWorld();
            Check(!station.Locked(restored) && restored.factoryPanels[station.id].attempts==1 &&
                !panel.Available(restored,actor,room) && Focus().panel==null,"снимок и снятие подсказки");
            Check(!station.Locked(world) && !panel.Available(world,actor,room) &&
                observer.Observe(world,actor,null) && observer.Observe(world,guest,null) &&
                CampaignCheckpoints.Current(world.campaign,actor.id,"art")==Code &&
                CampaignCheckpoints.Current(world.campaign,guest.id,"art")==Code &&
                actor.progression.experience==1500 && guest.progression.experience==1500,"открытие после загрузки");
            visuals.Step(false,true,0,viewer,world);
            image.GetPropertyBlock(block);
            Check(block.GetFloat("_Locked")==0 && block.GetVector("_Motion").x==-16.5f,"замок после снятия");
            Debug.Log($"CheckpointLockChecks PASS {station.id}, сложность {panel.Difficulty}, руна, повтор, гость, снятие замка.");
        }
    }
}
