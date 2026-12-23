using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // Extract the scripted cells before static geometry, lighting and terrain are baked.
    internal sealed class TrialTerrain
    {
        readonly Dictionary<string,float> damage=new(StringComparer.Ordinal);
        readonly Dictionary<string,float> closing=new(StringComparer.Ordinal);

        internal Action Collapse(WorldState world,string level)
        {
            var blocks=world.wallBlocks.Where(b=>b.level==level && closing.ContainsKey(b.id)).ToArray();
            if(blocks.Length==0 || blocks.Length!=closing.Count)
                throw new FormatException($"Стена призрака {level}: {blocks.Length}/{closing.Count} клеток.");
            return ()=>Apply(world,blocks,closing,"trial-close:"+level);
        }
        readonly Dictionary<string,Dictionary<string,float>> switches=new(StringComparer.Ordinal);
        readonly Dictionary<string,Rect> triggers=new(StringComparer.Ordinal);
        public bool IsSwitch(string sourceId)=>switches.ContainsKey(sourceId) && !triggers.ContainsKey(sourceId);
        readonly Dictionary<string,Vector2Int> terrainCells=new(StringComparer.Ordinal);
        public bool TryCell(string localId,out Vector2Int cell)=>terrainCells.TryGetValue(localId,out cell);
        public string[] OriginalSolids {get;private set;}
        public RoomWallBlock[] Blocks {get;private set;}

        public static TrialTerrain Prepare(FactoryGrid grid,RoomTrial trial,RoomDefinitionCatalog definitions,string level)
        {
            var result=new TrialTerrain();
            var file=grid.Level;
            var solids=file.Layers[RoomLayers.Solid];
            result.OriginalSolids=(string[])solids.Clone();
            var palette=file.Palettes[RoomLayers.Solid];
            var blocks=new List<RoomWallBlock>();
            float cell=(float)file.Cell;
            var breach=level==WorkshopSignals.Rear?WorkshopSignals.DroneWall(grid):default;
            foreach(var room in grid.Rooms)
            foreach(var area in room.Template.Objects.Where(o=>o.Type=="remains:obj:area" && o.Params.ContainsKey("tilehp")))
            {
                if(!int.TryParse(area.Params["tilehp"],NumberStyles.None,CultureInfo.InvariantCulture,out int hp) || hp<=0)
                    throw new FormatException($"Уровень {level}: неверная прочность области {room.Template.Template}/{area.Id}.");
                var collapse=trial?.commands.SingleOrDefault(c=>c.@event=="close" && c.action=="dam" && c.target==area.Id);
                if(area==breach.wall)
                {
                    if(breach.damage!=hp)throw new FormatException($"Цех {level}/{area.Id}: урон {breach.damage}, прочность {hp}.");
                    var cells=new Dictionary<string,float>(StringComparer.Ordinal);
                    Extract(room,area,hp,breach.damage,cells);
                    if(cells.Count==0)throw new FormatException($"Цех {level}/{area.Id}: нет блоков стены.");
                    result.switches.Add(breach.sensor.Id,cells);
                    Trigger(room,breach.sensor);
                }
                else if(collapse==null)Extract(room,area,hp,0);
                else
                {
                    if(!int.TryParse(collapse.value,NumberStyles.None,CultureInfo.InvariantCulture,out int amount) || amount!=hp)
                        throw new FormatException("Неверный урон по преграде "+area.Id);
                    Extract(room,area,hp,amount,result.closing);
                }
            }
            if(trial==null) return Finish();
            var placement=grid.Rooms.Single();
            foreach(var command in trial.commands.Where(c=>c.@event=="alarm"))
            {
                if(command.action!="dam" || !int.TryParse(command.value,NumberStyles.None,CultureInfo.InvariantCulture,out int amount) || amount<=0)
                    throw new FormatException($"Испытание {level}: неверная команда {command.action}/{command.value}.");
                var area=placement.Template.Objects.Single(o=>o.Id==command.target && o.Type=="remains:obj:area");
                Extract(placement,area,null,amount,result.damage);
            }
            foreach(var source in placement.Template.Objects)
            foreach(var link in source.Links)
            {
                if(!link.TryGetValue("act",out string action) || action!="dam")continue;
                if(!link.TryGetValue("targ",out string target) || !link.TryGetValue("val",out string value) ||
                    !int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out int amount) || amount<=0)
                    throw new FormatException($"Испытание {level}: неверная команда разрушения {source.Id}.");
                var area=target=="this"?source:placement.Template.Objects.Single(o=>o.Id==target);
                if(area.Type!="remains:obj:area" || source.Type is not ("remains:obj:area" or "remains:obj:knop4"))
                    throw new FormatException($"Испытание {level}: неизвестная связь {source.Id} → {area.Id}.");
                if(!result.switches.TryGetValue(source.Id,out var cells))
                    result.switches.Add(source.Id,cells=new Dictionary<string,float>(StringComparer.Ordinal));
                Extract(placement,area,null,amount,cells);
                if(source.Type=="remains:obj:area")Trigger(placement,source);
            }
            // Scripted areas take precedence. Ordinary debris has its own durability even without tilehp.
            for(int row=0;row<file.Height;row++)
            for(int x=0;x<file.Width;x++)
            {
                char key=solids[row][x];
                if(key==RoomFile.Empty || grid.Border[x,row] || palette[key]!="remains:solid:F")continue;
                var material=definitions.Require(palette[key],level);
                if(material.Indestructible || material.Hp<=0)
                    throw new FormatException($"Испытание {level}: материал {material.Id} без прочности в {x},{row}.");
                AddBlock(x,file.Height-1-row,material,material.Hp);
            }
            return Finish();

            TrialTerrain Finish()
            {
                if(blocks.Count==0)return null;
                result.Blocks=blocks.ToArray();
                return result;
            }

            RoomWallBlock AddBlock(int x,int y,RoomDefinition material,float health)
            {
                var block=new RoomWallBlock {id=trial==null?FormattableString.Invariant($"area-{x}-{y}"):FormattableString.Invariant($"trial-{x}-{y}"),texture=material.MainTexture,
                    x=x*cell,y=y*cell,width=cell,height=cell,maxHealth=health,damageThreshold=Math.Min(health,material.Threshold)};
                result.terrainCells.Add(block.id,new Vector2Int(x,y));
                blocks.Add(block);
                int row=file.Height-1-y;
                var line=solids[row].ToCharArray();
                line[x]=RoomFile.Empty;
                solids[row]=new string(line);
                return block;
            }

            void Trigger(FactoryRoomPlacement room,RoomObject source)
            {
                var r=WorldCells(room,source);
                result.triggers[source.Id]=new Rect(r.x*cell,r.y*cell,r.width*cell,r.height*cell);
            }

            RectInt WorldCells(FactoryRoomPlacement room,RoomObject area)
            {
                var bounds=FactoryMechanismAdapter.AreaCells(room,area);
                if(bounds.width<=0 || bounds.height<=0 || bounds.xMin<0 || bounds.yMin<0 ||
                    bounds.xMax>room.Template.Width || bounds.yMax>room.Template.Height)
                    throw new FormatException($"Уровень {level}: неверные границы {room.Template.Template}/{area.Id} {bounds}.");
                bounds.x+=room.Column;
                bounds.y+=file.Height-room.Row-room.Template.Height;
                return bounds;
            }

            void Extract(FactoryRoomPlacement room,RoomObject area,int? hp,int amount,Dictionary<string,float> targets=null)
            {
                var bounds=WorldCells(room,area);
                int? threshold=null;
                if(area.Params.TryGetValue("tilethre",out var raw))
                {
                    if(!int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out int value) || value<0 || value>hp)
                        throw new FormatException($"Неверный порог препятствия {area.Id} / {raw}.");
                    threshold=value;
                }
                int count=blocks.Count;
                for(int y=bounds.yMin;y<bounds.yMax;y++)
                for(int x=bounds.xMin;x<bounds.xMax;x++)
                {
                    int row=file.Height-1-y;
                    char key=solids[row][x];
                    if(key==RoomFile.Empty || grid.Border[x,row])continue;
                    var material=definitions.Require(palette[key],area.Id);
                    float health=hp.HasValue?hp.Value:material.Hp;
                    if(health<=0)continue;
                    var block=AddBlock(x,y,material,health);
                    if(threshold.HasValue)block.damageThreshold=threshold.Value;
                    targets?.Add(block.WorldId(level),amount);
                }
                if(count==blocks.Count)
                {
                    string message=$"Уровень {level}: область {room.Template.Template}/{area.Id} {bounds} без разрушаемых клеток.";
                    if(trial!=null)throw new FormatException(message);
                    Debug.LogWarning(message);
                }
            }
        }

        public void BindAreas(WorldState world,string level,TrialControls controls)
        {
            foreach(var trigger in triggers)
            {
                var cells=switches[trigger.Key];
                var blocks=world.wallBlocks.Where(b=>b.level==level && cells.ContainsKey(b.id)).ToArray();
                if(blocks.Length!=cells.Count)throw new InvalidOperationException($"Область {level}/{trigger.Key}: блоков {blocks.Length}/{cells.Count}.");
                if(blocks.All(b=>b.Destroyed))continue;
                controls.OnEntry(level,trigger.Value,()=>Apply(world,blocks,cells,"trial-area:"+trigger.Key));
            }
        }

        public void LinkCells(string id,FactoryPlacedObject area,float cell,int? amount,string level)
        {
            var region=FactoryMechanismAdapter.AreaCells(area.Room,area.Source);
            var cells=new Dictionary<string,float>(StringComparer.Ordinal);
            foreach(var block in Blocks)
            {
                var point=new Vector2Int(Mathf.RoundToInt(block.x/cell),Mathf.RoundToInt(block.y/cell));
                if(region.Contains(point))cells.Add(block.WorldId(level),amount??block.maxHealth);
            }
            if(amount<=0 || cells.Count==0)throw new FormatException($"Кнопка {id}: неверная область {area.Id}.");
            switches.Add(id,cells);
        }

        public void Press(WorldState world,string sourceId)
        {
            Apply(world,world.wallBlocks,switches[sourceId],"trial-button:"+sourceId);
        }

        public void Apply(WorldState world,FactorySignal signal)
        {
            if(damage.Count>0)Apply(world,world.wallBlocks,damage,"trial-alarm:"+signal.id);
        }

        static bool Apply(WorldState world,IEnumerable<WallBlockState> blocks,Dictionary<string,float> targets,string action)
        {
            bool changed=false;
            foreach(var block in blocks)
                if(targets.TryGetValue(block.id,out float amount) &&
                    block.ApplyContact(action,amount) is WallBlockDamageResult.Damaged or WallBlockDamageResult.Destroyed)
                {
                    WorldChanges.Mark(world,block);
                    changed=true;
                }
            return changed;
        }
    }
}
