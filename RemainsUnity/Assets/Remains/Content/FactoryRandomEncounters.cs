using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Remains.Domain;
using Remains.RoomFormat;

namespace Remains.Content
{
    // Random enemies of every room of a generated factory (RandomEncounterRules): the "up" points of the templates
    // (enl1/enl2/enf1/enc1/lov) get the original counts and kinds per room. The whole plan is decided first and stays
    // the same whatever this build can place, so a creature connected later appears exactly where the plan put it.
    // Deterministic: the layout seed, the factory index and the room cell choose; the session RNG is not used.
    public static class FactoryRandomEncounters
    {
        public const string Version="factory-random-units-v1";
        private const string ObjectPrefix="remains:obj:";
        private const int RoomWidth=48,RoomHeight=25;   // original spaceX × spaceY, the passage strips assume them

        public sealed class Encounter
        {
            public FactoryPlacedObject Point;
            public string Unit;            // original unit ID (randomUnit / createHidden)
            public int Kind;               // RandomEncounterRules kind of the point
            public bool Hidden;            // createHidden on an ordinary point (a buried zombie digs out)
            public int EnemyType;          // the room's tipEnemy
            public double Danger;          // the room's locDifLevel
            // Location.randomCid where this build uses it (the mine a "mine" unit becomes); drawn from its own stream
            // per point, so it never shifts the room's plan. Null where the variant is not chosen yet.
            public string Variant;
            public string LocalId=>$"{Point.Room.Cell.X},{Point.Room.Cell.Y}:{Point.Source.Id}";
        }
        public sealed class RoomPlan
        {
            public FactoryRoomPlacement Room;
            public int EnemyType,Hidden;
            public double Danger;
            public int[] Counts,Points;
        }

        public static List<Encounter> Plan(FactoryLevelRoot root,List<RoomPlan> rooms=null,WorldFactory saved=null)
        {
            if(root==null || root.Prepared==null) throw new InvalidOperationException("Случайные враги завода: нужен подготовленный корень.");
            // All units in peaceful Stable Pi are friendly in Location.createUnit.
            if(WorldFactories.ParentLevel(root.Prepared.Level)=="pi")
            {
                var guards=new List<Encounter>();
                StableResidents.Plan(root,saved,guards);
                return guards;
            }
            var grid=root.Prepared.Grid;var layout=grid.Layout;var definitions=FactoryCatalogAsset.Load().Definitions;
            var points=new Dictionary<FactoryRoomPlacement,List<FactoryPlacedObject>[]>();
            foreach(var placement in root.Objects)
            {
                string type=placement.Source.Type;
                if(!type.StartsWith(ObjectPrefix,StringComparison.Ordinal)) continue;
                int kind=RandomEncounterRules.Kind(type.Substring(ObjectPrefix.Length));
                if(kind==0) continue;
                var attributes=placement.Source.Params;
                bool facing=attributes.Count==1 && attributes.TryGetValue("turn",out var turn) && turn is "-1" or "1";
                // Unit.as reads @turn only. The generator room uses the unused @left instead.
                bool legacyLeft=type=="remains:obj:enl2" && attributes.Count==1 && attributes.TryGetValue("left",out var left) && left=="1";
                if(legacyLeft)UnityEngine.Debug.LogWarning($"Точка {placement.Id} ({type}), left=1 без turn. Как в Unit.as, направление выбирается при создании противника.");
                if(attributes.Count>0 && !facing && !legacyLeft || placement.Source.Items.Count>0 || placement.Source.Links.Count>0 || placement.Source.Extra!=null)
                    throw new InvalidOperationException("Случайные враги завода: точка с параметрами пока не поддержана: "+placement.Id);
                if(!points.TryGetValue(placement.Room,out var byKind)) points.Add(placement.Room,byKind=Enumerable.Range(0,RandomEncounterRules.Kinds).Select(_=>new List<FactoryPlacedObject>()).ToArray());
                byKind[kind].Add(placement);
            }
            var result=new List<Encounter>();
            foreach(var room in grid.Rooms)
            {
                var random=Random(layout,room.Cell);
                double danger=root.Prepared.Difficulty(room.Cell.Floor);
                // On the room's own stream, so the main factory's plan stays what it always was.
                int enemyType=layout.Land is "pi_atk" or "pis" or "thunder"?RandomEncounterRules.EnemyType(11,random.Unit):layout.Land=="encl"?RandomEncounterRules.EnemyType(6,random.Unit):root.Prepared.Profile.EnemyType(random.Unit);
                var (counts,hidden)=RandomEncounterRules.Counts(danger,enemyType,random.Unit);
                var plan=new RoomPlan {Room=room,EnemyType=enemyType,Hidden=hidden,Danger=danger,Counts=counts,Points=new int[RandomEncounterRules.Kinds]};
                rooms?.Add(plan);
                if(!points.TryGetValue(room,out var byKind)) continue;
                if(room.Template.Width!=RoomWidth || room.Template.Height!=RoomHeight)
                    throw new InvalidOperationException($"Случайные враги завода: комната {room.Template.Template} {room.Template.Width}×{room.Template.Height}, ожидалась {RoomWidth}×{RoomHeight}.");
                var blocked=BlockedObjectCells(grid,room);
                // Points are taken in a fixed order (template object order), so the plan does not depend on enumeration.
                var free=byKind.Select(list=>list.Where(p=>!blocked.Contains(FlashCell(room,p,definitions))).OrderBy(p=>p.Index).ToList()).ToArray();
                for(int kind=1;kind<RandomEncounterRules.Kinds;kind++)
                {
                    plan.Points[kind]=free[kind].Count;
                    for(int n=0;n<counts[kind] && free[kind].Count>0;n++)
                    {
                        int pick=random.Range(free[kind].Count);var point=free[kind][pick];free[kind].RemoveAt(pick);
                        string unit=RandomEncounterRules.Unit(kind,enemyType,danger,(room.Cell.X+room.Cell.Y)%2,random.Unit);
                        if(unit.Length>0 && kind==RandomEncounterRules.Crawling) unit=root.Prepared.Profile.Crawler(unit,enemyType,(room.Cell.X+room.Cell.Y)%2,random.Unit);
                        // Draw the regular roll first so later markers retain their previous stream.
                        if(layout.WaterEncounters && kind is RandomEncounterRules.Crawling or RandomEncounterRules.Flying or RandomEncounterRules.Ceiling)
                        {
                            var (x,row)=FlashCell(room,point,definitions);
                            if(grid.Level.Layers[RoomLayers.Water][room.Row+row][room.Column+x]=='~')unit="fish";
                        }
                        if(unit.Length>0) result.Add(new Encounter {Point=point,Unit=unit,Kind=kind,EnemyType=enemyType,Danger=danger});
                    }
                }
                for(int n=0;n<hidden && free[RandomEncounterRules.Ordinary].Count>0;n++)
                {
                    var list=free[RandomEncounterRules.Ordinary];
                    int pick=random.Range(list.Count);var point=list[pick];list.RemoveAt(pick);
                    string unit=RandomEncounterRules.Hidden(enemyType);
                    if(unit.Length>0) result.Add(new Encounter {Point=point,Unit=unit,Kind=RandomEncounterRules.Ordinary,Hidden=true,EnemyType=enemyType,Danger=danger});
                }
            }
            foreach(var encounter in result)
                if(encounter.Unit=="mine") encounter.Variant=RandomEncounterRules.MineVariant(encounter.Danger,Random(layout,"cid|"+encounter.LocalId).Unit);
                else if(encounter.Unit=="fish") encounter.Variant=layout.Land=="canter"?"fish3":"fish"+(1+Random(layout,"cid|"+encounter.LocalId).Range(2));
                else if(encounter.Unit=="roller") encounter.Variant=layout.Land=="encl"?"roller2":"roller";
                else if(encounter.Unit=="dron") encounter.Variant=RandomEncounterRules.DroneVariant(encounter.EnemyType,Random(layout,"cid|"+encounter.LocalId).Unit);
            return result;
        }

