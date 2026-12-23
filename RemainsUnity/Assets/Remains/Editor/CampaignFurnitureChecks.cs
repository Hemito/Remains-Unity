using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignFurnitureChecks
    {
        const string Dictionary="item:lp_item";
        const string Pi="pi:back:1,1";

        static WorldState Create(int seed)
        {
            var world=NewGameWorld.Create(seed,WorldMode.StorySkipIntro);
            world.worldId="31700000000000000000000000000"+seed;
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            return world;
        }

        static PhysicalLayout Read(WorldState world,string level,Action<FactoryLevelRoot> visit=null)
        {
            LevelTimeMigration.Prepare(world,new[]{level});
            FactoryContentSources.Prepare(world,level);
            try
            {
                var room=FactoryContentSources.Require(world,level);
                visit?.Invoke(room.GetComponent<FactoryLevelRoot>());
                return RoomPhysicalContent.Read(room,level);
            }
            finally{FactoryContentSources.Discard(world,level);}
        }

        static void CheckDictionary()
        {
            var world=Create(104);
            FactoryPreparation.CreateRegion(world,"pi");
            string id=null;
            var layout=Read(world,Pi,root=>id=root.Objects.Single(p=>p.Source.Code=="yAc5fvclmivunrQa").Id);
            CheckUpgrade(StateJson.Copy(world),layout,false);
            PhysicalContentInstaller.Apply(world,layout);
            var box=world.containers.Single(c=>c.id==id);
            if(box.items.Count!=2 || LockSkillRules.IsLocked(box))throw new InvalidOperationException("Сундук Стойла Пи "+id);
            var reader=new ActorState{id="reader",owner="reader",level="hub",connected=true,player=true,
                actorType="pony",health=100,weaponInventoryVersion=1,progression=new CharacterProgression()};
            world.actors.Add(reader);
            CampaignCacheChecks.Claim(world,reader,new SharedInventory(world),box,Dictionary,317);
            var save=StateJson.Copy(world);
            var chest=save.containers.Single(c=>c.id==id);
            if(PhysicalContentInstaller.Apply(save,Read(save,Pi)) || !chest.appearance.opened ||
                !chest.items.Single().definition.StartsWith("item:gem",StringComparison.Ordinal) ||
                InventoryJournal.Count(save.actors.Single(a=>a.id==reader.id),Dictionary)!=1 || InventoryNotes.Pages(Dictionary).Count()!=2)
                throw new InvalidOperationException("Повторный вход в Стойло Пи "+id);
            save.containers.Remove(chest);
            if(PhysicalContentInstaller.Apply(save,Read(save,Pi)) || save.containers.Any(c=>c.id==id))
                throw new InvalidOperationException("Вернулся удалённый сундук "+id);
        }

        // Recreate a pre-upgrade manifest. Saved contents, destruction and position take precedence.
        static void CheckUpgrade(WorldState world,PhysicalLayout layout,bool change)
        {
            var old=StateJson.Copy(layout);
            var extra=old.expansion.additions.ToHashSet();
            old.patch=old.expansion.previousPatch;
            foreach(var step in old.expansion.earlierVersions)
            {
                if(!extra.SetEquals(step.additions))break;
                old.patch=step.previousPatch;
            }
            old.expansion=null;
            old.props=old.props.Where(p=>!extra.Contains(p.id)).ToArray();
            old.containers=old.containers.Where(c=>!extra.Contains(c.id)).ToArray();
            old.loot=old.loot.Where(l=>!extra.Contains(l.container)).ToArray();
            PhysicalContentInstaller.Apply(world,old);
            if(change)
            {
                world.containers.RemoveAt(0);
                var moved=world.containers.First(c=>c.items.Count>0);
                moved.items.Clear();moved.x+=.3f;
                world.props.RemoveAt(0);
            }
            Debug.Log($"Проверка дозагрузки {layout.level}, прежняя версия {old.patch}, добавлений {extra.Count}.");
            var save=StateJson.Copy(world);
            string Snapshot()=>StateJson.ToJson(save.containers.Where(c=>!extra.Contains(c.id)).ToArray())+
                StateJson.ToJson(save.props.Where(p=>!extra.Contains(p.id)).ToArray());
            string before=Snapshot();
            if(!PhysicalContentInstaller.Apply(save,Read(save,layout.level)) || Snapshot()!=before ||
                !extra.SetEquals(save.containers.Cast<PropState>().Concat(save.props).Select(p=>p.id).Where(extra.Contains)) ||
                PhysicalContentInstaller.Apply(save,Read(save,layout.level)))
                throw new InvalidOperationException("Дозагрузка объектов "+layout.level);
        }

        static void CheckHeavyCrate()
        {
            const string level="comm:back:1";
            var world=Create(104);
            FactoryPreparation.CreateRegion(world,"comm");
            string id=null;
            Vector2 feet=default;
            var layout=Read(world,level,root=>
            {
                var point=root.Objects.Single(p=>p.Source.Code=="yzYDHhpVyYeDVltd");
                id=point.Id;feet=point.Position;
            });
            if(layout.patch!=level+":"+FactoryContainerAdapter.HeavyPatch || layout.expansion.additions.Single()!=id)
                throw new InvalidOperationException("Состав дополнения склада "+id);
            CheckUpgrade(StateJson.Copy(world),layout,false);
            PhysicalContentInstaller.Apply(world,layout);
            var box=world.props.Single(p=>p.id==id);
            if(box.definition!="mcrate5" || !box.movable || !box.hasPhysicalBody || box.mass!=500 ||
                box.width!=2 || box.height!=1.76f || (box.Center-feet-Vector2.up*.88f).sqrMagnitude>.000001f)
                throw new InvalidOperationException($"Ящик {id}, центр {box.Center}, основание {feet}, масса {box.mass}.");
            box.x+=.45f;
            var save=StateJson.Copy(world);
            var moved=save.props.Single(p=>p.id==id);
            if(PhysicalContentInstaller.Apply(save,Read(save,level)) || moved.Position!=box.Position)
                throw new InvalidOperationException("Сброшено перемещение ящика "+id);
            save.props.Remove(moved);
            if(PhysicalContentInstaller.Apply(save,Read(save,level)) || save.props.Any(p=>p.id==id))
                throw new InvalidOperationException("Вернулся удалённый ящик "+id);
            Debug.Log($"Тяжёлый ящик PASS. {id}, центр {box.Center}, загрузка после сдвига и удаления.");
        }

        public static void Run()
        {
            TransmitterChecks.Run();
            CheckDictionary();
            CheckHeavyCrate();
            var codes=new HashSet<string>();
            var props=new HashSet<string>();
            foreach(int seed in new[]{104,105})
            {
                var world=Create(seed);
                for(int stage=0;stage<=3;stage++)
                {
                    string level=WorldFactories.StageLevel("canter",stage);
                    FactoryPreparation.CreateRegion(world,level);
                    if(seed==105 && stage is 0 or 2)continue;
                    var expected=new Dictionary<string,(string code,string type)>();
                    var layout=Read(world,level,root=>
                    {
                        foreach(var p in root.Objects.Where(p=>p.Source.Params.ContainsKey("transm")))
                            expected.Add(p.Id,(p.Source.Code,p.Source.Type));
                    });
                    if(seed==104 && stage==0 || seed==105 && stage==3)
                        CheckUpgrade(StateJson.Copy(world),layout,true);
                    PhysicalContentInstaller.Apply(world,layout);
                    foreach(var (id,source) in expected)
                    {
                        if(world.containers.Any(c=>c.id==id && "remains:obj:"+c.definition==source.type))codes.Add(source.code);
                        else if(world.props.Any(p=>p.id==id && "remains:obj:"+p.definition==source.type))props.Add(source.code);
                        else throw new InvalidOperationException($"Нет опоры {id}, {source.code}, {source.type}");
                    }
                }
            }
            if(codes.Count!=9 || props.Count!=6)throw new InvalidOperationException($"Кантерлот, контейнеров {codes.Count}, ящиков {props.Count}");
            Debug.Log("CampaignFurnitureChecks PASS. Стойло Пи, словарь и камень. Кантерлот, 9 контейнеров и 6 опор. Дозагрузка и повторный вход.");
        }
    }
}
