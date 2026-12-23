using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class WorkshopWallChecks
    {
        const string Level=WorkshopSignals.Rear;

        static void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Стена дронов цеха. "+context);
        }

        static WallBlockState[] Wall(WorldState world)=>Enumerable.Range(32,11)
            .Select(y=>world.wallBlocks.Single(b=>b.id==Level+":wall-block:area-2-"+y)).ToArray();

        internal static void Run(WorldState source)
        {
            var player=new ActorState {id="workshop-walker",owner="workshop-test",level=Level,player=true,
                connected=true,health=100,progression=new CharacterProgression(),Position=new Vector2(5,25.6f)};
            using var route=new CampaignWalk(source,player);
            var world=route.world;
            var wall=Wall(world);
            var controls=FactoryContentSources.CreateTrialControls(world);
            var actor=route.walker;
            route.Move(Vector2.left,85);
            route.Check(actor.x>=2.4f && actor.x<3.1f,"Стена должна останавливать движение");
            var guest=actor.Copy();
            guest.id="workshop-guest";
            guest.owner="workshop-peer";
            world.actors.Add(guest);
            bool Step()=>controls.Step(new[]{actor,guest},_=>0);
            guest.Position=new Vector2(13.6f,22.4f);
            Step();
            guest.Position=new Vector2(15.6f,25.6f);
            Step();
            guest.Position=new Vector2(14.2f,25.6f);
            guest.down=true;
            Step();
            guest.down=false;
            guest.connected=false;
            Step();
            Check(wall.All(b=>b.health==1000 && b.revision==0),"Раннее срабатывание");
            guest.connected=true;
            Check(Step() && wall.All(b=>b.Destroyed && b.revision==1) &&
                world.wallBlocks.Where(b=>b.level==Level && !wall.Contains(b)).All(b=>!b.Destroyed),
                "Вход гостя во вторую клетку, урон и соседние блоки");
            route.Refresh();
            route.Move(Vector2.left,45);
            route.Check(actor.x<1.6f && Mathf.Abs(actor.y-25.6f)<.05f,"Проход после разрушения");
            var copy=StateJson.Copy(world);
            var restored=FactoryContentSources.CreateTrialControls(copy);
            restored.Step(new[]{copy.Find(guest.id)},_=>1);
            Check(Wall(copy).All(b=>b.Destroyed && b.revision==1),"Загрузка разрушенной стены");
            var first=StateJson.Copy(source);
            var visitor=first.actors.First(a=>a.player);
            visitor.level=Level;
            visitor.connected=true;
            visitor.Position=new Vector2(13,33);
            var blocks=Wall(first);
            blocks[0].ApplyContact("prior-damage",1000);
            FactoryContentSources.CreateTrialControls(first).Step(new[]{visitor},_=>1);
            Check(blocks.All(b=>b.Destroyed && b.revision==1),"Первая клетка, частично разрушенная стена");
            Debug.Log("WorkshopWallChecks PASS, 11 блоков, обе половины зоны, гость, проход и загрузка.");
        }
    }
}
