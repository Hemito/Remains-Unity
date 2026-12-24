using System;
using System.Linq;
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
        internal int? PiDifficulty {get;}
        internal double Difficulty(int floor,double baseDifficulty=0,double depthDifficulty=.5)=>
            PiDifficulty??FactoryEnemyScaling.Difficulty(Level,floor,baseDifficulty,depthDifficulty);
        public FactoryInteriors Interiors {get;}
        public RoomTrial Trial {get;}
        internal TrialTerrain Terrain {get;}
        public FactoryCatalogAsset Templates {get;}
        internal PreparedFactory(string level,FactoryGrid grid,RoomLayout physics,FactoryProfile profile,
            FactoryInteriors interiors,RoomTrial trial,FactoryCatalogAsset templates,int? piDifficulty,TrialTerrain terrain=null)
        {
            PiDifficulty=piDifficulty;
            Interiors=interiors;Level=level;Grid=grid;Physics=physics;Profile=profile;Trial=trial;Templates=templates;Terrain=terrain;
        }
    }
    public static class FactoryPreparation
    {
        public static WorldFactory Create(WorldState world,FactoryCatalogAsset catalog,int index,int visitorLevel=1)
        {
            if(world==null || catalog==null) throw new ArgumentNullException(world==null?nameof(world):nameof(catalog));
            if(catalog.Land!="plant")throw new ArgumentException("Ожидался каталог завода, получен "+catalog.Land);
            if(WorldFactories.Find(world,WorldFactories.Level(index))!=null)
                throw new InvalidOperationException($"Мир {world.worldId}: завод {index} уже создан; повторная генерация запрещена.");
            var (width,depth)=WorldFactories.Dimensions(catalog.Land);
            var layout=FactoryLayoutGenerator.Generate(new List<RoomFile>(catalog.Templates.Values),"plant",WorldFactories.Seed(world),index,width,depth);
            RoomTrialCatalog.Load().Prepare(layout);
            var profile=FactoryProfileCatalog.Load().For(WorldFactories.Seed(world),index);
            var record=WorldFactories.Add(world,layout,FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint,index==0?null:profile.id);
            if(world.campaign!=null)record.storyLootLimit=index==0?3:StoryLimit(visitorLevel);
            return record;
        }
        static int FirstVisitDifficulty(int visitorLevel)=>Math.Max(1,visitorLevel-1);
        static int StoryLimit(int visitorLevel)=>3+FirstVisitDifficulty(visitorLevel);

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

        public static WorldFactory CreateRegion(WorldState world,string land,int visitorLevel=1)
        {
            if(!WorldFactories.IsRegion(land))throw new ArgumentException("Недоступная земля "+land);
            if(!WorldFactories.RequiresCreation(world,land))
                throw new InvalidOperationException($"Повторная генерация {land} в мире {world.worldId} запрещена.");
            var catalog=FactoryCatalogAsset.ForLand(WorldFactories.Land(land));
            int stage=WorldFactories.Stage(land);
            land=WorldFactories.BaseRegion(land);
            if(stage>0 && world.campaign==null)throw new InvalidOperationException("Сюжетный участок в свободной игре "+land);
            if(stage>0 && WorldFactories.Find(world,WorldFactories.StageLevel(land,stage-1))==null)
                throw new InvalidOperationException($"Нет предыдущего участка {land}/{stage-1}.");
            if((land is "mane" or "canter" or "mbase" or "bunker" or "encl" or "pi" or "pi_atk") && world.campaign==null)throw new InvalidOperationException("Сюжетная локация в свободной игре "+land);
            if(WorldFactories.IsCampaignMap(land))
            {
                if(world.campaign==null)throw new InvalidOperationException("Сюжетная локация в свободной игре "+land);
                var story=WorldFactories.Add(world,CampaignLayout.Create(catalog,WorldFactories.Seed(world),land),
                    FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint);
                if(land=="thunder")story.expandedSky=true;
                return story;
            }
            var (width,depth)=WorldFactories.Dimensions(land,world.campaign!=null);
            var layout=FactoryLayoutGenerator.Generate(new List<RoomFile>(catalog.Templates.Values),land,WorldFactories.Seed(world),stage,width,depth,campaign:world.campaign!=null);
            RoomTrialCatalog.Load().Prepare(layout,stage>0?world.trials?.Values.Where(t=>t.completed).Select(t=>t.id):null);
            var record=WorldFactories.Add(world,layout,FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint);
            if(world.campaign!=null)record.storyLootLimit=StoryLimit(visitorLevel);
            if(land is "pi" or "pi_atk")record.residentDifficulty=FirstVisitDifficulty(visitorLevel);
            return record;
        }

        public static PreparedFactory Prepare(WorldState world,FactoryCatalogAsset catalog,string level)
        {
            if(catalog==null) throw new ArgumentNullException(nameof(catalog));
            string parent=WorldFactories.ParentLevel(level);
            if(catalog.Land!=WorldFactories.Land(parent))
                throw new InvalidOperationException($"Каталог {catalog.Land} не соответствует уровню {parent}.");
            var layout=WorldFactories.Require(world,parent,FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint);
            if(WorldFactories.Land(parent)!=catalog.Land || (WorldFactories.IsRegion(parent) && layout.Land!=WorldFactories.BaseRegion(parent))) throw new InvalidOperationException($"Мир {world.worldId}, завод {level}: земля {layout.Land} не поддерживается каталогом завода.");
            bool fixedMap=WorldFactories.IsCampaignMap(parent);
            if(!fixedMap)RoomTrialCatalog.Load().Prepare(layout);
            else if(world.campaign==null || CampaignLayout.Create(catalog,WorldFactories.Seed(world),parent).Write()!=layout.Write())
                throw new InvalidOperationException($"Некорректная сюжетная карта {world.worldId}/{level}.");
            var interiors=new FactoryInteriors(parent,layout,catalog.Templates,fixedMap);
            RoomTrial trial=null;
            if(CampArena.IsLevel(level))trial=CampArena.Trial(level);
            else if(level.StartsWith(parent+":trial:",StringComparison.Ordinal))
            {
                var rules=RoomTrialCatalog.Load();
                var entrance=rules.Entrance(layout,parent,level);
                trial=rules.Require(entrance.TrialId);
                layout=FactoryInterior.SingleRoom(layout,entrance,trial.template,false);
                catalog=FactoryCatalogAsset.ForLand("prob");
            }
            else if(WorldFactories.IsExitRoom(level))
            {
                bool research=WorldFactories.IsResearchExit(level);
                if(research && world.campaign==null)throw new InvalidOperationException("Сюжетный выход вне кампании "+level);
                var origin=WorldFactories.ExitOrigin(level);
                var cell=layout.Cells.Find(c=>WorldFactories.ExitRoom(parent,layout,c)==origin)??
                    throw new InvalidOperationException("Нет выхода в сохранённой раскладке "+level);
                layout=FactoryInterior.SingleRoom(layout,cell,RoomTrialCatalog.Load().ExitTemplate(layout.Land,research || layout.Land!=WorldFactories.Sewer && WorldFactories.Stage(parent)>0),false);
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
            string border=FactoryGridBuilder.BorderSolidOf(catalog.Lands,WorldFactories.LandEntry(layout.Land),catalog.Definitions);
            var grid=FactoryGridBuilder.Build(layout,catalog.Templates,catalog.Definitions,border,true,separateInteriors:true);
            if(trial!=null)
            {
                // У испытания одна исходная комната. Свет, тон и окна читают её параметры,
                // а составной идентификатор уровня остаётся у физики и сетевых объектов.
                var room=grid.Rooms.Single().Template;
                if(room.Template!=trial.template)
                    throw new InvalidOperationException($"Испытание {level}: комната {room.Template} вместо {trial.template}.");
                grid.Level.Template=room.Template;
                foreach(var option in room.Options)grid.Level.Options.Add(option.Key,option.Value);
            }
            foreach(string issue in layout.Issues) Debug.LogWarning($"Мир {world.worldId}, завод {level}, раскладка: {issue}",catalog);
            foreach(string issue in grid.Issues) Debug.LogWarning($"Мир {world.worldId}, завод {level}, сетка: {issue}",catalog);
            if(level=="thunder" && WorldFactories.Find(world,level).expandedSky)SkyGrid.Expand(grid,border);
            var terrain=TrialTerrain.Prepare(grid,trial,catalog.Definitions,level);
            var physics=RoomTemplateLayout.Create(grid.Level,catalog.Definitions);
            if(terrain!=null)
            {
                physics.wallBlocks=terrain.Blocks;
                physics.wallBlockContentVersion=2;
            }
            physics.terrain=new TerrainDurability(grid,catalog.Definitions);
            physics.id=level;
            RoomRadiation.Prepare(grid,catalog.Lands,physics);
            physics.templateBounds=position=>
            {
                var placement=PlacementAt(grid,position)??throw new InvalidOperationException($"Нет комнаты {level} в {position}.");
                var cell=(float)grid.Level.Cell;
                return new Rect(placement.Column*cell,(grid.Level.Height-placement.Row-placement.Template.Height)*cell,
                    placement.Template.Width*cell,placement.Template.Height*cell);
            };
            physics.templateOptionAt=(position,option)=>HasTemplateOptionAt(grid,position,option);
            var saved=WorldFactories.Find(world,parent);
            return new PreparedFactory(level,grid,physics,FactoryProfileCatalog.Load().Saved(saved),interiors,trial,catalog,saved.PiDifficulty(),terrain);
        }

        public static bool HasTemplateOptionAt(FactoryGrid grid,Vector2 position,string option)=>
            PlacementAt(grid,position)?.Template.Options.ContainsKey(option)==true;

        static FactoryRoomPlacement PlacementAt(FactoryGrid grid,Vector2 position)
        {
            double cell=grid.Level.Cell;
            int column=(int)Math.Floor(position.x/cell);
            int row=grid.Level.Height-1-(int)Math.Floor(position.y/cell);
            return column>=0 && column<grid.Level.Width && row>=0 && row<grid.Level.Height?grid.Owner(column,row):null;
        }
    }
}
