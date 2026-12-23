using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // Land.createClouds uses original top-down rows. The visible anchor is one source pixel above the cell bottom.
    public sealed class PinkCloudField
    {
        public const string Type="remains:obj:pcloud1";
        public const string Resource="Presentation/PinkCloud";
        readonly FactoryGrid grid;
        readonly Dictionary<FactoryRoomPlacement,List<Vector2>> sources=new();
        readonly List<(FactoryRoomPlacement room,Vector2 local)> generated=new();
        public IReadOnlyList<(FactoryRoomPlacement room,Vector2 local)> Generated=>generated;
        public int Authored {get;private set;}
        PinkCloudField(FactoryGrid grid){this.grid=grid;}

        public static PinkCloudField Prepare(PreparedFactory level,List<FactoryPlacedObject> objects)
        {
            var field=new PinkCloudField(level.Grid);
            var checkpoints=new Dictionary<FactoryRoomPlacement,Vector2>();
            foreach(var point in objects)
            {
                if(point.Source.Type==Type)
                {
                    field.Add(point.Room,point.Position+Vector2.up*.02f);
                    field.Authored++;
                }
                if(point.Room.Cell.Role==FactoryCellRole.Checkpoint && point.Room.Cell.RolePoint==point.Source.Id)
                    checkpoints.Add(point.Room,point.Position);
            }
            if(WorldFactories.IsRegion(level.Level) && WorldFactories.BaseRegion(level.Level)=="canter")
            {
                foreach(var room in level.Grid.Rooms)
                {
                    if(room.Cell.X==0 && room.Cell.Y==0)continue;
                    var random=FactoryRandomEncounters.VariantRandom(level.Grid.Layout,
                        FormattableString.Invariant($"pink|{level.Level}|{room.Cell.X},{room.Cell.Y}"));
                    bool top=room.Cell.Y==0;
                    int count=(int)(random()*(top?2:3));
                    var offset=FactoryLevelRoot.Offset(level,room);
                    float cell=(float)room.Template.Cell;
                    for(int i=0;i<count;i++)
                    {
                        int x=2+(int)(random()*(room.Template.Width-4));
                        int row=2+(int)(random()*(room.Template.Height-4));
                        var position=new Vector2((x+.5f)*cell,(room.Template.Height-row-1)*cell);
                        if(checkpoints.TryGetValue(room,out var checkpoint) &&
                            (offset+position-checkpoint).sqrMagnitude<4*cell*cell)continue;
                        if(top)position.y=(room.Template.Height-10-(int)(random()*15))*cell;
                        position.y+=.02f;
                        field.generated.Add((room,position));
                        field.Add(room,offset+position);
                    }
                }
            }
            return field.sources.Count==0?null:field;
        }

        void Add(FactoryRoomPlacement room,Vector2 anchor)
        {
            if(!sources.TryGetValue(room,out var points))sources.Add(room,points=new List<Vector2>());
            points.Add(anchor+Vector2.up*.01f); // Box.scy=1 pixel
        }

        public void Instantiate(FactoryLevelRoot root)
        {
            if(generated.Count==0)return;
            var prefab=GameAssets.Load<GameObject>(Resource)??throw new InvalidOperationException("Нет префаба Розового Облака "+Resource);
            foreach(var point in generated)
            {
                var image=UnityEngine.Object.Instantiate(prefab,root.RoomInstance(point.room),false);
                image.transform.localPosition=point.local;
            }
        }

        public FactoryRoomPlacement RoomAt(Vector2 feet)=>grid.At(feet.x,feet.y);

        // Obj.ggModum and UnitPlayer.raddamage(radtip=2). Only the current room contributes.
        public static float Strength(float distance)=>25*Mathf.Clamp01(4-distance);
        public float Dose(FactoryRoomPlacement room,Vector2 point)
        {
            if(room==null || !sources.TryGetValue(room,out var points))return 0;
            float total=0;
            foreach(var cloud in points)total+=Strength(Vector2.Distance(point,cloud));
            return total;
        }
    }
}
