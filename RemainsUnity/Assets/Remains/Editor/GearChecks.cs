using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class GearChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Шестерёнки. "+detail);
        }

        public static void Run(WorldState source)
        {
            var world=StateJson.Copy(source);
            var ids=world.containers.Where(b=>b.level==GearHunt.Level && b.items.Any(i=>i.definition==GearHunt.Item))
                .Select(b=>b.id).ToArray();
            Check(ids.Length==GearHunt.Required,"Контейнеров "+ids.Length);
            foreach(string who in new[]{"finder","partner"})
                world.actors.Add(new ActorState{id=who,owner=who,player=true,connected=true,health=100,
                    actorType="pony",level=GearHunt.Level,progression=new CharacterProgression()});
            var shared=new SharedInventory(world);
            for(int i=0;i<ids.Length;i++)
            {
                var player=world.Find(i%2==0?"finder":"partner");
                var box=world.containers.Single(c=>c.id==ids[i]);
                var gear=box.items.Single(t=>t.definition==GearHunt.Item);
                player.Position=box.Position;
                if(LockSkillRules.IsLocked(box))TrialInteractionChecks.ModelUnlock(box,player);
                Check(shared.PrepareClaim("gear"+i,box.id,gear.id,player,out var reason),box.id+" "+reason);
                Check(world.campaign.tutorialGears==i,"Зачёт до подтверждения");
                if(i==9)
                {
                    world=StateJson.Copy(world);
                    world.campaign.Validate();
                    shared=new SharedInventory(world);
                }
                var grant=world.pendingGrants.Single();
                shared.CommitGrant(grant,out bool counted);
                shared.CommitGrant(grant,out bool repeated);
                Check(counted && !repeated && world.campaign.tutorialGears==i+1 &&
                    world.campaign.completed.Contains(GearHunt.Id)==(i==19),"Выдача "+box.id);
                world.campaign.Validate();
            }
            var visitor=world.Find("finder");
            var point=RoomLayout.Load("hub").stations.First(HubTrade.Available);
            bool Offered(CampaignState state)=>HubTrade.Offers(visitor,TradePage.Orders,new WorldState{campaign=state},point).Any(q=>q.id==GearHunt.Item);
            Check(!Offered(world.campaign) && Offered(new CampaignState{training=true}) && Offered(null),
                "Повторная награда или утрата старого заказа");
            Debug.Log("GearChecks PASS, 20 контейнеров, два игрока, перезагрузка с резервом и повтор выдачи.");
        }
    }
}