        // A placement's own stream for its variant choice (randomCid, getXmlWeapon): stable per layout and point, apart
        // from the rooms' plans.
        public static Func<double> VariantRandom(FactoryLevelRoot root,string localId)=>VariantRandom(root.Prepared.Grid.Layout,localId);
        public static Func<double> VariantRandom(FactoryLayout layout,string localId)=>Random(layout,"variant|"+localId).Unit;
        internal static LayoutRandom Random(FactoryLayout layout,FactoryCell cell)=>
            Random(layout,cell.X.ToString(CultureInfo.InvariantCulture)+","+cell.Y.ToString(CultureInfo.InvariantCulture));
        private static LayoutRandom Random(FactoryLayout layout,string scope)
        {
            ulong hash=14695981039346656037UL;
            if(layout.Cells.Count==1 && layout.Cells[0].Entrance is { } parent)
                scope=FormattableString.Invariant($"back:{parent.X},{parent.Y}|{scope}");
            string key=Version+"|"+layout.Seed.ToString(CultureInfo.InvariantCulture)+"|"+layout.Index.ToString(CultureInfo.InvariantCulture)+"|"+scope;
            foreach(byte value in Encoding.UTF8.GetBytes(key)) hash=unchecked((hash^value)*1099511628211UL);
            return new LayoutRandom(hash);
        }

        // A point's cell in the original room coordinates of this placement (x in world orientation, row from the top).
        internal static (int x,int row) FlashCell(FactoryRoomPlacement room,FactoryPlacedObject point,RoomDefinitionCatalog definitions)
        {
            var definition=definitions.Require(point.Source.Type,"случайные враги завода");
            return (RoomSpriteLayout.ObjectCellX(room.Template,point.Source,definition,room.Cell.Mirror),room.Template.Height-1-point.Source.Y);
        }

        // Location.setDoor/setNoObj: strips where placement is blocked in front of passages.
        // Seams are in world orientation, as the points' x.
        internal static HashSet<(int,int)> BlockedObjectCells(FactoryGrid grid,FactoryRoomPlacement room)
        {
            var blocked=new HashSet<(int,int)>();
            int cx=room.Cell.X,cy=room.Cell.Y;
            foreach(var passage in grid.Passages)
            {
                var seam=passage.Seam;bool wide=seam.Width>2;
                if(!seam.Down)
                {
                    int q=seam.Slot*4+3;
                    if(seam.X==cx && seam.Y==cy) {Strip(RoomWidth-6,RoomWidth-1,q);Strip(RoomWidth-6,RoomWidth-1,q-1);}
                    else if(seam.X+1==cx && seam.Y==cy) {Strip(0,5,q);Strip(0,5,q-1);}
                }
                else
                {
                    int q=(seam.Slot-6)*9+4;
                    var columns=wide?new[]{q,q+1,q+2,q+3}:new[]{q+1,q+2};
                    if(seam.X==cx && seam.Y==cy) foreach(int x in columns) Column(x,RoomHeight-3,RoomHeight-1);
                    else if(seam.X==cx && seam.Y+1==cy) foreach(int x in columns) Column(x,0,2);
                }
            }
            return blocked;
            void Strip(int x0,int x1,int row) {for(int x=x0;x<=x1;x++) blocked.Add((x,row));}
            void Column(int x,int row0,int row1) {for(int row=row0;row<=row1;row++) blocked.Add((x,row));}
        }
    }
}
