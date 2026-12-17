using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Observation harness, not an acceptance test for today's movement behaviour.
    // Production MovementController owns every resulting pose/position; no corrective moves are applied here.
    public static class MovementJunctionTraceChecks
    {
        public static void RunBatch()
        {
            try
            {
                string output=Argument("-movement-trace-output")??Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/movement-junction-20261122"));
                Directory.CreateDirectory(output);
                var report=Run(Environment.GetCommandLineArgs().Contains("-movement-trace-synthetic-only"),
                    Argument("-movement-world-source"),Environment.GetCommandLineArgs().Contains("-movement-all-junctions"));
                File.WriteAllText(Path.Combine(output,"trace.json"),StateJson.ToJson(report));
                File.WriteAllText(Path.Combine(output,"trace.csv"),Csv(report),new UTF8Encoding(false));
                Debug.Log($"Трасса MovementController экспортирована: fixtures={report.fixtures.Length}, cases={report.cases.Length}, steps={report.cases.Sum(item=>item.steps.Length)}, seed={report.seed}, настоящих стыков={report.realJunctionsTested}; {output}. Это наблюдение текущего кода, не подтверждение исправления и не прогон оригинала.");
                EditorApplication.Exit(0);
            }
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
            finally {FactoryContentSources.Clear();ActorBodySupport.Clear();}
        }
        private static string Argument(string name)
        {
            var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,name);
            if(index<0)return null;
            if(index+1>=args.Length || string.IsNullOrWhiteSpace(args[index+1]))throw new ArgumentException("Не задан аргумент "+name);
            return Path.GetFullPath(args[index+1]);
        }
        public static TraceReport Run(bool syntheticOnly=false,string worldSource=null,bool allJunctions=false)
        {
            WeaponCatalog.Load();ActorTypes.Load();Anatomy.Load();FootSupportCatalog.Load();ActorBodySupport.Clear();
            var report=new TraceReport {realSeed104Requested=!syntheticOnly && worldSource==null,sourcePath=worldSource};
            var fixtures=new List<Fixture>();
            if(!syntheticOnly)
            {
                var snapshot=worldSource==null?null:new Remains.Persistence.RecoverySnapshot(File.ReadAllText(worldSource));
                var world=snapshot==null?NewGameWorld.Create(104):snapshot.CreateLiveWorld();
                report.seed=world.seed;report.sourceWorld=world.worldId;report.sourceSnapshot=snapshot?.Id;
                string layoutBefore=StateJson.ToJson(world.factories.Select(f=>f.layout).ToArray());
                FactoryContentSources.Prepare(world,"factory:0");
                var room=RoomLayout.Load("factory:0",world);
                report.savedLayoutChanged=layoutBefore!=StateJson.ToJson(world.factories.Select(f=>f.layout).ToArray());
                if(snapshot!=null && report.savedLayoutChanged)throw new InvalidOperationException("Трасса не может представить сохранённую геометрию: подготовка изменила factory layout. Исходный файл не записывался.");
                var candidates=FindRealJunctions(room,world.seed).ToList();report.realCandidates=candidates.Count;
                IEnumerable<Fixture> selected=allJunctions?candidates.OrderBy(f=>f.flatEdgeDistance).ThenBy(f=>f.start.y):candidates;
                var real=selected.Take(allJunctions?16:1).ToArray();
                report.realJunctionsTested=real.Length;
                if(real.Length>0)
                {
                    if(!allJunctions && worldSource==null)real[0].id="seed104-junction";
                    fixtures.AddRange(real);report.realJunctionFound=true;
                }
                else
                {
                    report.realJunctionMissingReason=$"В seed={world.seed} не найдена проверенно свободная нижняя точка наклонной поверхности с плоской опорой по заданным критериям. Синтетические трассы явно помечены отдельно.";
                    Debug.LogWarning(report.realJunctionMissingReason);
                }
            }
            fixtures.Add(Synthetic(false));fixtures.Add(Synthetic(true));fixtures.Add(AirborneLip());
            var cases=new List<TraceCase>();
            foreach(var fixture in fixtures)
            {
                RoomSurfaces.Prepare(fixture.room);
                foreach(int rate in new[]{15,30,60,144})foreach(bool up in new[]{false,true})
                    cases.Add(Trace(fixture,rate,up,false));
                foreach(bool up in new[]{false,true})cases.Add(Trace(fixture,60,up,true));
            }
            report.fixtures=fixtures.ToArray();report.cases=cases.ToArray();report.traceComplete=true;
            return report;
        }
        private static ActorState Actor(Vector2 position)=>new() {id="junction-trace-player",player=true,connected=true,
            actorType="pony",anatomy="pony",health=100,level="factory:0",x=position.x,y=position.y};
        private static IEnumerable<Fixture> FindRealJunctions(RoomLayout room,int seed)
        {
            var hull=Anatomy.Movement(Actor(Vector2.zero));
            foreach(var slope in room.platforms.Where(surface=>surface.slopeDirection!=0).OrderByDescending(surface=>surface.slopeDirection))
            {
                int direction=slope.slopeDirection;
                float toe=direction>0?slope.x:slope.x+slope.width;
                var start=new Vector2(toe-direction*.05f,slope.y);
                if(!ActorTerrainMotion.IsClear(room,hull,start) || !ActorTerrainMotion.Supported(room,hull,start))continue;
                var at=start+Vector2.left*1.5f;
                if(!ActorTerrainMotion.IsClear(room,hull,at))continue;
                var flat=RoomSurfaces.Near(room,new Rect(start.x-hull.width*.5f,start.y-.02f,hull.width,.04f))
                    .Where(surface=>surface.slopeDirection==0 && Mathf.Abs(RoomSupport.Top(surface,start.x)-start.y)<=RoomSupport.ContactTolerance &&
                        start.x+hull.width*.5f>surface.x && start.x-hull.width*.5f<surface.x+surface.width).ToArray();
                if(flat.Length==0)continue;
                int index=Array.IndexOf(room.platforms,slope);
                yield return new Fixture {id="world-junction-"+index,provenance="saved/generated factory:0 static RoomLayout; no cropped/replaced geometry",
                    room=room,start=start,slopeSurface=index,seed=seed,
                    flatEdgeDistance=flat.Min(f=>Mathf.Abs((direction>0?f.x+f.width:f.x)-toe)),
                    description="Свободная нижняя точка склона с плоской опорой. Полный RoomLayout сохранён. A→D→A относится к мировым осям."};
            }
        }
        private static Fixture Synthetic(bool pit)
        {
            var floor=pit?new[]
            {
                new RoomSurface {x=-5,y=-.4f,width=5,height=.4f},
                new RoomSurface {x=1.6f,y=-.4f,width=3.4f,height=.4f},
                new RoomSurface {x=0,y=-1.2f,width=1.6f,height=.4f}
            }:new[]{new RoomSurface {x=-5,y=-.4f,width=10,height=.4f}};
            var ramp=new RoomSurface {x=0,y=0,width=2.4f,height=2.4f,slopeDirection=1,oneWay=true,shotsPassThrough=true,texture="floor",movementSound="metal"};
            return new Fixture {id=pit?"synthetic-pit-ramp":"synthetic-flat-under-ramp",provenance="explicit synthetic geometry, not an extracted game room",
                description=pit?"Двухклеточный разрыв 1,6 м, дно −0,8 м и наклонная опора. Геометрия не является доказательством конкретной пользовательской комнаты.":
                    "Плоский непрерывный нижний путь под односторонним склоном. Показывает влияние W/разворота на фактическую высоту.",
                room=new RoomLayout {id=pit?"trace-pit":"trace-overlap",left=-5,right=5,bottom=-4,top=8,
                    platforms=floor.Concat(new[]{ramp}).ToArray(),ladders=Array.Empty<RoomLadder>(),artwork=Array.Empty<RoomArtwork>()},
                start=new Vector2(-.05f,0),slopeSurface=floor.Length};
        }
        private static Fixture AirborneLip()
        {
            var hull=Anatomy.Movement(Actor(Vector2.zero));float gap=hull.width+.1f;
            return new Fixture {id="synthetic-airborne-lip-1cm",provenance="explicit synthetic adaptation of movement-comparison-20261109; actual pony hull",
                description="Пятки на 1 см ниже кромки, тело целиком в разрыве; до дальней стенки 5 см. Только D, без искусственного подъёма/подмены опоры. Разрыв равен фактической ширине pony +0,1 м.",
                room=new RoomLayout {id="trace-airborne-lip",left=-5,right=5,bottom=-5,top=8,ladders=Array.Empty<RoomLadder>(),artwork=Array.Empty<RoomArtwork>(),
                    platforms=new[]{new RoomSurface {x=-5,y=-1,width=5,height=1},new RoomSurface {x=gap,y=-1,width=5-gap,height=1}}},
                start=new Vector2(gap-hull.width*.5f-.05f,-.01f),airborneLip=true};
        }
        private static TraceCase Trace(Fixture fixture,int rate,bool up,bool hitch)
        {
            var actor=Actor(fixture.start);if(fixture.airborneLip)actor.vx=4.2f;
            ActorBodySupport.Bind(actor,fixture.room);
            try {return TraceBound(fixture,rate,up,hitch,actor);}
            finally {ActorBodySupport.Unbind(actor);}
        }
        private static TraceCase TraceBound(Fixture fixture,int rate,bool up,bool hitch,ActorState actor)
        {
            var controller=new MovementController(fixture.room);int recoveries=0;
            controller.PositionRecovered+=_=>recoveries++;
            var ids=fixture.room.platforms.Select((surface,index)=>(surface,index)).ToDictionary(item=>item.surface,item=>item.index);
            var rows=new List<TraceStep>();float elapsed=0;int previousSegment=-1;float previousInput=0;
            float duration=fixture.airborneLip ? .4f : 2.55f;
            while(elapsed<duration-.00001f)
            {
                int segment=fixture.airborneLip?0:elapsed<.35f-0.00001f?0:elapsed<1.35f-.00001f?1:2;
                float direction=fixture.airborneLip?1:segment==1?1:-1;
                float boundary=fixture.airborneLip?duration:segment==0 ? .35f : segment==1?1.35f:duration;
                bool reversal=rows.Count>0 && previousInput!=direction;
                float dt=Mathf.Min(hitch && segment!=previousSegment && rows.Count>0?1f/15:1f/rate,boundary-elapsed);
                if(dt<=.000001f) {elapsed=boundary;continue;}
                var before=Snapshot(fixture.room,actor,direction,ids);
                var input=new Vector2(direction,up?1:0);int recoveredBefore=recoveries;
                controller.Step(actor,input,false,dt);
                ActorPose.Advance(actor,dt);
                if(!float.IsFinite(actor.x) || !float.IsFinite(actor.y) || !float.IsFinite(actor.vx) || !float.IsFinite(actor.vy))
                    throw new InvalidOperationException($"Неисчислимое состояние трассы: fixture={fixture.id}, rate={rate}, step={rows.Count}.");
                var after=Snapshot(fixture.room,actor,direction,ids);
                var hull=new MovementHull {width=before.hullWidth,height=before.hullHeight};
                bool follow=SlopeContactMotion.TryFollow(fixture.room,hull,before.position,after.position.x,out float followHeight);
                rows.Add(new TraceStep {step=rows.Count,time=elapsed,dt=dt,input=input,inputReversed=reversal,
                    recoveryInvoked=recoveries!=recoveredBefore,before=before,after=after,
                    publicDefaultSlopeFollow=follow,publicDefaultSlopeHeight=follow?(float?)followHeight:null,
                    bodyDelta=after.bodyPosition-before.bodyPosition,anchorDelta=after.position-before.position});
                elapsed+=dt;previousInput=direction;previousSegment=segment;
            }
            return new TraceCase {id=fixture.id+"-"+rate+(hitch?"-hitch15":"")+(up?"-W":"-noW"),fixture=fixture.id,rate=rate,upHeld=up,
                hitchAtInputTransitions=hitch,steps=rows.ToArray(),summary=new Summary {steps=rows.Count,recoveries=recoveries,
                    reversals=rows.Count(row=>row.inputReversed),supportTransitions=rows.Count(row=>!row.before.contactSurfaces.SequenceEqual(row.after.contactSurfaces)),
                    flatFootprintWithoutLeadingPoint=rows.Count(row=>row.before.flatContactSurfaces.Length>0 && row.before.flatLeadingPointSurfaces.Length==0),
                    risingFromFlatWithoutLeadingPoint=rows.Count(row=>row.before.flatContactSurfaces.Length>0 && row.before.flatLeadingPointSurfaces.Length==0 && row.anchorDelta.y>.0001f),
                    unsupportedSteps=rows.Count(row=>!row.after.supported),maxRise=rows.Max(row=>row.anchorDelta.y),maxDrop=rows.Min(row=>row.anchorDelta.y),
                    finalPosition=actor.Position,finalBodyPosition=actor.BodyPosition}};
        }
        private static SupportSnapshot Snapshot(RoomLayout room,ActorState actor,float inputDirection,Dictionary<RoomSurface,int> ids)
        {
            var hull=Anatomy.Movement(actor);float half=hull.width*.5f;
            var contact=new List<int>();var flats=new List<int>();var leading=new List<int>();var centers=new List<int>();var slopes=new List<SlopeCandidate>();
            foreach(var surface in RoomSurfaces.NearForActors(room,new Rect(actor.x-half,actor.y-.5f,hull.width,1)))
            {
                int id=ids.TryGetValue(surface,out int value)?value:-1;
                if(surface.slopeDirection!=0)slopes.Add(new SlopeCandidate {surface=id,topAtCenter=RoomSupport.Top(surface,actor.x),topAtHull=RoomSupport.Top(surface,actor.x,hull.width)});
                bool overlaps=actor.x+half>surface.x && actor.x-half<surface.x+surface.width;
                if(!overlaps || Mathf.Abs(actor.y-RoomSupport.Top(surface,actor.x,hull.width))>RoomSupport.ContactTolerance)continue;
                contact.Add(id);
                if(surface.slopeDirection!=0)continue;
                flats.Add(id);
                if(RoomSupport.ContainsX(surface,actor.x))centers.Add(id);
                if(RoomSupport.ContainsX(surface,actor.x+inputDirection*half))leading.Add(id);
            }
            var resolved=SlopeLocomotionPose.ResolveSupport(room,hull,actor.Position);
            return new SupportSnapshot {position=actor.Position,bodyPosition=actor.BodyPosition,vx=actor.vx,vy=actor.vy,
                pose=actor.pose,crouched=actor.crouched,climbing=actor.climbing,hullWidth=hull.width,hullHeight=hull.height,
                supported=ActorTerrainMotion.Supported(room,hull,actor.Position),isClear=ActorTerrainMotion.IsClear(room,hull,actor.Position),
                contactSurfaces=contact.OrderBy(id=>id).ToArray(),flatContactSurfaces=flats.ToArray(),flatLeadingPointSurfaces=leading.ToArray(),flatCenterPointSurfaces=centers.ToArray(),
                slopeCandidates=slopes.ToArray(),presentationResolvedSupport=resolved!=null && ids.TryGetValue(resolved,out int resolvedId)?resolvedId:-1,
                presentationResolvedHeight=resolved!=null?(float?)RoomSupport.Top(resolved,actor.x,hull.width):null};
        }
        private static string Csv(TraceReport report)
        {
            var csv=new StringBuilder("case,fixture,step,time,dt,inputX,inputY,reversed,beforeX,beforeY,beforeBodyX,beforeBodyY,beforeVx,beforeVy,beforeSupported,beforeContacts,beforeFlat,beforeLeading,beforeCenter,afterX,afterY,afterBodyX,afterBodyY,afterVx,afterVy,afterSupported,afterContacts,afterFlat,afterLeading,afterCenter,presentationSupport,presentationHeight,defaultSlopeFollow,defaultSlopeHeight,climbing,recovery\n");
            foreach(var item in report.cases)foreach(var row in item.steps)
            {
                var a=row.before;var b=row.after;
                object[] fields={item.id,item.fixture,row.step,row.time,row.dt,row.input.x,row.input.y,row.inputReversed,
                    a.position.x,a.position.y,a.bodyPosition.x,a.bodyPosition.y,a.vx,a.vy,a.supported,string.Join("|",a.contactSurfaces),string.Join("|",a.flatContactSurfaces),string.Join("|",a.flatLeadingPointSurfaces),string.Join("|",a.flatCenterPointSurfaces),
                    b.position.x,b.position.y,b.bodyPosition.x,b.bodyPosition.y,b.vx,b.vy,b.supported,string.Join("|",b.contactSurfaces),string.Join("|",b.flatContactSurfaces),string.Join("|",b.flatLeadingPointSurfaces),string.Join("|",b.flatCenterPointSurfaces),
                    b.presentationResolvedSupport,b.presentationResolvedHeight,row.publicDefaultSlopeFollow,row.publicDefaultSlopeHeight,b.climbing,row.recoveryInvoked};
                csv.AppendLine(string.Join(",",fields.Select(field=>"\""+(Convert.ToString(field,CultureInfo.InvariantCulture)??"").Replace("\"","\"\"")+"\"")));
            }
            return csv.ToString();
        }
        [Serializable] public sealed class TraceReport
        {
            public string sourcePath,sourceWorld,sourceSnapshot;
            public int seed,realCandidates,realJunctionsTested;
            public bool savedLayoutChanged;
            public bool traceComplete,bugFixed=false,originalRuntimeCompared=false,realSeed104Requested,realJunctionFound;
            public string realJunctionMissingReason;
            public string scope="Editor simulation of current stock MovementController, static RoomLayout only; not Player/AIR/network/moving body verification.";
            public string interpretation="actual feet/body state is observed. presentationResolvedSupport uses the public animation support selector, not a private physics-selected surface. publicDefaultSlopeFollow uses public keepFlatPath=false overload; it is a diagnostic comparator, not a claim about the controller's private keepFlatPath decision. Leading/center candidates use public ContainsX and contact-height tolerance; private heldLadder is not inspected.";
            public Fixture[] fixtures;public TraceCase[] cases;
        }
        [Serializable] public sealed class Fixture {public string id,provenance,description;public int seed,slopeSurface=-1;public float flatEdgeDistance;public bool airborneLip;public Vector2 start;public RoomLayout room;}
        [Serializable] public sealed class TraceCase {public string id,fixture;public int rate;public bool upHeld,hitchAtInputTransitions;public TraceStep[] steps;public Summary summary;}
        [Serializable] public sealed class TraceStep
        {public int step;public float time,dt;public Vector2 input,anchorDelta,bodyDelta;public bool inputReversed,recoveryInvoked,publicDefaultSlopeFollow;public float? publicDefaultSlopeHeight;public SupportSnapshot before,after;}
        [Serializable] public sealed class SupportSnapshot
        {
            public Vector2 position,bodyPosition;public float vx,vy,hullWidth,hullHeight;public string pose;
            public bool supported,isClear,crouched,climbing;public int[] contactSurfaces,flatContactSurfaces,flatLeadingPointSurfaces,flatCenterPointSurfaces;
            public SlopeCandidate[] slopeCandidates;public int presentationResolvedSupport;public float? presentationResolvedHeight;
        }
        [Serializable] public sealed class SlopeCandidate {public int surface;public float topAtCenter,topAtHull;}
        [Serializable] public sealed class Summary
        {public int steps,recoveries,reversals,supportTransitions,flatFootprintWithoutLeadingPoint,risingFromFlatWithoutLeadingPoint,unsupportedSteps;public float maxRise,maxDrop;public Vector2 finalPosition,finalBodyPosition;}
    }
}
