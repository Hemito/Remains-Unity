#if UNITY_EDITOR
using System;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Presentation
{
    public static class SceneryBurstChecks
    {
        public static void Run()
        {
            var room=new RoomLayout{id="hub",platforms=new[]{
                new RoomSurface{x=0,y=-2,width=.25f,height=4},
                new RoomSurface{x=-.9f,y=-2,width=.1f,height=4},
                new RoomSurface{x=-2,y=-.5f,width=4,height=.1f}}};
            RoomSurfaces.Prepare(room);
            if(SceneryBurst.Lifetime(room,Vector2.zero,Vector2.right*5,.2f,.25f)!=0)
                throw new InvalidOperationException("Искра вошла внутрь стены.");
            for(int seed=0;seed<77;seed++)
            {
                for(int i=0;i<SceneryBurst.SparkCount;i++)
                {
                    var v=SceneryBurst.Spark(Vector2.left,i,seed);
                    float time=SceneryBurst.Lifetime(room,Vector2.zero,v,.2f,.25f);
                    if(Vector2.Angle(v,Vector2.left)>20.01f || time<=0 || (v*time+v.normalized*.206f).x<-.8f)
                        throw new InvalidOperationException($"Искра вышла за стену или угол, индекс={i}, вариант={seed}, скорость={v}, время={time}.");
                }
            }
            float stop=SceneryBurst.ShardLifetime(room,new Vector2(-.3f,0),Vector2.up,.7f,.06f);
            if(stop<=.1f || stop>=.35f)throw new InvalidOperationException("Скол проскочил сквозь пол, время="+stop);

            var wall=new RoomWallBlock{id="panel",x=2,y=3,width=2,height=1,texture="wood",maxHealth=10};
            var block=new WallBlockState{id=wall.WorldId(room.id),health=10,maxHealth=10,level=room.id};
            room.wallBlocks=new[]{wall};
            var world=new WorldState();
            world.wallBlocks.Add(block);
            world.actors.Add(new ActorState{id="observer",level=room.id,player=true,connected=true});
            using var geometry=new SimulationGeometry(_=>room);
            int count=0;
            geometry.BlockRemoved+=(level,bounds)=>{
                if(level!=room.id || bounds!=new Rect(2,3,2,1) || !block.Destroyed)
                    throw new InvalidOperationException($"Ложное разрушение блока {block.id}, уровень={level}, границы={bounds}.");
                count++;
            };
            geometry.Reconcile(world);
            block.health=5;geometry.Reconcile(world,WorldChangeKind.WallBlocks);
            block.health=0;geometry.Reconcile(world,WorldChangeKind.WallBlocks);
            geometry.Reconcile(world);
            if(count!=1)throw new InvalidOperationException("Число разрушений блока "+count);
            Debug.Log("SceneryBurstChecks PASS");
        }
    }
}
#endif
