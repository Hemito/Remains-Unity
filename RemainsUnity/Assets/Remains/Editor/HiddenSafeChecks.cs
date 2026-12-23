using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class HiddenSafeChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Сейф за картиной. "+detail);
        }

        public static void Run(WorldState source,string level,FactoryLevelRoot root)
        {
            if(FactoryContainerLoot.CanRaiseLock(level) || FactoryContainerLoot.CanRaiseLock("mtn") ||
                FactoryContainerLoot.CanRaiseLock("factory:0:trial:1,1") || !FactoryContainerLoot.CanRaiseLock("factory:0") ||
                !FactoryContainerLoot.CanRaiseLock("canter:stage:2"))
                throw new InvalidOperationException("Случайная сложность замков в испытаниях "+level);
            var world=StateJson.Copy(source);
            var cover=world.trials[level].cover;
            var button=world.mechanismButtons.Single(b=>b.id==cover.button);
            var safe=(ContainerState)WorldProps.Find(world,cover.box);
            var door=world.FindDoor(level+":0,0:2YMglEV93TCZnVj5");
            var crate=WorldProps.Find(world,cover.crate);
            var actor=new ActorState{id="test",owner="test",level=level,player=true,connected=true,health=100,
                anatomy="pony",progression=new CharacterProgression(),Position=door.InteractionBounds.center};
            world.actors.Add(actor);
            Check(door is {Locked:true,integrity:null,skillLock:{difficulty:19,masterRank:4,blocksRune:true}} &&
                safe is {trialSealed:true,lockLevel:20} && LockSkillRules.MasterRank(safe)==4 &&
                world.props.Count(p=>p.level==level && p.definition=="box")==2,
                $"Замок {door?.skillLock?.difficulty}, сейф {safe?.lockLevel}, ящиков {world.props.Count(p=>p.level==level)}");
            actor.inventory.Add(new ItemStack{id="tool",definition="item:runa",count=2});
            Check(LockTools.QuickTool(world,actor,new InteractionTarget(InteractionKind.Door,door.id))==null &&
                !LockTools.TryDoor(world,actor,door,new NearbyDoorAccess(),door.revision,"tool","break") &&
                actor.inventory[0].count==2 && door.Locked,"Руна на двери");
            Check(cover.Blocked(world,button) && crate.movable && cover.ticks==90 &&
                Mathf.Approximately(Mathf.Abs(cover.dx),2.4f),$"Ящик {crate?.Center}, кнопка {button.x},{button.y}");
            TrialSwitch.Press(world,button,9);
            Check(cover.started==null && !button.pressed,"Нажатие сквозь ящик");
            crate.x+=3;
            TrialSwitch.Press(world,button,10);
            Check(button.pressed && cover.started==10 && safe.trialSealed && cover.Blocked(world,button) &&
                Mathf.Approximately(cover.Offset(11.5).x,cover.dx*.5f),"Сдвиг картины");
            var copy=StateJson.Copy(world);
            var resumed=copy.trials[level].cover;
            var controls=new TrialControls(copy);
            var restored=(ContainerState)WorldProps.Find(copy,cover.box);
            var players=new[]{copy.Find(actor.id)};
            controls.Step(players,_=>12.99);
            Check(restored.trialSealed && !resumed.shifted,"Ранний доступ к сейфу");
            controls.Step(players,_=>13);
            Check(!restored.trialSealed && resumed.shifted && resumed.started==null,"Загрузка во время сдвига");
            var visitor=players[0];visitor.Position=restored.Position;
            Check(!LockTools.TryContainer(copy,visitor,restored,root.Prepared.Physics,restored.lockAttempts??0,"tool","unlock") &&
                visitor.inventory[0].count==2,"Руна на сейфе");
            TrialSwitch.Press(copy,copy.mechanismButtons.Single(b=>b.id==cover.button),14);
            controls.Step(players,_=>17);
            Check(restored.trialSealed && !resumed.shifted && resumed.Offset(17)==Vector2.zero,"Возврат картины");
            var visual=AuthoredRoomVisual.Create(level,root.Prepared.Physics,source,true);
            try
            {
                var factory=visual.GetComponent<FactoryLevelRoot>();
                var painting=factory.ObjectArtwork(factory.Objects.Single(p=>p.Source.Id==HiddenSafe.Painting)).First();
                var start=painting.transform.position;
                visual.GetComponent<FactoryLevelView>().DrawPainting(world.trials[level],11.5);
                Check(painting.enabled && painting.sprite!=null &&
                    Mathf.Abs(painting.transform.position.x-start.x-cover.dx*.5f)<.001f,"Графика картины");
            }
            finally {UnityEngine.Object.DestroyImmediate(visual);}
            var initial=source.trials[level].cover;
            WorldProps.Find(source,initial.crate).x+=3;
            TrialSwitch.Press(source,source.mechanismButtons.Single(b=>b.id==initial.button),0);
            Check(initial.Step(source,3),"Открытие пути к статуэтке");
            SpectreChecks.Run(StateJson.Copy(source),level,root);
            Debug.Log("COVER PASS "+level);
        }
    }
}
