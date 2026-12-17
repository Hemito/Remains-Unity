using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Editor
{
    public static class FactoryClimbChecks
    {
        private static void VerifyEntranceDescent(RoomLayout room,RoomSurface entrance,float dt)
        {
            // The four tiles at the entrance have no straight route past the upper lip.
            float lip=entrance.x+4*entrance.width;
            foreach(bool down in new[]{false,true})
            {
                var actor=new ActorState {id="entrance-descent",level=room.id,anatomy="pony",actorType="pony",
                    health=100,player=true,connected=true,x=lip,y=entrance.y+4*entrance.height};
                var controller=new MovementController(room);
                ActorBodySupport.Bind(actor,room);
                var hull=Anatomy.Movement(actor);
                for(int step=0;step<Mathf.CeilToInt(3/dt) && actor.x>entrance.x-hull.width*.5f;step++)
                {
                    controller.Step(actor,new Vector2(-1,down?-1:0),false,dt);
                    ActorPose.Advance(actor,dt);
                    float expected=entrance.y+Mathf.Clamp(actor.x+hull.width*.5f-entrance.x,0,lip-entrance.x);
                    if(!down && actor.crouched || Mathf.Abs(actor.y-expected)>.001f || !ActorTerrainMotion.Supported(room,hull,actor.Position))
                        throw new InvalidOperationException($"Спуск на входе завода: dt={dt}, S={down}, шаг={step}, позиция={actor.Position}, ожидалось y={expected}, присед={actor.crouched}.");
                }
                if(down && !actor.crouched) throw new InvalidOperationException("Спуск перехватил S вместо перехода к ползанию.");
                if(actor.x>entrance.x-hull.width*.5f) throw new InvalidOperationException($"Спуск остановился на заводе: dt={dt}, S={down}, позиция={actor.Position}.");
            }
        }
        public static void Run()
        {
            LadderEntryPoseChecks.Run();
            Anatomy.Load();ActorTypes.Load();WeaponCatalog.Load();PonyAnimationData.Load();
            var state=new WorldState {seed=104,mechanismVersion=1};
            const string level="factory:0";
            try
            {
                FactoryPreparation.Create(state,FactoryCatalogAsset.Load(),0);
                FactoryContentSources.Prepare(state,level);
                var room=RoomAuthoring.Load(level,state).CreateLayout(false);
                RoomSurfaces.Prepare(room);
                var settings=MovementSettings.Load();
                // First factory stair above a continuous floor in the seed 104 entrance room.
                var entrance=Array.Find(room.platforms,s=>s.slopeDirection==1 && s.x==20 && s.y==room.spawnY);
                if(entrance==null)throw new InvalidOperationException("Не найдена входная лестница завода 0, seed 104, x=20.");
                foreach(int rate in new[]{30,60,144})
                {
                    SlopedSupportChecks.VerifyLowerRoute(room,entrance,1f/rate,false);
                    SlopedSupportChecks.VerifyLowerRoute(room,entrance,1f/rate,true);
                    VerifyEntranceDescent(room,entrance,1f/rate);
                    Check(state,room,settings,level,rate);
                }
            }
            finally{FactoryContentSources.Clear();}
        }
        private static void Check(WorldState state,RoomLayout room,MovementSettings settings,string level,int rate)
        {
            var issues=new List<string>();
            int starts=0,stops=0,skipped=0,ceilings=0,entry=0;
            var grid=FactoryContentSources.Require(state,level).GetComponent<FactoryLevelRoot>().Prepared.Grid;
            foreach(var ladder in room.ladders)
            {
                float axis=ladder.x+ladder.movementOffset;
                var actor=new ActorState {id="test",owner="test",player=true,connected=true,anatomy="pony",level=level,
                    actorType="pony",health=100,pose="idle",facing=1,x=axis,y=ladder.bottom};
                var hull=Anatomy.Movement(actor);
                if(!ActorTerrainMotion.IsClear(room,hull,actor.Position))
                {
                    var bounds=Rect.MinMaxRect(axis-hull.width*.5f,ladder.bottom-.01f,axis+hull.width*.5f,ladder.top);
                    foreach(var surface in RoomSurfaces.NearStatic(room,bounds))
                    {
                        if(rate==60)Debug.Log($"Соседняя поверхность ({surface.x:R},{surface.y:R}) {surface.width:R}×{surface.height:R}, балка={surface.oneWay}, ширина тела={hull.width}.");
                        if(surface.x+surface.width<=bounds.xMin || surface.x>=bounds.xMax)continue;
                        float top=RoomSupport.Top(surface,axis);
                        if(top<=ladder.bottom || top>=ladder.top ||
                            !ActorTerrainMotion.IsClear(room,hull,new Vector2(axis,top)))continue;
                        actor.y=top;break;
                    }
                    if(!ActorTerrainMotion.IsClear(room,hull,actor.Position))
                    {
                        for(int step=1;step<=12;step++)
                        {
                            float offset=.05f*step;
                            if(ActorTerrainMotion.IsClear(room,hull,new Vector2(axis-offset,actor.y))){actor.x=axis-offset;break;}
                            if(ActorTerrainMotion.IsClear(room,hull,new Vector2(axis+offset,actor.y))){actor.x=axis+offset;break;}
                        }
                    }
                    if(rate==60)Debug.Log($"Вход рядом с препятствием {actor.Position}, низ {ladder.bottom}, верх {ladder.top}.");
                }
                if(!ActorTerrainMotion.IsClear(room,hull,actor.Position) || ladder.top-actor.y<1 ||
                    LadderMotion.Select(room.ladders,actor.x,actor.y,false,null)!=ladder)
                {skipped++;continue;}
                ActorBodySupport.Bind(actor,room);
                var motion=new MovementController(room,settings);
                float dt=1f/rate;
                void Step(Vector2 input){ActorPose.Advance(actor,dt);motion.Step(actor,input,false,dt);}
                void CheckRest()
                {
                    float height=actor.y;
                    for(int j=0;j<rate/3;j++)
                    {
                        Step(Vector2.zero);
                        if(actor.climbing && actor.vy==0 && actor.y==height && actor.pose=="climb" &&
                            PonyMotionFrames.Sample(actor,actor.poseTime)==0)continue;
                        issues.Add($"Остановка на лестнице {axis:R}, такт {j}, хват={actor.climbing}, y={height:R}→{actor.y:R}, vy={actor.vy:R}, поза={actor.pose}, время={actor.poseTime:R}.");
                        break;
                    }
                }
                starts++;
                Step(Vector2.up);
                CheckRest();
                if(actor.BodyPosition.y>actor.y+.0001f)
                {
                    entry++;
                    if(!ActorTerrainMotion.IsClear(room,hull,actor.BodyPosition))
                        issues.Add($"Пересечение при хвате {actor.BodyPosition}");
                }
                int limit=Mathf.CeilToInt((ladder.top-ladder.bottom)/settings.climbSpeed/dt)+20;
                int stationary=0;bool finished=false;
                for(int i=0;i<limit;i++)
                {
                    float before=actor.y;
                    Step(Vector2.up);
                    if(actor.y>=ladder.top-.001f){finished=true;break;}
                    if(i==rate/4 && actor.climbing)
                    {
                        CheckRest();
                        stops++;
                    }
                    stationary=actor.y<=before+.0001f?stationary+1:0;
                    if(stationary>=10)
                    {
                        float y=actor.y;
                        bool blocked=!ActorTerrainMotion.IsClear(room,hull,actor.Position+Vector2.up*.05f);
                        int col=(int)(axis/grid.Level.Cell),row=grid.Level.Height-1-(int)(y/grid.Level.Cell);
                        string template=grid.Owner(col,row).Cell.Template;
                        string context=$"room={template} at={actor.Position} bottom={ladder.bottom} top={ladder.top} pose={actor.pose} blocked={blocked}";
                        if(!blocked || !actor.climbing || actor.pose!="climb")issues.Add(context);
                        else
                        {
                            ceilings++;
                            for(int j=0;j<10;j++)Step(Vector2.down);
                            if(actor.y>=y-.01f)issues.Add("спуск "+context);
                            if(rate==60)Debug.Log("Ceiling "+context);
                        }
                        finished=true;
                        break;
                    }
                }
                if(!finished)issues.Add($"Не завершён подъём {actor.Position}, верх {ladder.top}.");
            }
            Debug.Log($"Factory climb {rate}: ladders={room.ladders.Length} starts={starts} stops={stops} skipped={skipped} ceilings={ceilings} entry={entry} issues={issues.Count}");
            if(skipped>0 || starts==0 || stops!=starts)issues.Add($"Покрытие лестниц {starts}/{room.ladders.Length}, остановок {stops}.");
            if(issues.Count>0)throw new InvalidOperationException(string.Join(" | ",issues.GetRange(0,Math.Min(6,issues.Count))));
        }
    }
}
