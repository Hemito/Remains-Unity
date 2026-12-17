using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class LiftChecks
    {
        static void Require(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException(message);
        }
        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();GameLocalization.Initialize();
            var world=new WorldState {seed=104,mechanismVersion=1,worldId="lift-checks"};
            FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
            FactoryPreparation.CreateRegion(world,WorldFactories.Stable);
            try
            {
                foreach(string level in new[]{"factory:0",WorldFactories.Stable})Check(world,level);
            }
            finally{FactoryContentSources.Clear();}
        }
        static void Check(WorldState world,string level)
        {
            FactoryContentSources.Prepare(world,level);
            var batch=RoomContentBatch.Read(RoomAuthoring.Load(level,world),level);
            RoomContentInstaller.Apply(world,batch);
            LevelTimeMigration.Prepare(world,new[]{level});
            var stops=batch.travelPoints.Where(p=>p.kind==TravelPointKind.Lift).OrderBy(p=>p.liftBand).ToArray();
            Require(stops.Length==4 && !FactoryLifts.Needed(world,batch),"Неверное число остановок "+level);
            var security=FactoryContentSources.Security(world,level);
            var actor=new ActorState {id="visitor:"+level,owner="one",level=level,player=true,connected=true,actorType="pony",
                anatomy="pony",health=100,progression=new CharacterProgression()};
            world.actors.Add(actor);
            var room=TravelLanding.Preview(world,level,RoomLayout.Load(level,world),batch);
            var cards=world.actors.Where(a=>a.level==level && !a.player && SapientPonies.Is(a))
                .SelectMany(a=>a.inventory.Where(i=>i.definition==LiftAccess.Card)).ToArray();
            Require(cards.Length==4,"Неполный комплект карт "+level+" "+cards.Length);
            foreach(var lift in stops)
            {
                var panel=security.Panel(lift.id);
                actor.Position=lift.Arrival;
                Require(lift.HasLanding(room,Anatomy.Movement(actor)) && LiftAccess.WithinReach(actor,lift,room),"Не достигнуть "+lift.id);
                Require(panel!=null && panel.RequiresHold && panel.Available(world,actor,room),"Не виден терминал "+lift.id);
                InteractionTarget Select()=>InteractionSelection.Select(world,actor,GameplayRuleSet.CreateDefault(),lift.Bounds.center,
                    batch.travelPoints,new[]{new MechanismInteractionPoint(panel)},room:room);
                var locked=Select();
                Require(locked.kind==InteractionKind.Panel && locked.id==lift.id,"Курсор не выбирает терминал "+lift.id);
                var state=new PanelState();
                int minimum=CharacterProgression.StandardRanks[LiftAccess.Rank(level)-1];
                actor.progression.skills["science"]=minimum-1;
                Require(panel.Attempt(state,actor,new System.Random(1))==FactoryPanel.Result.Locked && !state.resolved &&
                    !lift.CanSelect(world,actor),"Обход ранга "+lift.id);
                Require(TravelRules.Rejection(actor,level,"hub",actor.generation,actor.lifecycleSequence,false,lift,world)!=null,
                    "Поездка без допуска "+lift.id);
                var pass=cards.Single(i=>LiftAccess.Label(i)==" № "+LiftAccess.Number(level,lift.liftBand));
                var copy=InventoryStacks.Add(actor,StateJson.Copy(pass));
                Require(lift.CanSelect(world,actor) && !panel.Available(world,actor,room) &&
                    !LiftAccess.Granted(new WorldState(),actor,lift.id) &&
                    stops.All(s=>s==lift || !s.CanSelect(world,actor)),"Карта не привязана к миру и номеру "+lift.id);
                Require(stops.Count(s=>LiftAccess.ValidStop(lift,s))==lift.liftBand &&
                    TravelRules.Rejection(actor,level,level,actor.generation,actor.lifecycleSequence,false,lift,world)==null,"Недоступен подъём "+lift.id);
                var unlocked=Select();
                Require(unlocked.kind==InteractionKind.Map && unlocked.id==lift.id,"Курсор не выбирает лифт "+lift.id);
                Require(TravelRules.Rejection(actor,level,level,actor.generation,actor.lifecycleSequence,true,lift,world)==TravelNotice.Paused,
                    "Разрешён подъём во время паузы "+lift.id);
                if(lift.liftBand==3)CheckWindow(world,actor,lift);
                actor.inventory.Remove(copy);
                actor.progression.skills["science"]=minimum;
                Require(panel.Attempt(state,actor,new System.Random(1))==FactoryPanel.Result.Success,"Взлом на пороге "+lift.id);
                world.factoryPanels[lift.id]=state;
                Require(lift.CanSelect(world,actor),"Успешный взлом не открыл лифт "+lift.id);
                world.factoryPanels.Remove(lift.id);
            }
            world.factoryPanels[stops[3].id]=new PanelState{resolved=true};
            var saved=StateJson.Copy(world);
            Require(!FactoryLifts.Install(saved,batch) && LiftAccess.Granted(saved,saved.Find(actor.id),stops[3].id),
                "Повтор выдачи или потеря взлома "+level);
            Debug.Log($"Лифты PASS {level}, 4 носителя, 4 терминала, 6 направлений вверх.");
        }
        static void CheckWindow(WorldState world,ActorState actor,TravelPoint point)
        {
            var root=new GameObject("Меню лифта",typeof(RectTransform));
            root.SetActive(false);
            try
            {
                var session=root.AddComponent<CoopSession>();
                typeof(CoopSession).GetProperty("World").SetValue(session,world);
                typeof(CoopSession).GetProperty("LocalActorId").SetValue(session,actor.id);
                var panel=new WorldMapPanel(root.transform,session);
                panel.Open(point);
                var lift=root.GetComponentInChildren<LiftView>(true);
                Require(panel.IsOpen && lift.gameObject.activeSelf && lift.Floors.All(b=>b.gameObject.activeSelf) &&
                    lift.Title.text.Contains(LiftAccess.Number(actor.level,3)),"Не открылась панель лифта");
                lift.Close.onClick.Invoke();
                Require(!panel.IsOpen,"Не закрылась панель лифта");
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
