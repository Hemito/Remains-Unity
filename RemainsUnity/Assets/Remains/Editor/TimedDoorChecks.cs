using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TimedDoorChecks
    {
        public static void Check(WorldState source,string level,string trial)
        {
            string[] ids=trial switch
            {
                "lasertag"=>new[]{"Am3Tr9ryG7izdrGW"},
                "zombies"=>new[]{"KFFzxIQJlrYCSF9G","V7mDAkMR49EWpbrH","SQIs9uMhqhxPwGDV","nfaL0NzxbIdayvwn","rl60oBy60T6OYCUA"},
                "turrets"=>new[]{"yk9hzEORJlJgOtlZ"},
                "away"=>new[]{"J4KAXMuEU7JoRVVd"},
                _=>null
            };
            if(ids==null)return;
            var objects=FactoryContentSources.Require(source,level).GetComponent<FactoryLevelRoot>().Objects;
            var world=StateJson.Copy(source);
            world.actors.Clear();world.props.Clear();world.containers.Clear();
            var actor=new ActorState{id="visitor",player=true,connected=true,level=level,health=100,anatomy="pony"};
            world.actors.Add(actor);
            var access=new NearbyDoorAccess();
            double required=trial=="away"?2.5:3;
            foreach(string code in ids)
            {
                string key=objects.Single(item=>item.Source.Code==code).Id;
                var door=world.FindDoor(key);
                void Verify(bool value,string label)
                {
                    if(!value)throw new InvalidOperationException($"{trial} {key} {label}, удержание {DoorRequestRules.HoldSeconds(world,door)}, закрытие {door?.closeDelay}.");
                }
                Verify(door!=null && door.CanInteract && !door.open && DoorRequestRules.HoldSeconds(world,door)==required,"установка");
                actor.Position=door.InteractionBounds.center;
                var hold=new TerminalHold();
                double duration=0;
                bool Step(bool start=false,bool held=true,bool pause=false,double delta=0)=>
                    hold.Step(world,actor,key,door.revision,required,start,held,pause,delta,out duration);
                Verify(!Step(true) && !Step(delta:1) && !Step(held:false) && !Step(delta:required),"отпускание");
                Verify(!Step(true) && !Step(delta:1),"повтор");
                door.revision++;
                Verify(!Step(delta:required) && !Step(true) && !Step(pause:true,delta:required) &&
                    !Step(delta:required-.1) && Step(delta:.1) && duration==required && !Step(delta:required),"ревизия или пауза");
                DoorChange Request(double seconds)=>DoorRequestRules.Apply(world,actor,world.worldId,key,actor.generation,
                    actor.lifecycleSequence,door.revision,true,false,access,out _,seconds,10);
                Verify(Request(double.NaN)==DoorChange.Rejected && Request(required-.01)==DoorChange.Rejected &&
                    Request(required)==DoorChange.Changed && door.open,"проверка запроса хостом");
                double delay=code switch {"V7mDAkMR49EWpbrH" or "SQIs9uMhqhxPwGDV"=>3,"yk9hzEORJlJgOtlZ"=>5,_=>0};
                Verify(door.closeAt==(delay==0?0:10+delay),"срок закрытия");
                if(delay==0)continue;
                actor.Position=door.Bounds.center;
                Verify(!TrialSwitch.Close(world,door,10+delay) && door.open,"занятый проём");
                actor.Position+=Vector2.right*10;
                Verify(!TrialSwitch.Close(world,door,10+delay-.01) && TrialSwitch.Close(world,door,10+delay) &&
                    !door.open && door.closeAt==0,"свободный проём");
            }
            Debug.Log($"TimedDoorChecks PASS {trial} {ids.Length} × {required}");
        }
    }
}
