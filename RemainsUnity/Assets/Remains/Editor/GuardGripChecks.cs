using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class GuardGripChecks
    {
        sealed class Roll:System.Random
        {
            double first;
            public Roll(double first)=>this.first=first;
            public override double NextDouble(){double value=first;first=0;return value;}
        }
        internal static void Run(WorldState source,ActorState visitor,RoomLayout room,string[] boxes)
        {
            var controls=FactoryContentSources.CreateTrialControls(source);
            var origin=room.alicornArena.Value;
            foreach(string type in new[]{"alicorn1","alicorn2","alicorn3"})
            {
                void Check(bool value,string label)
                {
                    if(!value)throw new InvalidOperationException($"Телекинез {type}, {label}.");
                }
                var guard=source.actors.First(a=>a.actorType==type).Copy();
                Check(controls.GuardMagic.Contains(guard.level,guard.id),"нет привязки "+guard.id);
                guard.creature=new NpcCreatureState();
                guard.level=visitor.level;
                guard.Position=origin+new Vector2(22.4f,6f);
                guard.facing=1;
                guard.stunRemaining=0;
                var hero=visitor.Copy();
                hero.owner="host";
                var world=new WorldState {seed=source.seed,worldId=source.worldId,campaign=new CampaignState()};
                world.actors.Add(hero);
                world.actors.Add(guard);
                var prop=StateJson.Copy(source.props.First(p=>p.definition=="bigbox" && boxes.Contains(p.id)));
                prop.x=origin.x+20;prop.y=origin.y+5;prop.owner="host";
                world.props.Add(prop);
                bool Tick(double time,double roll=0)=>GuardTelekinesis.Step(world,guard,hero,room,boxes,time,new Roll(roll));
                guard.creature.holdingField=true;
                Check(!Tick(0),"захват при удержании поля");
                guard.creature.holdingField=false;
                Check(Tick(0) && !Tick(3) && Tick(3.34,.249) && AlicornGrip.Valid(world,hero),"начало захвата");
                var state=world.campaign.guardMagic[guard.id];
                state.Validate(guard.id);
                Check(!Tick(4),$"удержание прервано {state.next}, позиция {hero.Position}, охрана {guard.Position}");
                float limit=(type=="alicorn2"?89:44)/30f;
                Check(Math.Abs(hero.hold.livingLimit-limit)<.00001f,$"длительность сопротивления {hero.hold.livingLimit}, ожидалось {limit}");
                ActorHoldRules.Reconcile(world,new[]{"host"},1.9f);
                Check(hero.hold!=null && hero.levitationResistanceSeconds==0,"самопроизвольное освобождение");
                world=StateJson.Copy(world);
                guard=world.Find(guard.id);
                hero=world.Find(hero.id);
                prop=world.props.Single();
                state=world.campaign.guardMagic[guard.id];
                Check(AlicornGrip.Valid(world,hero) && !Tick(5.33) && Tick(5.35) && !Tick(5.35) &&
                    hero.hold==null && hero.throwImpact!=null && hero.Velocity.x>0,"бросок после загрузки");
                double next=state.next;
                Check(Math.Abs(next-5.35-(type=="alicorn2"?400:600)/30d)<.001,"перезарядка");
                Check(Tick(next,.25) && state.grip?.box==prop.id,"выбор ящика");
                var from=prop.Center;
                FreePropMotion.Step(world,"host",1f/30,_=>room,_=>false);
                Check(prop.Center.x>from.x && prop.Center.y>from.y && Tick(next+2) && prop.vx<0,"подъём и бросок ящика");
                hero.progression=new CharacterProgression();
                hero.progression.skills["tele"]=20;
                next=state.next;
                Check(Tick(next) && hero.hold!=null,"новый захват");
                hero.hold.resisting=true;
                ActorHoldRules.Reconcile(world,new[]{"host"},.35f);
                Check(hero.hold==null && Tick(next+.36) && hero.throwImpact==null,"освобождение прыжком");
                hero.levitationRecovering=false;
                next=state.next;
                Check(Tick(next) && hero.hold!=null,"захват перед гибелью");
                guard.down=true;
                Check(Tick(next+.1) && hero.hold==null && hero.throwImpact==null,"бросок после смерти");
                guard.down=false;
                var plan=new GuardGripPlan();
                plan.Add(guard.level,guard.id,boxes);
                var other=hero.Copy();
                other.id="next-visitor";other.owner="guest";
                world.actors.Add(other);
                var players=new[]{hero,other};
                next=state.next;
                bool Serve(bool pause=false)=>plan.Step(world,players,_=>room,_=>next,_=>pause,new Roll(0));
                guard.target=null;
                Check(!Serve(),"захват без обнаруженной цели");
                guard.target=other.id;
                Check(!Serve(true) && Serve() && !Serve() && AlicornGrip.Valid(world,other) && hero.hold==null,
                    "пауза и выбор цели в группе");
                other.connected=false;
                Check(Serve() && other.hold==null && other.throwImpact==null,"выход гостя");
            }
            Debug.Log("GuardGrip PASS, три типа, игрок, ящик, перезарядка, прерывание и загрузка.");
        }
    }
}
