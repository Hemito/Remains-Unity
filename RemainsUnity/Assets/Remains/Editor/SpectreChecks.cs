using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;
using Phase=Remains.Domain.SpectreState.Phase;

namespace Remains.Editor
{
    internal static class SpectreChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Призрак. "+detail);
        }

        public static void Run(WorldState world,string level,FactoryLevelRoot root)
        {
            var trial=world.trials[level];
            var box=(ContainerState)WorldProps.Find(world,trial.cover.box);
            var actor=new ActorState{id="visitor",owner="test",level=level,player=true,connected=true,health=100,
                anatomy="pony",Position=box.Position};
            world.actors.Add(actor);
            var controls=new TrialControls(world);
            TrialSensors.Bind(root,world,controls);
            var ghost=trial.spectre;
            void Step(double now)=>controls.Step(new[]{actor},_=>now,geometry:_=>root.Prepared.Physics);
            Step(9);
            TrialInteractionChecks.ModelUnlock(box,actor);
            Check(!trial.completed && ghost.phase==Phase.Waiting && !ghost.Visible,"Появление до открытия");
            Check(ContainerInspectionRules.Apply(world,actor,new ContainerInspectionContext(world,actor,box),
                false,null,null,out _)==ContainerInspectChange.Changed && trial.completed &&
                box.items.Any(i=>i.definition.EndsWith("stat_rd",StringComparison.Ordinal)) &&
                world.doors.Count(d=>trial.prizes.Contains(d.id) && !d.trialSealed)==4,
                $"Осмотр {box.id}, награды {trial.prizes.Count}, добыча {string.Join(",",box.items.Select(i=>i.definition))}");
            WallBlockState[] Wall()=>world.wallBlocks.Where(b=>b.level==level && b.maxHealth==10000).ToArray();
            Step(10);Step(10.09);
            Check(!ghost.Visible && ghost.phase==Phase.Delay,"Задержка");
            Step(10.11);
            Check(ghost.Visible && Wall().Length==16 && Wall().All(b=>!b.Destroyed && b.damageThreshold==10000),
                $"Появление {ghost.phase}, стена {Wall().Length}");
            var visual=AuthoredRoomVisual.Create(level,root.Prepared.Physics,world,true);
            try
            {
                visual.GetComponent<FactoryLevelView>().DrawPainting(trial,10.11);
                var sprite=visual.GetComponentsInChildren<SpriteRenderer>(true).Single(r=>r.sprite && r.sprite.name=="Spectre");
                Check(sprite.enabled && (Vector2)sprite.transform.localPosition==ghost.Position,"Положение при появлении");
            }
            finally {UnityEngine.Object.DestroyImmediate(visual);}
            Step(10.16);Step(10.2);Step(10.25);Step(10.9);
            Check(ghost.phase==Phase.Speaking && actor.facing==-1 &&
                world.campaign.pending[level]==SpectreState.Dialogue,"Диалог");
            world=StateJson.Copy(world);
            ghost=world.trials[level].spectre;
            actor=world.Find(actor.id);
            controls=new TrialControls(world);
            TrialSensors.Bind(root,world,controls);
            Check(CampaignProgress.Finish(world.campaign,level,SpectreState.Dialogue,CampaignCatalog.Load(),out _),"Завершение диалога");
            Step(11);Step(11.05);
            Check(ghost.phase==Phase.Hunt && actor.facing==1 && Wall().All(b=>b.Destroyed && b.appliedAttacks.Count==1),
                "Начало охоты и единственное разрушение стены");
            var start=ghost.Position;
            actor.Position=start+Vector2.right*2;
            Step(11.10);Step(11.2);
            Check(ghost.chasing && ghost.Position!=start,$"Преследование {start} → {ghost.Position}");
            actor.Position=ghost.Position;
            Step(11.3);Step(11.5);
            Check(actor.curseDamage?.Count==1 && actor.curseDamage.Single() is {type:DamageTypes.Necrotic,amount:>=800 and <=1200} &&
                actor.progression.stimulants.effects.Any(e=>e.id=="curse" && e.persistent),"Касание и защита от повтора");
            Debug.Log("COVER SPECTRE PASS "+level);
        }
    }
}
