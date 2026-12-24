using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignEnclaveChecks
    {
        static void Check(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException("Склад Анклава. "+reason);
        }

        public static void OptionalFlight(WorldState source,ActorState player,CampaignCatalog catalog)
        {
            var world=StateJson.Copy(source);
            var state=world.campaign;
            var actor=player.Copy();
            var root=FactoryContentSources.Require(world,actor.level).GetComponent<FactoryLevelRoot>();
            var point=root.Objects.Single(p=>p.Source.Params.TryGetValue("npc",out var npc) && npc==ObserverDeparture.Npc);
            actor.Position=Remains.Runtime.CharacterSelectionProbe.Approach(root,point,actor);
            var panel=FactoryContentSources.Security(world,actor.level).Panel(point.Id);
            Check(!FactoryContentSources.EnterCampaignArea(world,actor,levelTime:10) &&
                panel?.Dialogue==ObserverDeparture.First && panel.BeginConversation(world,actor,root.Prepared.Physics) &&
                !panel.BeginConversation(world,actor,root.Prepared.Physics),"Первая беседа только по запросу "+actor.Position+" / "+point.Position);
            Check(CampaignProgress.Finish(state,actor.level,ObserverDeparture.First,catalog,out int xp,10,actor.id) && xp==0,
                "Первая встреча с Наблюдателем");
            Flight(world,actor,false,10);
            Check(!panel.Available(world,actor,root.Prepared.Physics),"Повторный вызов после отлёта");
        }

        public static void Flight(WorldState world,ActorState actor,bool last,double start)
        {
            string level=actor.level;
            var reload=StateJson.Copy(world);
            var state=reload.campaign;
            state.Validate();
            var guest=actor.Copy();
            guest.id="other-reader";
            var route=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>().Observer;
            var flight=state.departure;
            Check(flight!=null && flight.Holds(actor)==last && !flight.Holds(guest) && ObserverDeparture.Visible(state) &&
                route.Dock.x>route.Exit.x && route.Position(flight,start)==route.Position(null,start) &&
                System.Math.Abs(route.Duration-82d/30)<.00001 &&
                Mathf.Abs(route.Position(flight,start+1d/30).x-route.Dock.x+.1f)<.001f &&
                Mathf.Abs(route.Position(flight,start+40d/30).x-14.544f)<.01f &&
                Mathf.Abs(route.Position(flight,start+80d/30).x-route.Exit.x-.101f)<.01f &&
                route.Position(flight,start+route.Duration)==route.Exit &&
                !FactoryContentSources.EnterCampaignArea(reload,guest,levelTime:start+route.Duration-.01) &&
                CampaignProgress.DialogueBusy(state,level) && CampaignProgress.Pending(state,level)==null,"Отлёт после загрузки");
            Check(FactoryContentSources.EnterCampaignArea(reload,guest,levelTime:start+route.Duration) &&
                FactoryContentSources.EnterCampaignArea(world,actor,levelTime:start+route.Duration) &&
                state.departure==null && !ObserverDeparture.Visible(state) &&
                CampaignProgress.Pending(state,level)==(last?ObserverDeparture.Epilogue:null),"Завершение отлёта");
            state.Validate();
            Debug.Log($"ObserverDeparture PASS last={last} reader={actor.id} guest={guest.id} {route.Dock} → {route.Exit} t={route.Duration:F2}");
        }

        public static void AfterDeath(WorldState source,ActorState player,CampaignCatalog catalog)
        {
            var world=StateJson.Copy(source);
            var colonel=world.Find(CampaignEnclave.Colonel);
            colonel.health=0;colonel.down=true;
            Check(CampaignProgress.RecordDefeat(world,colonel) && !CampaignProgress.RecordDefeat(world,colonel),"Повтор гибели полковника");
            world=StateJson.Copy(world);
            var state=world.campaign;
            Check(CampaignProgress.Finish(state,"comm","dialEncl5",catalog,out int reward) && reward==0,"Разговор после гибели полковника");
            var visitor=player.Copy();
            visitor.level="covert";
            var root=FactoryContentSources.Require(world,"covert").GetComponent<FactoryLevelRoot>();
            var velvet=root.Objects.Single(p=>p.Source.Params.TryGetValue("npc",out var npc) && npc=="velvet");
            visitor.Position=Remains.Runtime.CharacterSelectionProbe.Approach(root,velvet,visitor);
            foreach(string id in new[]{"dialEncl6","dialVelvet6"})
                Check(FactoryContentSources.EnterCampaignArea(world,visitor) &&
                    CampaignProgress.Finish(state,visitor.level,id,catalog,out var xp) && xp==0,"Реакция Велвет "+id);
            Check(!CampaignEnclave.CanEnter(state,"dialVelvet5"),"Ветка помилования после гибели");
        }

        public static void Run(WorldState source)
        {
            const string level="comm";
            var world=StateJson.Copy(source);
            var room=FactoryContentSources.Require(world,level);
            var layout=FactoryContentSources.Security(world,level);
            var panel=layout.Panel(CampaignKeys.EnclaveTerminal);
            var boxes=CampaignKeys.EnclaveBoxes.Select(id=>world.containers.Single(c=>c.id==id)).ToArray();
            Check(boxes.Length==5 && boxes.All(c=>c.lockLevel==0),"Доступ ко всем пяти контейнерам");
            var depot=boxes.Single(c=>c.id==CampaignKeys.EnclaveWeapon);
            Debug.Log($"Склад {depot.id}, категория [{depot.lootCategory}], вещи "+string.Join(",",depot.items.Select(i=>i.definition)));
            var weapon=depot.items.Single(i=>i.extensions?.ContainsKey("sourceImportant")==true);
            Check(weapon.definition==OriginalWeaponIds.Runtime("termo",1) && weapon.weaponState!=null &&
                depot.items.All(i=>i==weapon || i.requiredLootItem==FactoryContainerLoot.Detector),"Содержимое специального ящика "+depot.id);
            var unlocked=panel.ForWorld(world);
            Check(unlocked.OpenTerminal && !unlocked.RequiresHold &&
                layout.AttemptPanel(world,unlocked,new PanelState{remaining=0},new ActorState(),null)==FactoryPanel.Result.Success,
                "Терминал с ключом");
            world.campaign.conversations.Remove("dialEncl4");
            Check(!panel.ForWorld(world).OpenTerminal && panel.ForWorld(world).RequiresHold,"Терминал без ключа");
            world.campaign.conversations.Add("dialEncl4");

            var batch=RoomContentBatch.Read(room,level);
            world.containers.RemoveAll(c=>CampaignKeys.EnclaveBoxes.Contains(c.id));
            world.contentPatches.Remove(batch.physical.patch);
            world.contentPatches.Add(batch.physical.expansion.previousPatch);
            int before=world.containers.Count;
            Check(RoomContentInstaller.Apply(world,batch) && world.containers.Count==before+5 &&
                world.containers.Where(c=>CampaignKeys.EnclaveBoxes.Contains(c.id)).All(c=>c.lockLevel==0),
                "Восстановление склада после допроса в старой версии");
            world.containers.Single(c=>c.id==CampaignKeys.EnclaveWeapon).items.Clear();
            world=StateJson.Copy(world);
            RoomContentInstaller.Apply(world,batch);
            Check(world.containers.Count==before+5 && world.containers.Single(c=>c.id==CampaignKeys.EnclaveWeapon).items.Count==0,
                "Повторная выдача после загрузки");
            Debug.Log($"CampaignEnclaveChecks PASS, пять ящиков, терминал, старое сохранение, {weapon.definition}, рабочее оружие={weapon.weaponState!=null}");
        }
    }
}
