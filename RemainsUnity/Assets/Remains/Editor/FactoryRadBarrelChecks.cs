using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Seed104 factory: every template radbarrel becomes a 100 kg physical body of its picture, and worlds saved at an earlier
    // physical version receive only what they lack (v3: terminals; v2: also barrels; v1: also containers).
    //   batch -executeMethod Remains.Editor.FactoryRadBarrelChecks.RunBatch
    public static class FactoryRadBarrelChecks
    {
        private const string Level="factory:0";
        public static void RunBatch()
        {
            try {Run();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static void Run()
        {
            Anatomy.Load();ActorTypes.Load();WeaponCatalog.Load();PropCatalog.Load();
            var definition=PropCatalog.Get(FactoryRadBarrelAuthoring.Id);
            Require(definition.mass==100 && definition.radioactivity==3 && definition.movable && definition.hasPhysicalBody &&
                Mathf.Approximately(definition.width,.8f) && Mathf.Approximately(definition.height,1.14f),"Определение бочки разошлось с AllData/рисунком");
            var catalog=AssetDatabase.LoadAssetAtPath<FactoryCatalogAsset>(FactoryCatalogAuthoring.AssetPath);
            var world=new WorldState {seed=104,mechanismVersion=1,worldId="radbarrel-check"};
            FactoryPreparation.Create(world,catalog,0);
            var root=FactoryLevelRoot.Create(world,Level);
            try
            {
                root.InstantiateRooms();
                var props=root.GetComponent<FactoryPropAdapter>();props.Install(root);
                root.GetComponent<FactoryContainerAdapter>().Install(root,world);
                var layout=RoomPhysicalContent.Read(root.Authoring,Level);
                var barrels=layout.props.Where(p=>p.definition==FactoryRadBarrelAuthoring.Id).Select(p=>p.id).ToArray();
                int placed=root.Objects.Count(o=>o.Source.Type=="remains:obj:"+FactoryRadBarrelAuthoring.Id);
                Require(placed>0 && barrels.Length==placed && props.LaterAdditions.Count==placed,$"Поставлены не все бочки: в раскладке {placed}, в расстановке {barrels.Length}");
                var ordinary=layout.props.Where(p=>p.definition!=FactoryRadBarrelAuthoring.Id).Select(p=>p.id).ToArray();
                var containers=layout.containers.Select(c=>c.id).ToArray();
                var info=layout.containers.Where(c=>c.definition=="term3").ToArray();
                var ids=info.Select(c=>c.id).ToHashSet();
                Require(info.Length>0 && info.Length==root.Objects.Count(o=>o.Source.Type=="remains:obj:term3") &&
                    info.All(c=>c.lootCategory=="info" && c.items.Any(i=>i.definition is "item:disc" or "item:data") &&
                    LockSkillRules.Type(c)==LockSkillRules.Electronic && c.lockLevel>0),"Ошибка информационных терминалов: "+info.Length);
                Require(layout.patch==Level+":"+FactoryContainerAdapter.TerminalPatch && layout.expansion.previousPatch==Level+":"+FactoryContainerAdapter.LaterPatch &&
                    layout.expansion.additions.ToHashSet().SetEquals(ids) &&
                    layout.expansion.earlierVersions[0].previousPatch==Level+":"+FactoryContainerAdapter.Patch &&
                    layout.expansion.earlierVersions[0].additions.ToHashSet().SetEquals(barrels.Concat(ids)) &&
                    layout.expansion.earlierVersions.Length==2 && layout.expansion.earlierVersions[1].previousPatch==Level+":"+FactoryPropAdapter.FirstPatch &&
                    layout.expansion.earlierVersions[1].additions.ToHashSet().SetEquals(containers.Concat(barrels)),"Неверная цепочка добавочного обновления physical-v3");

                PhysicalLayout Earlier(string patch,bool withContainers)
                {
                    var copy=StateJson.Copy(layout);copy.patch=Level+":"+patch;copy.expansion=null;
                    copy.containers=copy.containers.Where(c=>!ids.Contains(c.id)).ToArray();
                    copy.loot=copy.loot.Where(l=>!ids.Contains(l.container)).ToArray();
                    if(patch!=FactoryContainerAdapter.LaterPatch)copy.props=copy.props.Where(p=>p.definition!=FactoryRadBarrelAuthoring.Id).ToArray();
                    if(!withContainers) {copy.containers=Array.Empty<ContainerState>();copy.loot=Array.Empty<ContainerLootBinding>();}
                    return copy;
                }
                var previous=StateJson.Copy(world);
                PhysicalContentInstaller.Apply(previous,Earlier(FactoryContainerAdapter.LaterPatch,true));
                previous.containers[0].items.Clear();
                Require(PhysicalContentInstaller.Apply(previous,layout) && previous.containers[0].items.Count==0 &&
                    previous.containers.Count==containers.Length && !PhysicalContentInstaller.Apply(previous,layout),"Повторная выдача лута в v4");
                var sample=StateJson.Copy(info.First(c=>c.AlarmArmed));
                var scene=new WorldState {seed=104,mechanismVersion=1};
                scene.containers.Add(sample);
                var player=new ActorState {id="user",level=Level,health=100,connected=true,player=true,
                    x=sample.x,y=sample.y,progression=new CharacterProgression()};
                var rules=GameplayRuleSet.CreateDefault();
                InteractionTarget Focus()=>InteractionSelection.Select(scene,player,rules,((InventorySource)sample).Bounds.center,room:root.Prepared.Physics);
                Require(Focus() is {kind:InteractionKind.Panel,terminalBox:null,panel:{kind:PanelKind.Alarm,RequiresHold:false}},"Первая цель — сигнализация");
                new FactoryPanel(sample).ClearProtection(scene);
                scene.factoryPanels[sample.id]=new PanelState {resolved=true,attempts=1};
                var focus=Focus();
                var panel=focus.panel;
                Require(focus.terminalBox==sample && panel is {kind:PanelKind.Data,RequiresHold:true} &&
                    panel.id==sample.id,"Снятие сигнализации заблокировало терминал");
                var hold=new TerminalHold();
                Require(!panel.AcceptsDuration(player,0) && !hold.Step(world,player,panel,0,true,true,false,0,out _) &&
                    hold.Step(world,player,panel,0,false,true,false,1,out var elapsed) && panel.AcceptsDuration(player,elapsed),
                    "Не сработало удержание терминала");
                sample.lockLevel=0;
                Require(Focus() is {kind:InteractionKind.Container,panel:null,terminalBox:null},"Нет доступа к содержимому терминала");
                Debug.Log($"Терминалы: PASS — {info.Length}, переход с v3.");
                var fresh=StateJson.Copy(world);
                Require(PhysicalContentInstaller.Apply(fresh,layout) && fresh.props.Count==ordinary.Length+barrels.Length && fresh.containers.Count==containers.Length,
                    "Новый мир не получил всю расстановку");
                // A world saved at v2-loot-v1 with one ordinary body gone: only the barrels and terminals arrive, the removed body stays removed.
                var saved=StateJson.Copy(world);
                PhysicalContentInstaller.Apply(saved,Earlier(FactoryContainerAdapter.Patch,true));
                string removed=saved.props[0].id;saved.props.RemoveAt(0);
                Require(PhysicalContentInstaller.Apply(saved,layout) && saved.props.Count==ordinary.Length-1+barrels.Length && saved.props.All(p=>p.id!=removed) &&
                    barrels.All(id=>saved.props.Exists(p=>p.id==id)) && saved.containers.Count==containers.Length &&
                    saved.contentPatches.Contains(layout.patch),"Мир версии v2-loot-v1 получил не только бочки");
                Require(!PhysicalContentInstaller.Apply(saved,layout),"Повторная установка physical-v3 изменила мир");
                var first=StateJson.Copy(world);
                PhysicalContentInstaller.Apply(first,Earlier(FactoryPropAdapter.FirstPatch,false));
                Require(PhysicalContentInstaller.Apply(first,layout) && first.props.Count==ordinary.Length+barrels.Length && first.containers.Count==containers.Length,
                    "Мир версии physical-v1 не получил контейнеры и бочки");
                Debug.Log($"Радиоактивные бочки завода: PASS; seed104 — {barrels.Length} бочек по 100 кг 0,8×1,14 м (радиация не моделируется, TD-37); "+
                    "обновление до v4 добавляет терминалы, с v2 также бочки, с v1 также контейнеры, удалённое тело не возвращается.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root.gameObject);}
        }
        private static void Require(bool condition,string reason) {if(!condition) throw new InvalidOperationException("FactoryRadBarrelChecks: "+reason);}
    }
}
