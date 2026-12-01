using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Editor
{
    // Diagnostic fixtures only. Runs the actual controller; no pose is used as support truth.
    public static class ActorEdgeAssistChecks
    {
        public static void RunBatch()
        {
            try
            {
                Run();ActorStepChecks.Run();MovementChecks.Run();SlopedSupportChecks.Run();
                LadderHoldChecks.Run();LadderPoseContactChecks.Run();LadderEntryPoseChecks.Run();
                FactoryLadderLandingChecks.Run();
                var report=MovementJunctionTraceChecks.Run();
                string output=System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,"../../.reference/movement-junction-20261122/after-edge.json"));
                System.IO.File.WriteAllText(output,Remains.Serialization.StateJson.ToJson(report));
                UnityEditor.EditorApplication.Exit(0);
            }
            catch(Exception error) {Debug.LogException(error);UnityEditor.EditorApplication.Exit(1);}
        }
        public static void Run()
        {
            WeaponCatalog.Load();ActorTypes.Load();Anatomy.Load();FootSupportCatalog.Load();ActorBodySupport.Clear();
            foreach(int rate in new[]{15,30,60,144})
            {
                float dt=1f/rate;
                Crossing(dt,false);Crossing(dt,true);
                Reject(dt,"deep",-.201f,Vector2.right);
                Reject(dt,"ceiling",-.01f,Vector2.right);
                Reject(dt,"wall",-.01f,Vector2.right);
                Reject(dt,"upward",-.01f,Vector2.right);
                Reject(dt,"npc",-.01f,Vector2.right);
                Reject(dt,"no-input",-.01f,Vector2.zero);
                JumpGesture(dt);
            }
            Debug.Log("Помощь краю: PASS — 15/30/60/144 Гц; щель и провал 1 см, W с инерцией, отказы по глубине, потолку, стене, подъёму, NPC, отсутствию ввода и жесту прыжка до новой опоры.");
        }
        private static ActorState Actor(float y=-.01f)=>new ActorState {id="edge-player",player=true,connected=true,
            actorType="pony",anatomy="pony",health=100,x=.55f,y=y,vx=4.2f};
        private static RoomLayout Room(string variant="")
        {
            var surfaces=new System.Collections.Generic.List<RoomSurface> {
                new RoomSurface {x=-5,y=-1,width=5,height=1},
                new RoomSurface {x=1.1f,y=-1,width=3.9f,height=1}};
            if(variant=="ceiling") surfaces.Add(new RoomSurface {x=.05f,y=Anatomy.Movement(Actor()).height-.005f,width=2,height=.5f});
            if(variant=="wall") surfaces.Add(new RoomSurface {x=1.1f,y=0,width=.5f,height=4});
            return new RoomLayout {id="edge-assist-"+variant,left=-5,right=5,bottom=-8,top=12,
                platforms=surfaces.ToArray(),ladders=Array.Empty<RoomLadder>(),artwork=Array.Empty<RoomArtwork>()};
        }
        private static void Crossing(float dt,bool up)
        {
            var actor=Actor();var room=Room();var motion=new MovementController(room);
            for(int i=0;i<Mathf.CeilToInt(.4f/dt);i++) motion.Step(actor,up?Vector2.up:Vector2.right,false,dt);
            Require(actor.x>.6f && actor.y>=-.0001f && ActorTerrainMotion.Supported(room,Anatomy.Movement(actor),actor.Position),
                "Не пройден край 1 см"+(up?" с W":""),dt,actor);
        }
        private static void Reject(float dt,string reason,float y,Vector2 input)
        {
            var actor=Actor(y);if(reason=="npc") actor.player=false;
            if(reason=="upward") actor.vy=2;
            var room=Room(reason);var motion=new MovementController(room);
            // One contact attempt; upward motion must not gain an instantaneous support correction.
            float startY=actor.y;
            motion.Step(actor,input,false,dt);
            bool supported=ActorTerrainMotion.Supported(room,Anatomy.Movement(actor),actor.Position);
            Require(!supported && (reason=="upward" || actor.y<=startY+.0001f),"Неверное разрешение помощи: "+reason,dt,actor);
        }
        private static void JumpGesture(float dt)
        {
            var room=Room();var actor=Actor(0);actor.x=-1;actor.vx=0;
            var motion=new MovementController(room);
            motion.Step(actor,Vector2.zero,true,dt,jumpHeld:true);
            int steps=0;
            while(actor.vy>0 && steps++<Mathf.CeilToInt(3/dt)) motion.Step(actor,Vector2.zero,false,dt,jumpHeld:true);
            Require(actor.y>.2f && actor.vy<=0,"Не состоялся реальный прыжок до вершины",dt,actor);
            // Fixture relocation preserves the same controller's gesture. It isolates its
            // descending lip eligibility from the exact horizontal ballistic trajectory.
            actor.Position=new Vector2(.55f,-.01f);actor.vx=4.2f;actor.vy=0;
            motion.Step(actor,Vector2.right,false,dt);
            Require(actor.y<0 && !ActorTerrainMotion.Supported(room,Anatomy.Movement(actor),actor.Position),
                "Прыжок разрешил помощь до новой опоры",dt,actor);
            actor.Position=new Vector2(-1,.01f);actor.vx=0;actor.vy=-1;
            for(int i=0;i<Mathf.CeilToInt(.15f/dt);i++) motion.Step(actor,Vector2.zero,false,dt);
            Require(ActorTerrainMotion.Supported(room,Anatomy.Movement(actor),actor.Position),"Нет новой опоры после прыжка",dt,actor);
            actor.Position=new Vector2(.55f,-.01f);actor.vx=4.2f;actor.vy=0;
            for(int i=0;i<Mathf.CeilToInt(.15f/dt);i++) motion.Step(actor,Vector2.right,false,dt);
            Require(actor.y>=-.0001f && actor.x>.6f,"Жест прыжка не сброшен новой опорой",dt,actor);
        }
        private static void Require(bool condition,string message,float dt,ActorState actor)
        {
            if(!condition) throw new InvalidOperationException($"{message}: dt={dt}, actor={actor.id}, position={actor.Position}, velocity=({actor.vx},{actor.vy}).");
        }
    }
}
