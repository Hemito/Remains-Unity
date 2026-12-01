using System;
using System.Collections.Generic;
using System.IO;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Correctness checks only: no camera, GPU timing, original AIR or performance claim.
    public static class ActorLedgeClimbChecks
    {
        [Serializable] public sealed class Case
        {public string name;public float dt,x,y;public bool accepted,crouched;}
        [Serializable] public sealed class Report
        {public bool success;public string detail,utc;public List<Case> cases=new();}
        private static readonly MovementHull Standing=new() {width=1,height=1.4f};
        private static readonly MovementHull Crouching=new() {width=1,height=.7f};
        public static void RunBatch()
        {
            try
            {
                Run();ActorStepChecks.Run();ActorEdgeAssistChecks.Run();MovementChecks.Run();
                SlopedSupportChecks.Run();LadderHoldChecks.Run();LadderPoseContactChecks.Run();LadderEntryPoseChecks.Run();
                EditorApplication.Exit(0);
            }
            catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static Report Run()
        {
            string output=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/ledge-climb-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")));
            Directory.CreateDirectory(output);var report=new Report {utc=DateTime.UtcNow.ToString("O")};
            try
            {
                WeaponCatalog.Load();ActorTypes.Load();Anatomy.Load();FootSupportCatalog.Load();ActorBodySupport.Clear();
                foreach(float dt in new[]{1f/15,1f/30,1f/60,1f/144,.1f})foreach(int direction in new[]{-1,1})
                {
                    var room=Room(direction);var start=new Vector2(-direction*.5f,0);
                    var delta=new Vector2(direction*4.2f*dt,-.01f);
                    var blocked=ActorTerrainMotion.Move(room,Standing,start,delta,false);
                    bool accepted=ActorLedgeClimbMotion.TryMove(room,Standing,Crouching,start,delta,blocked,.8f,out var landed);
                    Require(accepted && Mathf.Abs(landed.x-start.x-delta.x)<.0001f && Mathf.Abs(landed.y-.8f)<.0001f,
                        "Плоский борт0,8м не пройден",dt,landed);
                    Require(ActorTerrainMotion.IsClear(room,Crouching,landed) && ActorTerrainMotion.Supported(room,Crouching,landed),
                        "Нет свободного места/опоры после подъёма",dt,landed);
                    Record(report,"core-"+direction,dt,accepted,landed,false);
                    Controller(report,dt,direction,"normal");Controller(report,dt,direction,"inertia");
                    Controller(report,dt,direction,"crouch-final");
                    foreach(string reason in new[]{"no-W","npc","jump","airborne","disabled","ceiling"})
                        Controller(report,dt,direction,reason);
                }
                foreach(int direction in new[]{-1,1})
                {
                    foreach(string reason in new[]{"lower-band","below-band","tall","slope","one-way","unsupported","ceiling","across-obstacle","body-target","disabled"})
                        RejectCore(report,direction,reason);
                }
                report.success=true;report.detail="PASS — grounded climb, обе стороны15/30/60/144Гц и100мс; swept clearance, опора, W/inertia, immediate stand/crouch и отказы. Не AIR/Player comparison.";
                Debug.Log($"Взбирание из опоры: PASS — cases={report.cases.Count}, отчёт={output}.");return report;
            }
            catch(Exception error){report.detail=error.ToString();throw;}
            finally {ActorBodySupport.Clear();File.WriteAllText(Path.Combine(output,"report.json"),JsonUtility.ToJson(report,true));}
        }
        private static RoomLayout Room(int direction,string variant="")
        {
            float height=variant=="lower-band"?.6f:variant=="below-band"?.5f:variant=="tall"?1.5f:.8f;
            var ledge=new RoomSurface {x=direction>0?0:-4,y=0,width=4,height=height,
                oneWay=variant=="one-way",slopeDirection=variant=="slope"?direction:0};
            var surfaces=new List<RoomSurface> {new RoomSurface {x=-5,y=-2,width=10,height=2}};
            if(variant!="body-target")surfaces.Add(ledge);
            // A standing body starts beside this ceiling; only the upward crouched
            // route collides with it. Final-only ceiling leaves the route clear.
            if(variant=="ceiling")surfaces.Add(new RoomSurface {x=direction>0?-1:0,y=1.4f,width=1,height=.2f});
            if(variant=="crouch-final")surfaces.Add(new RoomSurface {x=direction>0?.001f:-4,y=1.6f,width=3.999f,height=.2f});
            if(variant=="across-obstacle")surfaces.Add(new RoomSurface {x=direction>0?.001f:-.5f,y=1.45f,width=.499f,height=.2f});
            var room=new RoomLayout {id="ledge-climb-"+direction+"-"+variant,left=-5,right=5,bottom=-5,top=8,
                platforms=surfaces.ToArray(),ladders=Array.Empty<RoomLadder>(),artwork=Array.Empty<RoomArtwork>()};
            if(variant=="body-target")room.bodySurfaces=new List<RoomSurface>{ledge};
            RoomSurfaces.Prepare(room);return room;
        }
        private static void RejectCore(Report report,int direction,string reason)
        {
            var room=Room(direction,reason);var start=new Vector2(-direction*.5f,reason=="unsupported"?.1f:0);
            var delta=new Vector2(direction*.2f,-.01f);
            var blocked=ActorTerrainMotion.Move(room,Standing,start,delta,false);
            bool accepted=ActorLedgeClimbMotion.TryMove(room,Standing,Crouching,start,delta,blocked,reason=="disabled"?0:.8f,out var landed);
            Require(!accepted,"Неверное разрешение core: "+reason,0,landed);
            Record(report,"core-reject-"+direction+"-"+reason,0,accepted,landed,false);
        }
        private static void Controller(Report report,float dt,int direction,string reason)
        {
            var room=Room(direction,reason);var settings=MovementSettings.Load();
            if(reason=="disabled")settings.ledgeClimbHeadBand=0;
            var actor=new ActorState {id="ledge-player",player=reason!="npc",connected=true,actorType="pony",anatomy="pony",health=100,
                x=-direction*.5f,y=reason=="airborne"?.1f:0,vx=direction*4.2f};
            var motion=new MovementController(room,settings);
            var input=new Vector2(reason=="inertia"?0:direction,reason=="no-W"?0:1);
            motion.Step(actor,input,reason=="jump",dt);
            bool expected=reason=="normal" || reason=="inertia" || reason=="crouch-final";
            bool climbed=Mathf.Abs(actor.y-.8f)<.0001f;
            Require(climbed==expected,"Неверное решение controller: "+reason,dt,actor.Position);
            if(expected)
            {
                Require(actor.crouched==(reason=="crouch-final"),"Неверная конечная стойка: "+reason,dt,actor.Position);
                Require(ActorTerrainMotion.IsClear(room,Anatomy.Movement(actor),actor.Position) &&
                    ActorTerrainMotion.Supported(room,Anatomy.Movement(actor),actor.Position),"Controller оставил тело без clearance/опоры",dt,actor.Position);
            }
            Record(report,"controller-"+direction+"-"+reason,dt,climbed,actor.Position,actor.crouched);
        }
        private static void Record(Report report,string name,float dt,bool accepted,Vector2 position,bool crouched)
            =>report.cases.Add(new Case {name=name,dt=dt,accepted=accepted,x=position.x,y=position.y,crouched=crouched});
        private static void Require(bool valid,string reason,float dt,Vector2 position)
        {if(!valid)throw new InvalidOperationException($"Взбирание из опоры: {reason}; dt={dt}, position={position}.");}
    }
}
