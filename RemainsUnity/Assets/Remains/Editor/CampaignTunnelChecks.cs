using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;

namespace Remains.Editor
{
    // Continuation of WalkToCheckpoint, using normal movement and the installed geometry.
    // No enemies, elapsed mission time, weapon wear or lock RNG in this test.
    internal static class CampaignTunnelChecks
    {
        const string Level="begin";

        public static void Run(WorldState source,ActorState player,TravelPoint exit)
        {
            WaterChecks.Shore();
            using var route=new CampaignWalk(source,player);
            var walker=route.walker;
            var world=route.world;
            var right=Vector2.right;
            var left=Vector2.left;
            var up=Vector2.up;
            var down=Vector2.down;
            void Rest(int ticks)=>route.Move(Vector2.zero,ticks);
            void Drop(int ticks)=>route.Move(down,ticks,jump:true,drop:true);
            route.Move(right,500,105);
            route.Open(CampaignProgress.TutorialDoor);
            route.Move(right,560,123.9f);
            route.Move(up,20);
            route.Move(right,90,jump:true);
            route.Check(Mathf.Abs(walker.x-126.7f)<.01f,"До стены");
            for(int i=0;i<12 && walker.x<129;i++)
            {
                route.StrikeTerrain(new Vector2(1,i%3-1),i);
                route.Refresh();
                route.Move(right,40);
            }
            route.Check(walker.x>=129,"Проход ломом "+string.Join(",",world.wallBlocks.Select(b=>b.id+"="+b.health)));
            route.Move(right,100);
            route.Open("begin:3,0:KqVg2eeuuJ0vo8WG",true);
            route.Move(right,120,135.9f);
            Rest(34);Drop(67);
            route.Move(right,340,157.4f);
            route.Move(up,180);
            route.Move(right,180,167);
            Rest(40);Drop(88);
            route.Move(right,240);
            route.Open("begin:4,0:wKDOyWpAi7P2JwqB");
            route.Move(right,150,181.8f);
            Rest(45);Drop(200);
            route.Move(right,80,186.4f);
            Rest(22);Drop(88);
            route.Move(left,235,172.8f);

            var button=world.mechanismButtons.Single(b=>b.id=="begin:4,1:0ffcn42FCBTa1MLc");
            var bridge=world.FindDoor("begin:4,1:trPl");
            route.Check(bridge.open,"Начальное положение моста");
            float radius=MechanismCatalogAsset.Load().Button(button.definition).CreateDefinition().interactionRadius;
            var press=new MechanismOperations(world).TryToggleDoors(walker,button,radius,button.revision,"mechanism:bridge",1);
            route.Check(press.Changed && !bridge.open,"Мост "+press.Reason);
            route.Refresh();
            route.Move(right,163,179.6f);
            route.Move(up,142,64.6f);
            route.Move(right,85,jump:true);
            route.Move(right,68,184,sprint:true);
            route.Move(left,82,180.6f,sprint:true);
            route.Move(left,110,169,jump:true,sprint:true);
            route.Move(up,130);
            route.Move(left,168);
            route.Move(left+down,180);
            route.Move(left,210);
            route.Move(left+up,122);
            route.Move(left,97);
            route.Move(up,120);
            route.Check(route.room.WaterAt(walker.Position,Anatomy.Movement(walker).height)==WaterDepth.Swimming,"Подводный ход");
            route.Move(left+up,111,jump:true);
            route.Move(left,82,141);
            TunnelLessonChecks.Jump(world,walker);
            route.Move(left,40,139,sprint:true);
            route.Move(left,46,jump:true,sprint:true);
            route.Move(left,80,jump:true,sprint:true);
            route.Move(left,150,120,sprint:true);
            Rest(40);Drop(206);
            route.Move(right,220,127);
            TunnelLessonChecks.Exit(world,walker);
            route.Move(right,320,142);
            route.Finish("storyDial1");
            route.Move(right,160,150);
            route.CheckExit(exit);
            var shots=FactoryContentSources.CreateTrialControls(world);
            var target=world.mechanismButtons.Single(b=>b.id=="begin:2,1:43v44fddNCM40zcA");
            var side=world.FindDoor("begin:2,1:trMDoor");
            var aim=target.trial.Bounds(target,1).center;
            route.Check(side.Locked && !shots.Flight(Level,aim+right,aim+right*.9f,DamageTypes.Bullet,route.room,1) && side.Locked &&
                shots.Flight(Level,aim+right,aim,DamageTypes.Bullet,route.room,1) && !side.Locked && !side.open,
                "Выстрел в кнопку "+target.id);
            Debug.Log("CampaignTunnelChecks PASS "+walker.Position);
        }
    }
}
