using System;
using System.Linq;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class GuardAbilityChecks
    {
        public static void Run(WorldState source,ActorState player,RoomLayout room)
        {
            void Check(bool value,string label)
            {
                if(!value)throw new InvalidOperationException("Способности охраны МТН. "+label);
            }
            var random=new System.Random(104);
            ActorState Guard(string type)
            {
                var actor=source.actors.First(a=>a.actorType==type).Copy();
                actor.level=player.level;
                actor.Position=player.Position+Vector2.right*2;
                actor.Velocity=Vector2.zero;
                actor.creature=new NpcCreatureState {alicorn=new AlicornCombat {ready=true}};
                return actor;
            }
            GuardReactionChecks.Run(Guard,player,room);
            var purple=Guard("alicorn1");
            var cloak=new AlicornCloak();
            Check(cloak.Sample(purple,false,0)==1,"исходная видимость");
            var magic=purple.creature.alicorn;
            magic.Step(purple,room,true,3,random,out _,player);
            Check(magic.cloak==0,"ранняя невидимость");
            magic.Step(purple,room,true,1f/30,random,out _,player);
            Check(magic.cloak==300 && cloak.Sample(purple,false,1)==0,"невидимость");
            purple=StateJson.Copy(purple);
            magic=purple.creature.alicorn;
            purple.vy=1.3f;
            Check(cloak.Sample(purple,false,2)==.05f,"движение");
            magic.flashes++;
            Check(cloak.Sample(purple,false,2.1)==.5f && cloak.Sample(purple,true,2.2)==1,"выстрел и инфразрение");
            magic.Step(purple,room,false,10,random,out _,player);
            Check(magic.cloak==0,"окончание невидимости");
            var blue=Guard("alicorn2");
            var bounds=room.BoundsAt(player.Position);
            for(int i=0;i<100;i++)
            {
                blue.Position=player.Position+Vector2.right*2;
                blue.Velocity=Vector2.up;
                magic=blue.creature.alicorn;
                magic.ability=90;
                magic.Step(blue,room,true,1f/30,random,out bool moved,player);
                Check(moved && blue.Velocity==Vector2.zero && bounds.Contains(blue.Position) &&
                    ActorTerrainMotion.IsClear(room,Anatomy.Movement(blue),blue.Position) &&
                    blue.facing==(player.x>blue.x?1:-1) && magic.ability is >=-300 and <=-200,"телепорт "+blue.Position);
            }
            var wall=new RoomLayout {left=-10,right=10,bottom=0,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=0,y=0,width=1,height=10}}};
            var listener=Guard("alicorn3");
            var contact=player.Copy();
            contact.Position=new Vector2(5,2);
            blue.Position=new Vector2(3,2);
            listener.Position=new Vector2(-4,2);
            listener.target=null;
            listener.perception=new NpcPerceptionMemory();
            var alarm=new GuardAlarm();
            var policy=new NpcPerception(Remains.Content.ActorTypes.Get(listener.actorType).perception);
            alarm.Report(blue,contact,wall);
            Check(!alarm.Relay(listener,policy,wall) && listener.target==null &&
                listener.perception.KnownPosition==contact.Position,"тревога за стеной");
            magic=listener.creature.alicorn;
            magic.passage=new AlicornPhase();
            int enter=0;
            for(int i=1;i<=180;i++)
            {
                magic.passage.Move(listener,magic,wall,contact.Position,true,6,36,1f/30);
                if(enter==0 && magic.passage.crossing)
                {
                    enter=i;
                    listener=StateJson.Copy(listener);
                    magic=listener.creature.alicorn;
                }
                if(enter>0 && !magic.passage.crossing)break;
            }
            Check(enter>=30 && !magic.passage.crossing && listener.x>1 && magic.ability==-200 &&
                ActorTerrainMotion.IsClear(wall,Anatomy.Movement(listener),listener.Position),
                $"выход из стены {listener.Position}, такт {enter}");
            Check(alarm.Relay(listener,policy,wall) && listener.target==contact.id,"цель после выхода");
            alarm.Clear();
            listener.target=null;
            Check(!alarm.Relay(listener,policy,wall),"устаревшая тревога");
            Debug.Log("GuardAbility PASS, тревога, проход через стену и загрузка,  100 перемещений, невидимость, выстрел и инфразрение.");
        }
    }
}
