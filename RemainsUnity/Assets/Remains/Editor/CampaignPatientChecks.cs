using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Persistence;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignPatientChecks
    {
        const string Level="covert";
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Лечение Зиры. "+detail);
        }

        public static void Run()
        {
            CosmeticCatalog.Load();ArmorProtectionCatalog.Load();Anatomy.Load();WeaponCatalog.Load();
            ActorTypes.Load();PropImpactCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            FactoryPreparation.CreateRegion(world,Level);
            LevelTimeMigration.Prepare(world,new[]{Level});
            try
            {
                FactoryContentSources.Prepare(world,Level);
                var room=FactoryContentSources.Require(world,Level);
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,Level));
                CheckRoute(world,room.GetComponent<FactoryLevelRoot>());
            }
            finally{FactoryContentSources.Clear();}
        }

        static void CheckRoute(WorldState world,FactoryLevelRoot root)
        {
            var catalog=CampaignCatalog.Load();
            var hub=RoomLayout.Load("hub",world);
            var point=hub.stations.Single(s=>s.kind==CampDialogue.Doctor);
            var bench=hub.stations.First(s=>s.kind=="work");
            var panels=FactoryContentSources.Security(world,Level).Panels;
            var patient=panels.Single(p=>p.Dialogue==CampaignPatient.Contact);
            var velvet=panels.Single(p=>p.Dialogue==CampaignPatient.Report);
            var actor=new ActorState{id="medic",owner="medic",player=true,connected=true,anatomy="pony",
                health=100,level=Level,weaponInventoryVersion=1,progression=new CharacterProgression()};
            world.actors.Add(actor);
            var state=world.campaign;
            state.conversations.Add("storyDial1");
            state.objectives["storyContact"]=new(){1,2};
            state.objectives["storyMain"]=new(){1};
            int rep=state.reputation;
            void Reload()
            {
                world=StateJson.Copy(world);
                actor=world.Find("medic");
                state=world.campaign;
                state.Validate();
            }
            void Finish(string id,int expected=0)
            {
                Reload();
                Check(CampaignProgress.Finish(state,actor.level,id,catalog,out var xp) && xp==expected &&
                    !CampaignProgress.Finish(state,actor.level,id,catalog,out _),id+" / "+CampaignProgress.Pending(state,actor.level));
            }
            bool Visit(FactoryPanel panel)
            {
                actor.level=Level;
                actor.Position=new Vector2(panel.area.center.x,panel.area.yMin);
                return panel.BeginConversation(world,actor,root.Prepared.Physics);
            }
            void Talk(string dialogue)
            {
                Check(Visit(patient) && !Visit(patient),"Осмотр "+dialogue);
                Finish(dialogue);
            }
            HubTrade.Quote Vaccine(CampaignState progress)=>HubTrade.Offers(actor,TradePage.Buy,new WorldState{campaign=progress},point)
                .SingleOrDefault(q=>q.id==CampaignPatient.Vaccine);
            var trigger=root.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out var key) && key=="coverPatient");
            actor.Position=Remains.Runtime.CharacterSelectionProbe.Approach(root,trigger,actor);
            Check(FactoryContentSources.EnterCampaignArea(world,actor),"Вход в палату");
            Finish(CampaignPatient.Intro);
            // A second player arrives at Velvet while the medic is already in the ward.
            var guest=actor.Copy();
            guest.id=guest.owner="second";
            world.actors.Add(guest);
            state.objectives[CampaignSearch.Quest]=new();
            var meeting=root.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out var key) && key=="covertStory");
            guest.Position=Remains.Runtime.CharacterSelectionProbe.Approach(root,meeting,guest);
            Check(FactoryContentSources.EnterCampaignArea(world,guest,levelTime:0) &&
                CampaignProgress.Pending(state,Level)==null && !Visit(patient) && !CampaignPatient.Visit(world,actor),
                "Осмотр занял место вступления Велвет");
            Reload();
            Check(FactoryContentSources.EnterCampaignArea(world,actor,levelTime:1) &&
                CampaignProgress.Pending(state,Level)=="dialVelvet1" && !Visit(patient),"Осмотр прервал реплику Велвет");
            Finish("dialVelvet1",catalog.quests[CampaignSearch.Quest].xp);
            rep=state.reputation;
            Debug.Log("CovertMeeting PASS, встреча Велвет, второй участник в палате, загрузка и завершение.");
            actor.progression.skills["medic"]=13;
            Talk(CampaignPatient.Novice);
            Check(Vaccine(state)==null,"Преждевременная продажа");
            actor.progression.skills["medic"]=14;
            Talk(CampaignPatient.Diagnosis);
            Talk(CampaignPatient.Missing);
            actor.level="hub";
            actor.Position=new Vector2(bench.x,bench.y);
            Check(CampaignProgress.Pending(state,"hub")==null,"Удалённый разговор с врачом после диагноза");
            var doctor=CampResidents.Load(world).Panels.Single(p=>p.Dialogue==CampDialogue.Doctor);
            actor.Position=new Vector2(doctor.area.center.x,doctor.area.yMin);
            Check(doctor.BeginConversation(world,actor,hub) &&
                CampaignProgress.Pending(state,"hub")==CampaignPatient.Doctor,"Продавец после диагноза");
            Finish(CampaignPatient.Doctor);
            InventoryStacks.Add(actor,SharedInventory.Create("item:money",5000));
            var offer=Vaccine(state);
            Check(Vaccine(null)==null && !HubTrade.Offers(actor,TradePage.Buy,world,bench).Any(q=>q.id==CampaignPatient.Vaccine) &&
                offer is {caps:5000,stock:1},"Цена и условия продажи");
            var other=StateJson.Copy(actor);
            other.id=other.owner="friend";
            world.actors.Add(other);
            var replica=new WorldReplicaCheck(world);
            Check(HubTrade.TryCommit(world,actor,point,hub,offer.key,"buy"),"Покупка");
            Check(!HubTrade.TryCommit(world,other,point,hub,offer.key,"race"),"Вторая доза на группу");
            replica.SendProgression(actor,"Покупка вакцины");
            world=replica.Restore();
            state=world.campaign;
            state.Validate();
            actor=world.Find("medic");
            other=world.Find("friend");
            Check(!HubTrade.TryCommit(world,other,point,hub,offer.key,"after-handoff") &&
                HubTrade.Caps(other)==5000 && InventoryJournal.Count(other,CampaignPatient.Vaccine)==0,"Доза после передачи мира");
            Check(Vaccine(state)==null && !HubTrade.TryCommit(world,actor,point,hub,offer.key,"again") &&
                !actor.inventory.Any(i=>i.definition=="item:money" && i.count>0),"Повторная продажа или расход крышек");
            var dose=actor.inventory.Single(i=>i.definition==CampaignPatient.Vaccine);
            actor.inventoryReservations[dose.id]=1;
            Talk(CampaignPatient.Missing);
            actor.inventoryReservations.Clear();
            Talk(CampaignPatient.Injection);
            Check(!actor.inventory.Any(i=>i.definition==CampaignPatient.Vaccine && i.count>0) && !Visit(velvet),"Укол и ожидание");
            Talk(CampaignPatient.Waiting);
            CampaignSupply.Refill(state);
            Reload();
            Talk(CampaignPatient.Awake);
            Check(Visit(velvet),"Доклад Вельвет");
            Finish(CampaignPatient.Report,20000);
            CampaignPatient.Grant(world,actor);
            Reload();
            Check(state.Done(CampaignPatient.Id,4) && state.completed.Contains(CampaignPatient.Id) &&
                state.reputation==rep+3 && actor.inventory.Single(i=>i.definition=="item:stat_fl").count==1 &&
                !Visit(patient) && !Visit(velvet) && Vaccine(state)==null,"Награда и повтор после загрузки");
            Debug.Log("CampaignPatientChecks PASS, диагностика, вакцина, выздоровление и награда");
        }
    }
}
