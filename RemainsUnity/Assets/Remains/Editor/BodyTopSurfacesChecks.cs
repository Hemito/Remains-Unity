using System;
using Remains.Domain;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // BodyTopSurfaces: an actor lands on a box from above and stands on it, walks past it from the side, can drop
    // through it; a held box is not a support; other geometry queries do not see body tops.
    //   batch -executeMethod Remains.Editor.BodyTopSurfacesChecks.RunBatch
    public static class BodyTopSurfacesChecks
    {
        public static void RunBatch()
        {
            try {Run();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }

        public static void Run()
        {
            var room=new RoomLayout {id="check:body-tops",left=0,right=10,bottom=0,top=10,
                platforms=new[]{new RoomSurface {x=0,y=-1,width=10,height=1}}};
            RoomSurfaces.Prepare(room);
            var world=new WorldState();
            var box=new PropState {id="check:box",level=room.id,x=5,y=0,width=1,height=1,hasPhysicalBody=true};
            world.props.Add(box);
            var hull=new MovementHull {width=.6f,height=1.8f};
            BodyTopSurfaces.Update(room,world,room.id);

            float top=box.y-box.anchorHeight+box.height;   // the body top, as PropSupport stacks bodies
            var landed=ActorTerrainMotion.Move(room,hull,new Vector2(5,3),new Vector2(0,-5),false);
            Require(top>0 && Mathf.Abs(landed.y-top)<.001f,$"Падение не остановилось на ящике: y={landed.y}, верх ящика {top}.");
            Require(ActorTerrainMotion.Supported(room,hull,landed),"Стоящий на ящике не считается опорой.");
            Require(ActorTerrainMotion.CanDrop(room,hull,landed),"С ящика нельзя спрыгнуть вниз.");

            var walked=ActorTerrainMotion.Move(room,hull,new Vector2(2,0),new Vector2(6,0),false);
            Require(Mathf.Abs(walked.x-8)<.001f,$"Ящик преградил путь сбоку: x={walked.x}.");
            Require(ActorTerrainMotion.IsClear(room,hull,new Vector2(5,0)),"Ящик сделал место у пола занятым.");

            int general=0;foreach(var _ in RoomSurfaces.Near(room,new Rect(4,.2f,2,2))) general++;   // above the floor, around the box top
            Require(general==0,"Верх ящика виден общим запросам геометрии (выстрелы, NPC).");

            // A grenade falling onto the box passes its top: body tops are actor supports only (TD-16).
            Remains.Content.WeaponCatalog.Load();
            var grenade=new GrenadeState {id="check:grenade",level=room.id,x=5,y=3,vx=0,vy=0,remaining=1.5f};
            GrenadeRules.Step(grenade,room,1.2f);
            Require(grenade.y<top-.2f,$"Граната легла на верх ящика: y={grenade.y}, верх ящика {top}.");

            box.held=true;BodyTopSurfaces.Update(room,world,room.id);
            var fell=ActorTerrainMotion.Move(room,hull,new Vector2(5,3),new Vector2(0,-5),false);
            Require(Mathf.Abs(fell.y)<.001f,$"Удерживаемый ящик остался опорой: y={fell.y}.");
            CheckCrowd();
            Debug.Log("Опоры на телах: PASS — приземление и опора на ящике, проход сбоку, спрыгивание, удерживаемый ящик не опора, граната пролетает верх, общие запросы не видят.");
        }

        private static void CheckCrowd()
        {
            var room=new RoomLayout {id="crowd",platforms=Array.Empty<RoomSurface>()};
            var reference=new RoomLayout {id=room.id,platforms=Array.Empty<RoomSurface>()};
            RoomSurfaces.Prepare(room);RoomSurfaces.Prepare(reference);
            var world=new WorldState();
            for(int i=0;i<4096;i++)
                world.props.Add(new PropState {id="p"+i,level=i<1024?room.id:"sleep",x=i%32-16,y=i/32-16,
                    width=i%17==0?10:1,height=1,hasPhysicalBody=true});
            var box=new ContainerState {id="box",level=room.id,x=-1,y=0,width=2,height=1,hasPhysicalBody=true};
            world.containers.Add(box);
            var sources=new BodyTopSources();
            sources.Reconcile(world,WorldChangeKind.All,null);
            int windows=0;
            void Compare()
            {
                sources.Update(room,room.id);
                BodyTopSurfaces.Update(reference,world,room.id);
                reference.bodySurfaces=new System.Collections.Generic.List<RoomSurface>(reference.bodySurfaces);
                Require(room.bodySurfaces.Count==reference.bodySurfaces.Count,"Расхождение количества опор");
                for(int x=-16;x<=16;x+=2)for(int y=-16;y<=16;y+=2)
                {
                    var bounds=new Rect(x,y,2,2);
                    var slow=RoomSurfaces.NearForActors(reference,bounds).GetEnumerator();
                    foreach(var actual in RoomSurfaces.NearForActors(room,bounds))
                        Require(slow.MoveNext() && actual.x==slow.Current.x && actual.y==slow.Current.y &&
                            actual.width==slow.Current.width,"Лишняя опора или нарушен порядок у "+bounds);
                    Require(!slow.MoveNext(),"Опора потеряна у "+bounds);
                    windows++;
                }
            }
            Compare();
            box.x=9;world.props[0].held=true;world.props[17].x=-7;Compare();
            world.props[0].held=false;
            world.containers[0]=new ContainerState {id=box.id,level=room.id,x=8,y=5,width=3,height=1,hasPhysicalBody=true};
            sources.Reconcile(world,WorldChangeKind.Containers,new[]{"containers:box"});Compare();
            world.containers[0].level="sleep";
            sources.Reconcile(world,WorldChangeKind.Containers,new[]{"containers:box"});Compare();
            world.props.Clear();sources.Reconcile(world,WorldChangeKind.Props,null);Compare();
            Require(room.bodySurfaces.Count==0,"Пустой уровень сохранил опоры");
            Debug.Log($"Body top index PASS windows={windows}");
        }

        private static void Require(bool condition,string message) {if(!condition) throw new InvalidOperationException(message);}
    }
}
