using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using Remains.Domain;
using Remains.Gameplay;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;

namespace Remains.Editor
{
    public static class RoomDoorIndexChecks
    {
        private static readonly FieldInfo IndexField=typeof(RoomLayout).GetField("surfaceIndex",BindingFlags.Instance|BindingFlags.NonPublic);
        public static void RunBatch()
        {
            try {Run();RoomSurfaceIndexChecks.Run();EditorApplication.Exit(0);}
            catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static void Run()
        {
            const string level="door-index-fixture";const int authoredCount=7900;
            var authored=Enumerable.Range(0,authoredCount).Select(i=>new RoomSurface
            {x=i%100*4-200,y=i/100*4-160,width=2,height=i%31==0?1:.2f,slopeDirection=i%31==0?1:0,
                oneWay=i%7==0,texture="floor"}).ToArray();
            var room=Layout(authored);room.dynamicSurfaces=new DynamicSurfaceFrame();
            room.dynamicSurfaces.ReconcileIds(new[]{new DynamicSurfaceSpec("moving",true,false,"floor","stone")});
            room.dynamicSurfaces.SetPose(0,new Rect(-3,1,2,.2f),new Rect(-2,2,2,.2f),0,1,1,true);
            room.bodySurfaces=new List<RoomSurface>{new(){x=-1,y=2,width=2,height=.2f,oneWay=true,texture="body"}};
            var world=new WorldState {worldId="door-index-world"};
            world.actors.Add(new ActorState {id="loader",player=true,connected=true,level=level});
            for(int i=0;i<24;i++)world.doors.Add(new DoorState {id="door-"+i,definition=i%2==0?"grate":"door",
                level=level,x=i*2-20,y=i%3*2,width=.3f,height=2,surfaceTexture="door:metal"});
            using var geometry=new SimulationGeometry(_=>room);geometry.Reconcile(world);
            Require(ReferenceEquals(room,geometry.Get(level)),"Сменился объект общей геометрии.");
            Check("initial");Benchmark(room,Fresh());long revision=geometry.OcclusionRevision(level);
            var noChange=Index(room);world.doors[0].revision++;
            geometry.Reconcile(world,WorldChangeKind.Doors);
            Require(ReferenceEquals(noChange,Index(room)) && revision==geometry.OcclusionRevision(level),"Версия без формы перестроила индекс/occlusion.");
            world.doors[0].open=true;world.doors[0].revision++;geometry.Reconcile(world,WorldChangeKind.Doors);Check("open");
            Require(geometry.OcclusionRevision(level)==revision+1,"Открытие не повысило occlusion ровно один раз.");
            world.doors[1].x=-40;world.doors[1].y=-40;world.doors[1].width=4;world.doors[1].height=4;world.doors[1].revision++;
            geometry.Reconcile(world,WorldChangeKind.Doors);Check("moved-bounds");
            revision=geometry.OcclusionRevision(level);world.doors.Reverse();geometry.Reconcile(world,WorldChangeKind.Doors);Check("reordered");
            Require(geometry.OcclusionRevision(level)==revision,"Перестановка дверей изменила фактическую occlusion.");
            world.doors[0].surfaceTexture="door:wood";world.doors[0].revision++;geometry.Reconcile(world,WorldChangeKind.Doors);Check("texture");
            Require(geometry.OcclusionRevision(level)==revision,"Текстура изменила occlusion.");
            world.doors.RemoveAt(0);geometry.Reconcile(world,WorldChangeKind.Doors);Check("removed");
            foreach(var door in world.doors)door.open=true;
            geometry.Reconcile(world,WorldChangeKind.Doors);Check("all-open");
            Require(Index(room).IndexedSurfaceCount==0,"Пустой дверной хвост всё ещё строит авторские buckets.");

            // Explicit tool publication after an authored in-place edit must invalidate the reused base.
            authored[0].x=300;authored[0].y=300;authored[0].width=1;authored[0].height=7;authored[0].slopeDirection=1;
            RoomSurfaces.Prepare(room);var fullPublication=Index(room);
            Require(fullPublication.ReusedSurfaceCount==0,"Явный Prepare тайно переиспользовал прежний индекс.");
            Compare(new Rect(300,300,2,8),Fresh(),null);
            world.doors[0].open=false;world.doors[0].revision++;geometry.Reconcile(world,WorldChangeKind.Doors);Check("explicit-authored-edit");
            Require(Index(room).MaximumSlopeGradient==7 && RoomSurfaces.MaximumSlopeGradient(room)==7,"После явной публикации остался прежний градиент основы.");
            var invalid=Layout(new[]{new RoomSurface {x=float.NaN,width=1,height=1}});bool rejected=false;
            try{RoomSurfaces.Prepare(invalid);}catch(InvalidOperationException){rejected=true;}
            Require(rejected,"Полный Prepare перестал проверять некорректные авторские данные.");
            Debug.Log("Дверной индекс: PASS — 7900 авторских поверхностей переиспользуются, перестраивается только блокирующий хвост; exact full-index oracle, порядок/nested/dynamic/body/excluded, in-place edit с явным Prepare и occlusion revisions.");

            RoomLayout Fresh()
            {
                var value=Layout(DoorGeometry.Compose(authored,world.doors,level));
                value.dynamicSurfaces=room.dynamicSurfaces;value.bodySurfaces=room.bodySurfaces;RoomSurfaces.Prepare(value);return value;
            }
            void Check(string label)
            {
                var index=Index(room);int doors=world.doors.Count(d=>d.Blocks);
                Require(index.ReusedSurfaceCount==authoredCount && index.IndexedSurfaceCount==doors,label+": индекс повторно построил авторские buckets.");
                var reference=Fresh();
                Require(RoomSurfaces.MaximumSlopeGradient(room)==RoomSurfaces.MaximumSlopeGradient(reference),label+": gradient отличается от полной сборки.");
                var random=new System.Random(104);
                foreach(var bounds in new[]{new Rect(-40,-40,4,4),new Rect(-2,2,2,.2f),new Rect(0,0,0,0),new Rect(-500,-500,1000,1000)})Compare(bounds,reference,null);
                for(int i=0;i<120;i++)Compare(new Rect((float)random.NextDouble()*420-210,(float)random.NextDouble()*340-170,
                    (float)random.NextDouble()*10,(float)random.NextDouble()*10),reference,i%3==0?authored[i]:null);
                Compare(new Rect(-2,2,2,.2f),reference,room.dynamicSurfaces.Pose(0).Current);
                var closed=room.platforms.FirstOrDefault(s=>s.sourceDoorId!=null);
                if(closed!=null)Compare(new Rect(closed.x-1,closed.y-1,closed.width+2,closed.height+2),reference,closed);
                var outer=new Rect(-45,-45,70,55);var first=RoomSurfaces.Near(room,outer).Select(Shape).ToArray();int visited=0;
                foreach(var surface in RoomSurfaces.Near(room,outer))
                {Compare(new Rect(surface.x,surface.y,.1f,.1f),reference,null);Require(Shape(surface)==first[visited++],label+": вложенная выборка изменила порядок.");}
                Require(visited==first.Length,label+": вложенная выборка потеряла поверхности.");
                Require(RoomSurfaces.All(room).Select(Shape).SequenceEqual(RoomSurfaces.All(reference).Select(Shape)),label+": All отличается.");
            }
            void Compare(Rect bounds,RoomLayout reference,RoomSurface excluded)
            {
                var other=excluded?.sourceDoorId==null?excluded:reference.platforms.Single(s=>s.sourceDoorId==excluded.sourceDoorId);
                Require(RoomSurfaces.Near(room,bounds,excluded).Select(Shape).SequenceEqual(RoomSurfaces.Near(reference,bounds,other).Select(Shape)),"Near отличается от полной сборки.");
                Require(RoomSurfaces.NearForActors(room,bounds,excluded).Select(Shape).SequenceEqual(RoomSurfaces.NearForActors(reference,bounds,other).Select(Shape)),"NearForActors отличается от полной сборки.");
                Require(RoomSurfaces.NearStatic(room,bounds).Select(Shape).SequenceEqual(RoomSurfaces.NearStatic(reference,bounds).Select(Shape)),"NearStatic отличается от полной сборки.");
            }
        }
        private static RoomSurfaceIndex Index(RoomLayout room)=>(RoomSurfaceIndex)IndexField.GetValue(room);
        private static RoomLayout Layout(RoomSurface[] surfaces)=>new() {id="door-index-fixture",left=-500,right=500,bottom=-500,top=500,
            platforms=surfaces,ladders=Array.Empty<RoomLadder>(),artwork=Array.Empty<RoomArtwork>()};
        private static (float,float,float,float,bool,int,string,bool,string) Shape(RoomSurface s)
            =>(s.x,s.y,s.width,s.height,s.oneWay,s.slopeDirection,s.texture,s.shotsPassThrough,s.sourceDoorId);
        private static void Benchmark(RoomLayout composed,RoomLayout full)
        {
            // Same warmed query sequence and candidate checksum; timing is observational, not a PASS threshold.
            var door=composed.platforms.First(s=>s.sourceDoorId!=null);
            var requests=new[]{new Rect(-200,-160,2,.2f),new Rect(270,270,.2f,.2f),new Rect(door.x-.1f,door.y-.1f,door.width+.2f,door.height+.2f),
                new Rect(-4,-4,8,8),new Rect(-32,-32,27.9f,27.9f)};
            const int rounds=4,queries=25000;
            var combinedMs=new double[rounds];var fullMs=new double[rounds];long combinedBytes=0,fullBytes=0;
            long beforeProbe=GC.GetAllocatedBytesForCurrentThread();var allocationProbe=new byte[4096];
            bool allocationCounterReliable=GC.GetAllocatedBytesForCurrentThread()-beforeProbe>=4096;
            GC.KeepAlive(allocationProbe);
            Query(composed,requests,1000);Query(full,requests,1000);
            long checksum=0;
            for(int i=0;i<rounds;i++)
            {
                long a,b;long bytes;
                if(i%2==0)
                {a=Measure(composed,out combinedMs[i],out bytes);combinedBytes+=bytes;b=Measure(full,out fullMs[i],out bytes);fullBytes+=bytes;}
                else
                {b=Measure(full,out fullMs[i],out bytes);fullBytes+=bytes;a=Measure(composed,out combinedMs[i],out bytes);combinedBytes+=bytes;}
                Require(a==b,"Прогретая выборка составного и полного индекса вернула разные кандидаты/порядок.");checksum=a;
            }
            Debug.Log($"Дверной индекс, hot-query benchmark: {rounds*queries} запросов на вариант, чередование порядка, door tail={Index(composed).IndexedSurfaceCount}; composed={combinedMs.Sum():F3}мс, full={fullMs.Sum():F3}мс, checksum={checksum}; allocation counter reliable={allocationCounterReliable}, composed bytes={(allocationCounterReliable?combinedBytes:-1)}, full bytes={(allocationCounterReliable?fullBytes:-1)}. Значение -1 означает недоступный счётчик Mono, не отсутствие аллокаций. Это CPU wall-time harness, не FPS Player.");
            long Measure(RoomLayout value,out double milliseconds,out long bytes)
            {
                long allocatedBefore=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                long result=Query(value,requests,queries);
                milliseconds=(Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency;
                bytes=GC.GetAllocatedBytesForCurrentThread()-allocatedBefore;return result;
            }
        }
        private static long Query(RoomLayout room,Rect[] requests,int count)
        {
            long checksum=0;
            for(int i=0;i<count;i++)
            foreach(var surface in RoomSurfaces.NearForActors(room,requests[i%requests.Length]))
                checksum=unchecked(checksum*31+BitConverter.SingleToInt32Bits(surface.x)+BitConverter.SingleToInt32Bits(surface.y)*17L+
                    BitConverter.SingleToInt32Bits(surface.width)*7L+BitConverter.SingleToInt32Bits(surface.height)+(surface.sourceDoorId==null?0:1));
            return checksum;
        }
        private static void Require(bool valid,string reason){if(!valid)throw new InvalidOperationException("Дверной индекс: "+reason);}
    }
}
