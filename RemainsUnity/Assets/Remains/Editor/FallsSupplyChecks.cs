using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class FallsSupplyChecks
    {
        const string Level=CampaignCaptives.Level;
        internal const string Nest="raiders:6,3:Z1HtN54fCvmuhl9g";

        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Фолс Спрингс, припасы и муравейник. "+detail);
        }

        public static void Run(WorldState source)
        {
            var batch=RoomContentBatch.Read(FactoryContentSources.Require(source,Level),Level);
            var world=StateJson.Copy(source);
            var box=world.containers.Single(c=>c.id==CampaignKeys.RaidersCase);
            var gun=box.items.Single(i=>i.definition==OriginalWeaponIds.Runtime("revo",1));
            // Item.as uses kol=2 for a single weapon at full condition.
            Check(gun.count==1 && gun.weaponState!=null && (int)gun.extensions["sourceImportant"]==2 &&
                (double)gun.extensions["sourceConditionFraction"]==1 && box.items.Single(i=>i.definition=="item:p44").count==54 &&
                box.items.Count(i=>i.requiredLootItem!=FactoryContainerLoot.Detector)==2,"Содержимое "+box.id);
            Check(batch.physical.expansion.previousPatch==Level+":"+FactoryContainerAdapter.TerminalPatch &&
                batch.physical.expansion.additions.SequenceEqual(new[]{box.id}),"Переход с терминалов");
            world.containers.Remove(box);
            world.contentPatches.Remove(batch.physical.patch);
            world.contentPatches.Add(batch.physical.expansion.previousPatch);
            world.campaign.raiderKey=true;
            int before=world.containers.Count;
            Check(RoomContentInstaller.Apply(world,batch) && world.containers.Count==before+1,"Обновление склада");
            box=world.containers.Single(c=>c.id==CampaignKeys.RaidersCase);
            Check(box.lockLevel==0 && box.items.Any(i=>i.id==gun.id),"Ключ из старого мира");
            box.items.Clear();
            world=StateJson.Copy(world);
            RoomContentInstaller.Apply(world,batch);
            Check(world.containers.Single(c=>c.id==CampaignKeys.RaidersCase).items.Count==0,"Повторная выдача");
            var parent=world.Find(Nest);
            Check(parent?.actorType=="eant","Нет муравейника "+Nest);
            var plan=new TrialNestPlan(world);
            var players=new[]{new ActorState {level=Level,connected=true},new ActorState {level=Level,connected=true}};
            bool Step(double now)=>plan.StepFactories(players,_=>now,a=>a.id==Nest);
            Check(!plan.StepFactories(players,_=>0,_=>false) && Step(0) && !Step(3),"Видимость и задержка");
            for(int i=1;i<5;i++)Check(Step(i*4),"Выход "+i);
            var group=world.factoryNests[Level][Nest];
            Check(!Step(24) && group.children.Count==5 && group.children.All(id=>world.Find(id).actorType.StartsWith("ant",StringComparison.Ordinal) &&
                Mathf.Abs(world.Find(id).y-parent.y-.8f)<.001f),"Пять муравьёв и высота выхода");
            parent.health=0;parent.down=true;
            TrialNest.RecordFactoryDefeat(world,parent);
            before=world.actors.Count;
            world=StateJson.Copy(world);
            plan=new TrialNestPlan(world);
            Check(Step(25) && world.actors.Count==before+5,"Последние пять");
            world=StateJson.Copy(world);
            plan=new TrialNestPlan(world);
            Check(!Step(26) && world.actors.Count==before+5,"Повторный выход после загрузки");
            Debug.Log("FallsSupply PASS, ключ, револьвер, 54 патрона, переход v4, муравейник 5+5, повторная загрузка.");
        }
    }
}
