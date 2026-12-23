using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Remains.Content;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Source: Unit.setXml inter.cont, Interact.loot and LootGen.lootDrop.
    // The current Unity design keeps rolled loot in the corpse inventory.
    public static class CreatureLootAuthoring
    {
        public static void RunBatch()
        {
            try
            {
                CreatureAuthoring.Run();FactoryCrawlerAuthoring.RepairCorpsePresentation();
                ActorTypes.Load();CreatureChecks.Run();FactoryCrawlerChecks.Run();ContainerLootChecks.Run();
                EditorApplication.Exit(0);
            }
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static ContainerLootTable Table(string actor,string category,ContainerLootTable initial=null)
        {
            var catalog=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot");
            if(catalog==null) throw new InvalidOperationException("Нет исходного каталога предметов для добычи существ.");
            var rows=new List<ContainerLootEntry>(initial?.entries??Array.Empty<ContainerLootEntry>());
            void Add(string item,float chance,string row=null,string failure=null)
            {
                string key="item:"+item;var xml=catalog.ItemXml(key);
                int count=(int?)xml.Attribute("kol")??1;
                rows.Add(new ContainerLootEntry {id=row??item,definition=key,minimum=count,maximum=count,probability=chance,afterFailure=failure});
            }
            switch(category)
            {
                case "necros":Add("dsoul",.5f);break;
                case "fish1":Add("fishfat",.5f);break;
                case "fish2":Add("fishfat",1);break;
                case "fish3":break;
                case "roller2":case "hellhound1":break; // LootGen: kogt only after the hero roll, in FactoryEnemyScalingContent.
                case "ant1":Add("chitin_comp",.15f);Add("meat",.1f);break;
                case "ant3":Add("chitin_comp",.2f);Add("firegland",1);Add("meat",.1f);break;
                case "ant2":Add("chitin_comp",.3f);Add("meat",.1f);break;
                case "ebloat":Add("essence",1);break;
                case "cryoslime":case "eant":case "tarakan":case "empty":case "":break; // No lootDrop branch in the original.
                case "scorp":Add("chitin_comp",1);Add("gland",.25f);Add("meat",.1f);break;
                case "slime":Add("acidslime",.75f);break;
                case "pinkslime":Add("pinkslime",.75f);break;
                case "bloodwing":Add("wingmembrane",.2f);Add("vampfang",.16f);Add("meat",.25f);break;
                case "bloodwing2":Add("wingmembrane",.3f);Add("vampfang",.2f);Add("pinkslime",.4f);break;
                // LootGen has dedicated drops for bloat0..4 only.
                case "bloat5":case "bloat6":case "bloat7":case "bloat8":case "bloat9":case "bloat10":break;
                case "bloat0":Add("bloatwing",.2f);Add("bloateye",.1f);break;
                case "bloat1":Add("bloatwing",.2f);Add("bloateye",.1f);Add("acidslime",.2f);break;
                case "bloat2":Add("bloatwing",.2f);Add("bloateye",.1f);Add("gland",.1f);break;
                case "bloat3":Add("bloatwing",.3f);Add("bloateye",.2f);Add("molefat",.1f);break;
                case "bloat4":Add("bloatwing",.4f);Add("bloateye",.3f);break;
                case "bossencl":
                    rows.Add(new ContainerLootEntry {id="weapon",definition=Remains.Domain.EnclaveWing.Gun(actor),
                        minimum=1,maximum=1,weaponState=new Remains.Domain.WeaponItemState()});
                    break;
                case "bossdron":case "dront":case "dron1":case "dron2":case "dron3":break;
                case "bossalicorn":case "bossnecr":case "bossultra":break; // Both guaranteed items are authored on the boss placement.
                case "alicorn1":case "alicorn2":case "alicorn3":
                    Add("mdust",1);Add("potMP",.1f);Add("potm1",.3f);Add("potm2",.2f,failure:"potm1");break;
                case "rat":Add("ratliver",.35f);Add("rattail",.25f);Add("meat",.1f);break;
                case "molerat":Add("ratliver",.5f);Add("molefat",1);Add("meat",.25f);break;
                case "vortex":case "spritebot":case "roller":Add("scrap",.2f);break;
                // A random component (L_COMPM with no id) and the champion's impgen are not carried over.
                case "zombie":Add("ghoulblood",.35f);Add("radslime",.15f);Add("skin_comp",.5f);break;
                case "zombie4":Add("ghoulblood",.8f);Add("radslime",1);break;
                case "zombie5":Add("ghoulblood",1);Add("metal_comp",.3f);break;
                case "zombie7":Add("ghoulblood",.6f);Add("pinkslime",.2f);break;
                case "zombie8":Add("ghoulblood",.6f);Add("pinkslime",1);break;
                case "zombie9":Add("ghoulblood",.6f);Add("whorn",1);break;
                case "zombie6":Add("ghoulblood",1);Add("battle_comp",.3f);Add("acidslime",.8f);break;
                case "protect":Add("scrap",.3f);Add("frag",.25f);Add("batt",.9f);Add("metal_comp",.4f);break;
                case "sentinel":Add("scrap",.85f);Add("frag",.5f);Add("p5",.4f);Add("crystal",1,failure:"p5");Add("rocket",.85f);Add("motiv",1);break;
                case "gutsy":Add("scrap",.45f);Add("frag",.5f);Add("battle_comp",.85f);Add("fuel",.4f);Add("energ",.75f,failure:"fuel");break;
                case "eqd":Add("scrap",.45f);Add("frag",.5f);Add("magus_comp",.85f);Add("energ",1);Add("data",.5f);break;
                case "robobrain":Add("scrap",.25f);Add("frag",.15f);Add("batt",.5f);Add("metal_comp",.4f);break;
                case "turret":Add("scrap",.5f);Add("frag",.35f);Add("batt",.2f);Add("energ",.2f,failure:"batt");break;
                case "turret1":Add("scrap",.5f,"scrap1");Add("scrap",.5f,"scrap2");Add("frag",.85f);Add("magus_comp",.52f);
                    Add("batt",.4f);Add("energ",.8f,failure:"batt");break;
                default:throw new InvalidOperationException($"Не перенесена таблица добычи существа: actor={actor}, cont={category}.");
            }
            var table=new ContainerLootTable {id=actor+"-inventory",version="source-lootDrop-v1",entries=rows.ToArray()};table.Validate();return table;
        }
        internal static void Install(string path,string actor,XElement unit,NpcSpawnAsset spawn,ContainerLootTable initial=null)
        {
            var table=Table(actor,(string)unit.Attribute("cont")??(string)unit.Attribute("id"),initial);
            var asset=AssetDatabase.LoadAssetAtPath<ContainerLootAsset>(path);
            bool fresh=asset==null;if(fresh)asset=ScriptableObject.CreateInstance<ContainerLootAsset>();
            asset.Configure(table);
            if(fresh)AssetDatabase.CreateAsset(asset,path);else EditorUtility.SetDirty(asset);
            spawn.SetInventory(asset);EditorUtility.SetDirty(spawn);
        }
    }
}
