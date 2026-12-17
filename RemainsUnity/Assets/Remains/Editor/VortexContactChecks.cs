using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class VortexContactChecks
    {
        public static void Generate()
        {
            const string path="Assets/Remains/Resources/"+VortexSparks.Key+".prefab";
            if(AssetDatabase.LoadAssetAtPath<GameObject>(path)==null)
            {
                var material=GameAssets.Load<Material>("Presentation/Effects/lamp-break")??
                    throw new InvalidOperationException("Нет материала для искр Вертушки.");
                var root=new GameObject("Искры Вертушки");
                try
                {
                    var p=root.AddComponent<ParticleSystem>();p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                    var main=p.main;main.loop=false;main.playOnAwake=false;main.duration=.1f;
                    main.startLifetime=new ParticleSystem.MinMaxCurve(.1f,.32f);main.startSpeed=new ParticleSystem.MinMaxCurve(1.8f,4f);
                    main.startSize=new ParticleSystem.MinMaxCurve(.018f,.04f);main.startColor=new Color(1,.75f,.2f);
                    main.gravityModifier=1;main.simulationSpace=ParticleSystemSimulationSpace.World;main.stopAction=ParticleSystemStopAction.Destroy;
                    var emission=p.emission;emission.rateOverTime=0;
                    emission.SetBursts(new[]{new ParticleSystem.Burst(0,3,7)});
                    var shape=p.shape;shape.shapeType=ParticleSystemShapeType.Circle;shape.arc=90;shape.radius=.025f;
                    var renderer=p.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;
                    renderer.renderMode=ParticleSystemRenderMode.Stretch;renderer.lengthScale=2;renderer.velocityScale=.025f;
                    PrefabUtility.SaveAsPrefabAsset(root,path);
                }
                finally{UnityEngine.Object.DestroyImmediate(root);}
            }
            Run();
        }

        public static void Run()
        {
            Anatomy.Load();ActorTypes.Load();
            var particles=GameAssets.Load<ParticleSystem>(VortexSparks.Key);
            Require(particles!=null && particles.main.stopAction==ParticleSystemStopAction.Destroy &&
                particles.GetComponent<ParticleSystemRenderer>().sharedMaterial!=null,"Префаб искр");
            foreach(int side in new[]{-1,1})
            {
                var sparks=UnityEngine.Object.Instantiate(particles,Vector3.zero,VortexSparks.Rotation(side));
                try
                {
                    sparks.Simulate(.04f,true,true,false);
                    var samples=new ParticleSystem.Particle[10];
                    int count=sparks.GetParticles(samples);
                    Require(count>=3 && count<=7,"Количество искр "+count);
                    for(int i=0;i<count;i++)Require(samples[i].velocity.x*side<0,"Искра летит внутрь стены");
                }
                finally{UnityEngine.Object.DestroyImmediate(sparks.gameObject);}
                foreach(int hz in new[]{30,60,144})Check(side,hz);
            }
            Debug.Log("Vortex walls PASS");
        }
        private static void Check(int side,int hz)
        {
            var world=new WorldState();
            var player=new ActorState {id="guest",owner="peer",connected=true,player=true};
            var robot=new ActorState {id="robot",actorType="vortex",anatomy="vortex",owner=player.owner,health=15,generation=3};
            world.actors.Add(player);world.actors.Add(robot);
            var room=new RoomLayout {id=robot.level,left=-8,right=8,bottom=-2,top=6,platforms=new[]{
                new RoomSurface {x=side>0?2:-3,y=0,width=1,height=2,sourceWallBlockId="wall"},
                new RoomSurface {x=-2,y=-1,width=4,height=1,sourceWallBlockId="floor"}}};
            RoomSurfaces.Prepare(room);
            var wall=new WallBlockState {id="wall",level=robot.level,health=40,maxHealth=40};
            var floor=new WallBlockState {id="floor",level=robot.level,health=40,maxHealth=40};
            world.wallBlocks.Add(wall);world.wallBlocks.Add(floor);
            var brain=new NpcCreatureController();
            var type=ActorTypes.Get("vortex");
            VortexContactMessage hit=default;
            brain.VortexContact+=(actor,p,direction)=>hit=new VortexContactMessage {world=world.worldId,branch=world.branchId,
                level=actor.level,actor=actor.id,generation=actor.generation,life=actor.lifecycleSequence,
                point=p,side=direction,token=Guid.NewGuid().ToString("N")};
            bool Submit(bool pause=false)=>CoopSession.ResolveVortexContact(world,player,hit,_=>pause,_=>room,out var changed) && changed;
            robot.vy=-2;
            brain.Step(robot,type,null,new Vector2(0,-3),room,null,1f/hz);
            Require(hit.token==null && robot.vy>0,"Пол");
            robot.Velocity=new Vector2(3*side,0);
            for(int i=0;i<hz && hit.token==null;i++)brain.Step(robot,type,null,new Vector2(4*side,0),room,null,1f/hz);
            var writer=new Mirror.NetworkWriter();writer.Write(hit);
            var reader=new Mirror.NetworkReader(writer.ToArraySegment());
            hit=reader.Read<VortexContactMessage>();
            Require(reader.Position==writer.Position && writer.Position>0,"Передача контакта Mirror");
            Require(hit.side==side && robot.vx*side<0 && !Submit(true),"Контакт или пауза");
            player.owner="other";Require(!Submit(),"Чужой владелец");player.owner=robot.owner;
            hit.generation--;Require(!Submit(),"Старая выдача");hit.generation++;
            hit.side=-side;Require(!Submit(),"Противоположная грань");hit.side=side;
            Require(Submit() && !Submit() && wall.health==20 && wall.revision==1,"Повтор контакта");
            var token=hit.token;
            for(int i=0;i<4*hz && hit.token==token;i++)brain.Step(robot,type,null,new Vector2(4*side,0),room,null,1f/hz);
            Require(hit.token!=token && Submit() && wall.Destroyed && wall.revision==2 && floor.health==40,"Второй контакт");
        }
        private static void Require(bool ok,string reason)
        {if(!ok)throw new InvalidOperationException("Вертушка: "+reason);}
    }
}
