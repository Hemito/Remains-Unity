using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // Explicit loading operation. The complete grid remains available to physics, view and objects.
    public sealed class PreparedFactory
    {
        public string Level {get;}
        public FactoryGrid Grid {get;}
        public RoomLayout Physics {get;}
        public FactoryProfile Profile {get;}
        public FactoryInteriors Interiors {get;}
        public RoomTrial Trial {get;}
        internal TrialTerrain Terrain {get;}
        public FactoryCatalogAsset Templates {get;}
        internal PreparedFactory(string level,FactoryGrid grid,RoomLayout physics,FactoryProfile profile,
            FactoryInteriors interiors,RoomTrial trial,FactoryCatalogAsset templates,TrialTerrain terrain=null)
        {
            Interiors=interiors;Level=level;Grid=grid;Physics=physics;Profile=profile;Trial=trial;Templates=templates;Terrain=terrain;
        }
    }
    public static class FactoryPreparation
    {
        public static WorldFactory Create(WorldState world,FactoryCatalogAsset catalog,int index)
        {
            if(world==null || catalog==null) throw new ArgumentNullException(world==null?nameof(world):nameof(catalog));
            if(catalog.Land!="plant")throw new ArgumentException("Ожидался каталог завода, получен "+catalog.Land);
            if(WorldFactories.Find(world,WorldFactories.Level(index))!=null)
                throw new InvalidOperationException($"Мир {world.worldId}: завод {index} уже создан; повторная генерация запрещена.");
            var (width,depth)=WorldFactories.Dimensions(catalog.Land);
            var layout=FactoryLayoutGenerator.Generate(new List<RoomFile>(catalog.Templates.Values),"plant",WorldFactories.Seed(world),index,width,depth);
            RoomTrialCatalog.Load().Prepare(layout);
            var profile=FactoryProfileCatalog.Load().For(WorldFactories.Seed(world),index);
            return WorldFactories.Add(world,layout,FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint,index==0?null:profile.id);
        }
        public static bool OpenDebugRegions(WorldState world)
        {
            int before=world.factories.Count,rooms=world.rooms.Count;
            try
            {
                foreach(string land in new[]{WorldFactories.Sewer,WorldFactories.Stable})
                    if(WorldFactories.RequiresCreation(world,land))CreateRegion(world,land);
                return world.factories.Count!=before;
            }
            catch
            {
                // WorldFactories.Add only appends bindings and layouts. Publish both regions together.
                world.factories.RemoveRange(before,world.factories.Count-before);
                world.rooms.RemoveRange(rooms,world.rooms.Count-rooms);
                throw;
            }
        }

        public static WorldFactory CreateRegion(WorldState world,string land)
        {
            if(!WorldFactories.IsRegion(land))throw new ArgumentException("Недоступная земля "+land);
            if(!WorldFactories.RequiresCreation(world,land))
                throw new InvalidOperationException($"Повторная генерация {land} в мире {world.worldId} запрещена.");
            var catalog=FactoryCatalogAsset.ForLand(land);
            var (width,depth)=WorldFactories.Dimensions(land);
            var layout=FactoryLayoutGenerator.Generate(new List<RoomFile>(catalog.Templates.Values),land,WorldFactories.Seed(world),0,width,depth);
            RoomTrialCatalog.Load().Prepare(layout);
            return WorldFactories.Add(world,layout,FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint);
        }

        public static PreparedFactory Prepare(WorldState world,FactoryCatalogAsset catalog,string level)
        {
            if(catalog==null) throw new ArgumentNullException(nameof(catalog));
            string parent=WorldFactories.ParentLevel(level);
            if(catalog.Land!=WorldFactories.Land(parent))
                throw new InvalidOperationException($"Каталог {catalog.Land} не соответствует уровню {parent}.");
            var layout=WorldFactories.Require(world,parent,FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint);
            if(layout.Land!=catalog.Land) throw new InvalidOperationException($"Мир {world.worldId}, завод {level}: земля {layout.Land} не поддерживается каталогом завода.");
            RoomTrialCatalog.Load().Prepare(layout);
            var interiors=new FactoryInteriors(parent,layout,catalog.Templates);
            RoomTrial trial=null;
            if(level.StartsWith(parent+":trial:",StringComparison.Ordinal))
            {
                var rules=RoomTrialCatalog.Load();
                var entrance=rules.Entrance(layout,parent,level);
                trial=rules.Require(entrance.TrialId);
                layout=FactoryInterior.SingleRoom(layout,entrance,trial.template,false);
                catalog=FactoryCatalogAsset.ForLand("prob");
            }
            else if(WorldFactories.IsExitRoom(level))
            {
                var cell=layout.Cells.Find(c=>WorldFactories.ExitRoom(parent,layout,c)==level)??
                    throw new InvalidOperationException("Нет выхода в сохранённой раскладке "+level);
                layout=FactoryInterior.SingleRoom(layout,cell,RoomTrialCatalog.Load().ExitTemplate(layout.Land),false);
                catalog=FactoryCatalogAsset.ForLand("prob");
            }
            else if(level!=parent)
            {
                if(!interiors.TryRoom(level,out var interior))
                    throw new InvalidOperationException($"Мир {world.worldId}: нет внутренней комнаты {level} в сохранённой раскладке.");
                layout=interior.Layout(layout);
            }
            foreach(var cell in layout.Cells)
            {
                catalog.Prefab(cell.Template,cell.Mirror);
                if(cell.Role!=FactoryCellRole.None && catalog.Templates[cell.Template].Objects.FindAll(obj=>obj.Id==cell.RolePoint && obj.Type=="remains:obj:player").Count!=1)
                    throw new InvalidOperationException($"Мир {world.worldId}, завод {level}, клетка {cell.X},{cell.Y}, роль {cell.Role}: исходный маркер {cell.RolePoint} отсутствует или неоднозначен в {cell.Template}.");
            }
            var grid=FactoryGridBuilder.Build(layout,catalog.Templates,catalog.Definitions,
                FactoryGridBuilder.BorderSolid(catalog.Lands,layout.Land,catalog.Definitions),true);
            foreach(string issue in layout.Issues) Debug.LogWarning($"Мир {world.worldId}, завод {level}, раскладка: {issue}",catalog);
            foreach(string issue in grid.Issues) Debug.LogWarning($"Мир {world.worldId}, завод {level}, сетка: {issue}",catalog);
            var terrain=TrialTerrain.Prepare(grid,trial,catalog.Definitions,level);
            var physics=RoomTemplateLayout.Create(grid.Level,catalog.Definitions);
            if(terrain!=null)
            {
                physics.wallBlocks=terrain.Blocks;
                physics.wallBlockContentVersion=2;
            }
            physics.terrain=new TerrainDurability(grid,catalog.Definitions);
            physics.id=level;
            physics.radiationAt=RoomRadiation.Prepare(grid,catalog.Lands);
            physics.templateOptionAt=(position,option)=>HasTemplateOptionAt(grid,position,option);
            return new PreparedFactory(level,grid,physics,FactoryProfileCatalog.Load().Saved(WorldFactories.Find(world,parent)),interiors,trial,catalog,terrain);
        }

        public static bool HasTemplateOptionAt(FactoryGrid grid,Vector2 position,string option)
        {
            double cell=grid.Level.Cell;
            int column=(int)Math.Floor(position.x/cell);
            int row=grid.Level.Height-1-(int)Math.Floor(position.y/cell);
            return column>=0 && column<grid.Level.Width && row>=0 && row<grid.Level.Height &&
                grid.Owner(column,row).Template.Options.ContainsKey(option);
        }
    }
}
