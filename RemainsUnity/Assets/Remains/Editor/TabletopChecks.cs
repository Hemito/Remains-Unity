using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TabletopChecks
    {
        internal static void VerifyArt()
        {
            PropCatalog.Load();
            var art=new PropArtwork();
            foreach(string id in new[]{"table2","table4","longtable"})
            {
                var data=PropCatalog.Get(id);
                var view=art.CreateView(id,id,data.width);
                try
                {
                    var table=new PropState{id=id,definition=id,x=3,y=2,width=data.width,height=data.height};
                    view.DrawMotion(table,"local",false,0);
                    var bounds=view.Artwork.bounds;
                    if(Math.Abs(bounds.min.y-table.y)>.001f || Math.Abs(bounds.max.y-table.y-table.height)>.001f ||
                        Math.Abs(bounds.size.x-table.width)>.001f || Math.Abs(bounds.center.x-table.x)>.001f)
                        throw new InvalidOperationException($"Стол {id}, размеры {bounds}, нужна ширина {table.width}, опора {table.y+table.height}.");
                }
                finally{UnityEngine.Object.DestroyImmediate(view.gameObject);}
            }
        }

        static void CheckSupport(PropState source,ContainerState item)
        {
            var room=new RoomLayout {left=-10,right=10,bottom=0,top=10,
                ladders=Array.Empty<RoomLadder>(),platforms=new[]{new RoomSurface {x=-10,y=-1,width=20,height=1}}};
            var table=StateJson.Copy(source);
            table.Position=Vector2.zero;
            var drop=StateJson.Copy(item);
            drop.x=0;drop.y-=source.y;
            var objects=new PropState[]{table,drop};
            void Settle(float height)
            {
                for(int tick=0;tick<90;tick++)PropMotion.Step(drop,room,1f/60,null,objects);
                if(Math.Abs(drop.y-drop.anchorHeight-height)>.001f)
                    throw new InvalidOperationException($"Прибор {item.id}, опора {source.definition} на {height}, низ {drop.y-drop.anchorHeight}.");
            }
            Settle(table.height);
            table.x=5;
            Settle(0);
        }

        static void CheckUpgrade(WorldState source,RoomContentBatch batch,ContainerState[] drops)
        {
            var layout=batch.physical;
            var saved=new WorldState {seed=source.seed,worldId=source.worldId};
            var prior=StateJson.Copy(layout);
            prior.props=Array.Empty<PropState>();
            PhysicalContentInstaller.Apply(saved,prior);
            FactoryContainerLoot.InstallMetal(saved,prior);
            var moved=saved.containers.FirstOrDefault(c=>drops.Any(d=>d.id=="surface:"+c.id));
            if(moved!=null)
            {
                moved.x+=2;
                moved.items.Clear();
            }
            var expected=drops.Where(d=>moved==null || d.id!="surface:"+moved.id).Select(d=>d.items.Single().id).OrderBy(id=>id);
            RoomContentInstaller.Apply(saved,batch);
            var actual=saved.containers.Where(c=>c.presentationItem!=null).Select(c=>c.items.Single().id).OrderBy(id=>id);
            if(!expected.SequenceEqual(actual) || saved.props.Count!=layout.props.Length ||
                moved!=null && (!saved.containers.Contains(moved) || moved.items.Count!=0))
                throw new InvalidOperationException($"Обновление столов {layout.level}, опор {saved.props.Count}/{layout.props.Length}, "+
                    $"приборов {actual.Count()}/{expected.Count()}, стол {moved?.id}, внутри {moved?.items.Count}, добавлены {string.Join(",",actual.Except(expected))}.");
        }

        // Separate the tables from the rest of the generated room. Move a test player
        // to each actual drop, then use the regular reservation and commit path.
        internal static void Collect(WorldState source,PhysicalLayout layout,ActorState player,string expected)
        {
            string level=layout.level;
            var world=new WorldState {seed=source.seed,worldId=source.worldId};
            var tables=new PhysicalLayout {level=level,patch=layout.patch,
                props=layout.props.Where(p=>p.definition is "table2" or "table4" or "longtable").ToArray(),
                containers=layout.containers.Where(c=>c.definition=="table").ToArray()};
            var batch=new RoomContentBatch {physical=tables};
            RoomContentInstaller.Apply(world,batch);
            var supports=world.props.Concat(world.containers.Where(c=>c.definition=="table")).ToDictionary(p=>p.id);
            var items=world.containers.Where(c=>c.id.StartsWith("surface:",StringComparison.Ordinal)).ToArray();
            CheckUpgrade(source,batch,items);
            var inventory=new SharedInventory(world);
            world.actors.Add(player);
            player.level=level;
            int initial=InventoryJournal.Count(player,expected);
            foreach(var drop in items)
            {
                var table=supports[drop.id.Substring("surface:".Length)];
                CheckSupport(table,drop);
                var item=drop.items.Single();
                if(drop.presentationItem!=expected || item.definition!=expected || item.count!=1 ||
                    drop.x!=table.x || Math.Abs(drop.y-drop.anchorHeight-table.y-table.height-.06f)>.001f)
                    throw new InvalidOperationException($"Прибор {drop.id} на {table.definition}, ожидался {expected}, получен {item.definition}.");
                player.Position=new Vector2(drop.x,table.y);
                if(!inventory.PrepareClaim("take:"+item.id,drop.id,item.id,player,out string reason))
                    throw new InvalidOperationException($"Подбор {drop.id}, {item.definition}: {reason}");
                inventory.CommitGrant(world.pendingGrants.Single());
            }
            if(InventoryJournal.Count(player,expected)!=initial+items.Length)
                throw new InvalidOperationException("Не совпало число приборов в инвентаре "+level);
            if(supports.Count>0)supports.Values.First().x+=3;
            var loaded=StateJson.Copy(world);
            if(RoomContentInstaller.Apply(loaded,batch) || loaded.containers.Any(c=>c.presentationItem==expected && c.items.Count!=0))
                throw new InvalidOperationException("Повторная выдача приборов на "+level);
            Debug.Log($"Tabletop {level} столов {supports.Count}, поднято {expected} {items.Length}, всего {initial+items.Length}.");
        }
    }
}
