using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class LibraryChecks
    {
        public static void Run(WorldState source,FactoryLevelRoot root)
        {
            bool Volume(string room,double roll)
            {
                bool found=false;
                FactoryLootRules.Generate("book",1,1,0,()=>roll,request=>
                {
                    if(request.sourceId=="book_cm")found=true;
                    return true;
                },reason=>throw new InvalidOperationException(reason),roomItems:room);
                return found;
            }
            if(Volume(null,0) || Volume("other",0) || Volume("bibl",.501) || !Volume("bibl",.499))
                throw new InvalidOperationException("Неверное условие выпадения тома в книжном шкафу.");
            var level=root.Prepared.Level;
            var parent=WorldFactories.ParentLevel(level);
            var shelves=root.Objects.Where(o=>o.Source.Type=="remains:obj:bookcase").ToArray();
            if(shelves.Length!=3 || shelves.Any(s=>!source.containers.Any(c=>c.id==s.Id && c.lootCategory=="book")))
                throw new InvalidOperationException("Испытание biblio, ожидались три книжных шкафа.");
            var catalog=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot");
            var type=catalog.definitions.Single(d=>d.id=="bookcase");
            var art=new Remains.Presentation.InventoryArtwork();
            var world=StateJson.Copy(source);
            var region=WorldFactories.Find(world,parent);
            if(region.storyLootLimit!=4)throw new InvalidOperationException("Лимит первой ступени "+parent);
            foreach(var (limit,expected) in new[]{(4,2),(8,4),(22,5)})
            {
                region.storyLootLimit=limit;
                int total=0;
                var ledger=new Dictionary<string,int>();
                for(int n=0;n<12;n++)
                {
                    world.worldId="library-"+n;
                    var staged=new Dictionary<string,int>(ledger);
                    var boxes=shelves.Select(s=>FactoryContainerLoot.Generate(catalog,world,s,type,0,staged,art,level)).ToArray();
                    var saved=StateJson.Copy(boxes);
                    ledger=FactoryLootLimitLedger.WithUsage(ledger,saved);
                    if(!FactoryLootLimitLedger.Equal(staged,ledger))throw new InvalidOperationException("Запись лимитов biblio");
                    total+=saved.SelectMany(c=>c.items).Where(i=>i.definition=="item:book_cm").Sum(i=>i.count);
                }
                if(total!=expected || ledger["book_cm@"+parent]!=expected)
                    throw new InvalidOperationException($"Лимит {limit} в {parent}, выдано {total}, ожидалось {expected}.");
            }
            Debug.Log("LibraryChecks PASS biblio, три шкафа, порог 50%, лимиты 2/4/5, сохранение.");
        }
    }
}
