using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Remains.Domain
{
    public static class LiftAccess
    {
        public const string Card="item:lift-pass";
        public static int Rank(string level)=>WorldFactories.BaseRegion(level)==WorldFactories.Stable?4:3;
        public static bool CanHack(ActorState actor,string level)=>
            Content.ProgressionCatalog.Original.SkillRank(actor.progression,"science")>=Rank(level);
        public static int Difficulty(string level)=>CharacterProgression.StandardRanks[Rank(level)-1];
        public static bool WithinReach(ActorState actor,TravelPoint point,RoomLayout room)=>
            point.Rejection(actor)==null && RoomVisibility.Clear(room,actor.BodyPosition+UnityEngine.Vector2.up*.55f,point.Bounds.center);
        public static bool ValidStop(TravelPoint lift,TravelPoint stop)=>
            lift?.kind==TravelPointKind.Lift && stop?.kind==TravelPointKind.Lift &&
            stop.level==lift.level && stop.liftBand<lift.liftBand && stop.liftBand>=0;
        public static string Number(string level,int band)
        {
            if(level==WorldFactories.Stable)return "S-"+(band+1);
            if(WorldFactories.BaseRegion(level)==WorldFactories.Stable)return FormattableString.Invariant($"S{WorldFactories.Stage(level)+1}-{band+1}");
            if(!WorldFactories.TryIndex(level,out int index))throw new ArgumentException("Нет лифта на уровне "+level);
            return FormattableString.Invariant($"F{index}-{band+1}");
        }
        public static ItemStack Issue(WorldState world,string lift,string number)
        {
            var item=SharedInventory.Create(Card,1);
            item.extensions=new Dictionary<string,JToken>{{"liftId",lift},{"liftWorld",world.worldId},{"liftNumber",number}};
            return item;
        }
        public static string Label(ItemStack item)
        {
            if(item?.definition!=Card)return "";
            if(item.extensions!=null && item.extensions.TryGetValue("liftNumber",out var number))return " № "+(string)number;
            throw new InvalidOperationException("Пропуск лифта без номера "+item.id);
        }
        public static bool Granted(WorldState world,ActorState actor,string id)
        {
            if(world==null || actor==null || id==null)return false;
            if(world.factoryPanels.TryGetValue(id,out var panel) && panel.resolved)return true;
            foreach(var item in actor.inventory)
                if(item.definition==Card && item.extensions!=null &&
                    item.extensions.TryGetValue("liftId",out var lift) && (string)lift==id &&
                    item.extensions.TryGetValue("liftWorld",out var key) && (string)key==world.worldId &&
                    InventoryAvailability.Count(actor,item)>0)return true;
            return false;
        }
    }
}
