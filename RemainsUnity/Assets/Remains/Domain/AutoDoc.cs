using System;
using Remains.Content;

namespace Remains.Domain
{
    // Stationary hub terminal. A portable kit cannot impersonate the machine.
    public static class AutoDoc
    {
        public const string Prefix="adoc:",Gel="item:gel";
        public static readonly string[] Services={"hp","head","tors","legs","blood","mana","rad","poison"};
        public const string Machine="autodoc";
        // Free play retains the lab services. The campaign uses the separate machine in room_0_0.
        public static bool Available(CraftingStation point,CampaignState campaign)=>point is {level:"hub"} &&
            point.kind==(campaign==null?"himlab":Machine);
        public static int Stock(ActorState actor)=>InventoryJournal.Count(actor,Gel,"gel");
        public static (float amount,int cost) Quote(ActorState actor,string service)
        {
            if(actor?.progression==null || actor.down || actor.health<=0)return default;
            var organs=actor.organs??OrganHealth.FromRanks(actor.progression);
            float need=service switch {
                "hp"=>PlayerRadiation.HealthLimit(actor)-actor.health-actor.pendingSelfHealing,
                "head"=>OrganHealth.Full-organs.head,"tors"=>OrganHealth.Full-organs.torso,
                "legs"=>OrganHealth.Full-organs.legs,"blood"=>OrganHealth.Full-organs.blood,
                "rad"=>actor.radiation,"poison"=>actor.poison,
                "mana"=>Math.Min(100,ManaHealth.Maximum(actor.progression)-ManaHealth.Current(actor.progression)),
                _=>0};
            if(!float.IsFinite(need) || need<=0)return default;
            float rate=service switch {"rad" or "mana"=>1,"poison"=>4,_=>.5f};
            int stock=Stock(actor);
            float amount=Math.Min(need,stock/rate);
            if(service=="poison")amount=Math.Min((float)Math.Ceiling(need),stock/4);
            return (amount,(int)Math.Ceiling(amount*rate));
        }

        public static bool TryCommit(WorldState world,ActorState actor,CraftingStation point,RoomLayout room,string key,string operation)
        {
            if(!Available(point,world.campaign) || !point.Accessible(actor,room) || !Array.Exists(room.stations,s=>s==point) ||
               string.IsNullOrEmpty(operation) || world.completedTransactions.Contains(operation) ||
               key==null || !key.StartsWith(Prefix,StringComparison.Ordinal))return false;
            string service=key.Substring(Prefix.Length);
            if(AutoDocRepair.Broken(world.campaign))
            {
                if(service!=AutoDocRepair.Service || actor is not {player:true,connected:true,down:false,progression:not null} ||
                    actor.health<=0 || !AutoDocRepair.TryRepair(world.campaign,actor,operation))return false;
                actor.lifecycleSequence++;actor.revision++;
                world.completedTransactions.Add(operation);
                WorldChanges.Mark(world,actor);
                return true;
            }
            var (amount,cost)=Quote(actor,service);
            if(cost<=0 || !InventoryJournal.Consume(actor,Gel,cost,"gel"))return false;
            var organs=actor.organs??=OrganHealth.FromRanks(actor.progression);
            switch(service)
            {
                case "hp":actor.health+=amount;break;
                case "head":organs.head+=amount;break;
                case "tors":organs.torso+=amount;break;
                case "legs":organs.legs+=amount;break;
                case "blood":organs.blood+=amount;break;
                case "mana":ManaHealth.Restore(actor.progression,amount);break;
                case "rad":actor.radiation-=amount;break;
                case "poison":PlayerPoison.Treat(actor,(int)amount);break;
            }
            organs.Sync(actor.progression);
            actor.lifecycleSequence++;actor.revision++;
            world.completedTransactions.Add(operation);
            WorldChanges.Mark(world,actor);
            return true;
        }
    }
}
