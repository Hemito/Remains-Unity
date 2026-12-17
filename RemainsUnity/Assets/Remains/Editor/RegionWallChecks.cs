using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class RegionWallChecks
    {
        public static void InstallObstacles(WorldState world,RoomAuthoring source,string level)
        {
            RoomContentInstaller.Apply(world,new RoomContentBatch
                {doors=RoomDoorContent.Read(source,level),wallBlocks=WallBlockLayout.Read(source,level)});
        }

        public static void Run()
        {
            Anatomy.Load();ActorTypes.Load();WeaponCatalog.Load();PonyAnimationData.Load();
            try
            {
                var world=new WorldState {mechanismVersion=1,worldId="region-wall-check",seed=104};
                FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
                FactoryPreparation.CreateRegion(world,WorldFactories.Sewer);
                FactoryPreparation.CreateRegion(world,WorldFactories.Stable);
                Check(world,"factory:0");
                Check(world,WorldFactories.Stable);
            }
            finally {FactoryContentSources.Clear();}
            LabyrinthMovementChecks.Run();
        }

        static void Check(WorldState world,string level)
        {
            FactoryContentSources.Prepare(world,level);
            var source=FactoryContentSources.Require(world,level);
            var preview=StateJson.Copy(world);
            InstallObstacles(preview,source,level);
            if(!preview.wallBlocks.Any(b=>b.level==level))
                throw new InvalidOperationException("В предпросмотре нет препятствий "+level);
            var batch=RoomContentBatch.Read(source,level);
            RoomContentInstaller.Apply(world,batch);
            using var geometry=new SimulationGeometry(_=>source.CreateLayout(false));
            var room=geometry.PrepareEntry(world,level);
            var cells=room.wallBlocks;
            if(cells.Length==0 || cells.Any(c=>c.maxHealth!=1 || c.damageThreshold>1))
                throw new InvalidOperationException($"Области {level}: неверные параметры {cells.Length} клеток.");
            foreach(var cell in cells)
            {
                var center=new Vector2(cell.x+cell.width*.5f,cell.y+cell.height*.5f);
                var hits=room.platforms.Where(s=>!s.oneWay && new Rect(s.x,s.y,s.width,s.height).Contains(center)).ToArray();
                if(hits.Length!=1 || hits[0].sourceWallBlockId!=cell.WorldId(level))
                    throw new InvalidOperationException($"Уровень {level}: клетка {cell.id}, препятствий {hits.Length}.");
            }
            var id=cells[0].WorldId(level);
            WallReplicationChecks.Check(world,level,id,()=>source.CreateLayout(false));
            var block=world.wallBlocks.Single(b=>b.id==id);
            if(block.ApplyContact("check",1)!=WallBlockDamageResult.Destroyed)
                throw new InvalidOperationException("Не разрушена клетка "+id);
            var saved=StateJson.Copy(world);
            RoomContentInstaller.Apply(saved,batch);
            room=geometry.PrepareEntry(saved,level);
            if(room.platforms.Any(s=>s.sourceWallBlockId==id) ||
                room.platforms.Count(s=>s.sourceWallBlockId!=null)!=cells.Length-1)
                throw new InvalidOperationException("После загрузки изменился состав препятствий "+level);
            Debug.Log($"Слабые стены {level}: PASS — {cells.Length} клеток, уникальная коллизия и сохранение пролома.");
        }
    }
}
