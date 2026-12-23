using System;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Domain
{
    // Ordinary solid cells keep their merged surfaces and original material until first damage.
    public sealed class TerrainDurability
    {
        readonly FactoryGrid grid;
        readonly RoomDefinitionCatalog catalog;
        public float Cell=>(float)grid.Level.Cell;
        public TerrainDurability(FactoryGrid grid,RoomDefinitionCatalog catalog)
        {this.grid=grid;this.catalog=catalog;}

        public static string Key(string level,int x,int y)=>FormattableString.Invariant($"{level}:wall-block:cell-{x}-{y}");
        public static bool Position(WallBlockState block,out Vector2Int point)
        {
            point=default;
            string prefix=block.level+":wall-block:cell-";
            if(!block.id.StartsWith(prefix,StringComparison.Ordinal))return false;
            var parts=block.id.Substring(prefix.Length).Split('-');
            if(parts.Length!=2 || !int.TryParse(parts[0],out int x) || !int.TryParse(parts[1],out int y) ||
                x<0 || y<0 || Key(block.level,x,y)!=block.id)
                throw new InvalidOperationException("Неверная клетка стены "+block.id);
            point=new Vector2Int(x,y);
            return true;
        }

        public Rect Bounds(Vector2Int p)
        {
            var file=grid.Level;
            char height=file.Layers.TryGetValue(RoomLayers.Height,out var rows)?rows[file.Height-1-p.y][p.x]:RoomFile.Empty;
            return new Rect(p.x*Cell,p.y*Cell,Cell,Cell*(height==RoomFile.Empty?1:(4-(height-'0'))*.25f));
        }

        public RoomDefinition Material(int x,int y)
        {
            var file=grid.Level;
            int row=file.Height-1-y;
            if(x<0 || x>=file.Width || row<0 || row>=file.Height || grid.Border[x,row])return null;
            char key=file.Layers[RoomLayers.Solid][row][x];
            if(key==RoomFile.Empty)return null;
            var material=catalog.Require(file.Palettes[RoomLayers.Solid][key],file.Template);
            return material.Indestructible || material.Hp<=0?null:material;
        }

        public static string Target(RoomLayout room,RoomSurface surface,Vector2 point)
        {
            if(surface.sourceWallBlockId!=null)return surface.sourceWallBlockId;
            var terrain=room.terrain;
            if(terrain==null || surface.oneWay || surface.slopeDirection!=0 || surface.sourceDoorId!=null)return null;
            float cell=terrain.Cell;
            int x=Mathf.FloorToInt(Mathf.Clamp(point.x,surface.x+.001f,surface.x+surface.width-.001f)/cell);
            int y=Mathf.RoundToInt(surface.y/cell);
            return surface.texture!=null && terrain.Material(x,y)?.Id==surface.texture?Key(room.id,x,y):null;
        }

        public static bool Damage(WorldState world,RoomLayout room,string id,string attack,float damage,bool unarmoredOnly=false)
        {
            if(id==null || damage<=0 || !float.IsFinite(damage))return false;
            var block=world.wallBlocks.Find(b=>b.id==id && b.level==room.id);
            bool fresh=block==null;
            if(fresh)
            {
                block=new WallBlockState {id=id,level=room.id};
                if(room.terrain==null || !Position(block,out var p))return false;
                var material=room.terrain.Material(p.x,p.y);
                if(material==null)return false;
                block.health=block.maxHealth=material.Hp;
                block.damageThreshold=material.Threshold;
            }
            if(unarmoredOnly && block.damageThreshold>0)return false;
            if(block.ApplyContact(attack,damage) is not (WallBlockDamageResult.Damaged or WallBlockDamageResult.Destroyed))return false;
            if(fresh)world.wallBlocks.Add(block);
            WorldChanges.Mark(world,block);
            return true;
        }
    }
}
