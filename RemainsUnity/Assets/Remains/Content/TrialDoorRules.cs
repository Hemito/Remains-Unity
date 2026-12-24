using System;
using System.Linq;
using Remains.Domain;
using Remains.RoomFormat;

namespace Remains.Content
{
    // AllData.obj + Interact 1.04. A prize is held by TrialProgress, never by a second random lock.
    internal static class TrialDoorRules
    {
        internal static bool Passive(string type)=>type is
            "remains:obj:window1" or "remains:obj:window2" or "remains:obj:grate" or "remains:obj:hgrate" or
            "remains:obj:septum" or "remains:obj:platform1";

        internal static bool CellarDoor(RoomObject source)=>source.Type=="remains:obj:door3" &&
            source.Params.TryGetValue("key",out var key) && key==CampaignKeys.Cellar &&
            source.Params.TryGetValue("locktip",out var tip) && tip=="0";

        internal static bool SignalOnly(RoomObject source)=>source.Params.TryGetValue("locktip",out var tip) &&
            tip=="0" && !source.Params.ContainsKey("prize") && !source.Params.ContainsKey("key") &&
            (!source.Params.TryGetValue("lock",out var value) || value!="0");

        internal static bool SignalHatch(RoomObject source)=>
            source.Type is "remains:obj:hatch1" or "remains:obj:hatch2" &&
            source.Params.ContainsKey("lock") && source.Params.ContainsKey("allid") &&
            !source.Params.ContainsKey("open") && SignalOnly(source) && Supported(source);

        internal static bool Hackable(RoomObject source)=>source.Params.TryGetValue("hack",out var hack)?hack=="1":
            source.Type is "remains:obj:door2" or "remains:obj:door3" or "remains:obj:door4";

        internal static bool Supported(RoomObject source)
        {
            if(source.Items.Count!=0 || source.Links.Count!=0 || source.Extra!=null)return false;
            if(Passive(source.Type))return source.Params.Keys.All(k=>k is "indestruct" or "allid" or "autoclose");
            if(source.Type is not ("remains:obj:door1" or "remains:obj:door1a" or "remains:obj:door1b" or
                "remains:obj:door2" or "remains:obj:door3" or "remains:obj:door4" or "remains:obj:hatch1" or "remains:obj:hatch2"))
                return false;
            return source.Params.All(pair=>pair.Key switch
            {
                "open" or "allid" or "autoclose" or "time" or "prize" or "indestruct" or "noruna"=>true,
                "key"=>CellarDoor(source),
                "inter" or "hack" or "locktip"=>pair.Value=="0",
                "off" or "light"=>pair.Value=="1",
                "lock"=>int.TryParse(pair.Value,out int difficulty) && difficulty is >=0 and <100,
                "locklevel" or "lockhp"=>int.TryParse(pair.Value,out int n) && n>=0,
                _=>false
            });
        }

        internal static DoorSkillLock Roll(FactoryPlacedObject point,string level,WorldState world)
        {
            var obj=point.Source;
            var parameters=obj.Params;
            if(Passive(obj.Type) || SignalOnly(obj) || CellarDoor(obj) || parameters.ContainsKey("prize") ||
                parameters.ContainsKey("open") || parameters.ContainsKey("inter"))return null;
            if(obj.Type=="remains:obj:door4")
            {
                if(!parameters.TryGetValue("lock",out var value))return CampaignBarriers.DefaultFieldLock(point,level,world);
                return value=="0"?null:CampaignBarriers.FieldLock(point,false);
            }
            var rolls=world==null?null:new FactoryContainerLoot.Stream(world.worldId+"|"+world.seed+"|"+point.Id+"|trial-door-v1");
            int difficulty=0;
            if(parameters.TryGetValue("lock",out var raw))
                difficulty=int.Parse(raw,System.Globalization.CultureInfo.InvariantCulture);
            else if(world!=null)
            {
                (double basis,double chance)=obj.Type switch
                {
                    "remains:obj:door1"=>(1d,.3),
                    "remains:obj:door1a"=>(1d,.6),
                    "remains:obj:door1b"=>(1.3,.8),
                    "remains:obj:door2" or "remains:obj:hatch2"=>(1.5,.8),
                    "remains:obj:door3"=>(3d,1d),
                    "remains:obj:hatch1"=>(1d,.2),
                    _=>throw new FormatException("Не задан замок испытания "+point.Id)
                };
                if(chance==1 || rolls.Next()<chance)
                    difficulty=LockSkillRules.RolledDifficulty(basis,LockSkillRules.Mechanical,
                        FactoryEnemyScaling.Difficulty(level,point.Room.Cell.Floor),rolls.Next());
                // Interact adds the fractional part even when lockch failed.
                if(rolls.Next()<basis-Math.Floor(basis))difficulty++;
                if(obj.Type!="remains:obj:door3" && rolls.Next()<.8)difficulty=(difficulty+1)/2;
            }
            if(difficulty==0)return null;
            difficulty=Math.Min(difficulty,24);
            if(obj.Type=="remains:obj:door3" && !parameters.ContainsKey("lock") && rolls!=null &&
                FactoryContainerLoot.CanRaiseLock(level) && rolls.Next()<.2)difficulty+=2+(int)(rolls.Next()*2);
            int rank=parameters.TryGetValue("locklevel",out raw)?int.Parse(raw,System.Globalization.CultureInfo.InvariantCulture):0;
            if(rank==0 && rolls!=null)rank=CampaignBarriers.MechanicalRank(difficulty,rolls);
            float hp=parameters.TryGetValue("lockhp",out raw)?int.Parse(raw,System.Globalization.CultureInfo.InvariantCulture):
                obj.Type=="remains:obj:door3"?16:LockSkillRules.DefaultIntegrity;
            return new DoorSkillLock {kind=LockSkillRules.Mechanical,difficulty=difficulty,masterRank=rank,
                lockHealth=hp,blocksRune=parameters.ContainsKey("noruna")};
        }
    }
}
