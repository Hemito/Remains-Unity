using System;
using System.Globalization;
using Remains.Domain;

namespace Remains.Content
{
    // AllData 1.04, Interact: basedoor/stdoor use the same lock distribution.
    internal static class CampaignBarriers
    {
        internal static bool Armored(FactoryPlacedObject point)=>
            point.Source.Type is "remains:obj:basedoor" or "remains:obj:stdoor";

        internal static bool Home(string level)=>WorldFactories.ParentLevel(level) is "pi" or "pi_atk";

        internal static bool LocalField(FactoryPlacedObject point)=>
            point.Source.Type=="remains:obj:door4" && point.Source.Params.ContainsKey("lock") &&
            !point.Source.Params.ContainsKey("allid") && point.Source.Params["lock"]!="0";

        // The script named on Cold Sight replaces his inline die handler in Unit.as.
        // The group tag on this otherwise ordinary door is not an active controller.
        internal static bool CommandPostDoor(FactoryPlacedObject point)=>
            point.Room.Template.Template=="remains:mbase:konets-zad" && point.Source.Type=="remains:obj:basedoor" &&
            point.Source.Params.TryGetValue("allid",out var group) && group=="2";

        // An ordinary field may have a second way in via a button in the same room.
        // allid alone does not remove AllData's local panel or its lock.
        internal static bool GroupedPanel(FactoryPlacedObject point)=>
            point.Source.Type=="remains:obj:door4" && point.Source.Params.Count==1 &&
            point.Source.Params.ContainsKey("allid") && !FactoryMechanismAdapter.ResearchField(point) &&
            !FactoryMechanismAdapter.ButtonField(point);

        internal static bool DefaultField(FactoryPlacedObject point)=>
            point.Source.Type=="remains:obj:door4" && !point.Source.Params.ContainsKey("allid") &&
            (point.Source.Params.Count==0 || point.Source.Params.Count==1 &&
                point.Source.Params.TryGetValue("lock",out var value) && value=="0");

        internal static bool RoomLockTerminal(FactoryPlacedObject point)=>
            point.Source.Type=="remains:obj:term2" &&
            (!point.Source.Params.TryGetValue("allact",out var action) || action=="hack_lock");

        internal static DoorSkillLock DefaultFieldLock(FactoryPlacedObject point,string level,WorldState world)
        {
            if(Home(level) || point.Source.Params.ContainsKey("lock"))return null;
            // Only the world installation rolls a lock. A separate visual instance reads the live door.
            if(world==null)return null;
            var random=new FactoryContainerLoot.Stream(world.worldId+"|"+world.seed+"|"+point.Id+"|field-lock-v1");
            var difficulty=LockSkillRules.RolledDifficulty(3,LockSkillRules.Panel,
                FactoryEnemyScaling.Difficulty(level,point.Room.Cell.Floor),random.Next());
            return PanelLock(difficulty,false);
        }

        internal static bool UnlockTerminal(FactoryPlacedObject point)=>
            point.Source.Type=="remains:obj:term2" && point.Source.Params.TryGetValue("allact",out var action) &&
            action=="unlock" && point.Source.Params.ContainsKey("allid");

        internal static DoorSkillLock FieldLock(FactoryPlacedObject point,bool unlocked)
        {
            if(!point.Source.Params.TryGetValue("lock",out var value) ||
                !int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out int difficulty) ||
                difficulty<=0 || difficulty>=100)
                throw new FormatException($"Некорректный замок барьера {point.Id}, lock={value}.");
            return PanelLock(difficulty,unlocked);
        }

        static DoorSkillLock PanelLock(int difficulty,bool unlocked)=>new()
        {
            kind=LockSkillRules.Panel,difficulty=Math.Min(7,difficulty),
            lockHealth=LockSkillRules.DefaultIntegrity,unlocked=unlocked
        };

        internal static int MechanicalRank(int difficulty,FactoryContainerLoot.Stream rolls)=>
            difficulty<=2?0:Math.Min(5,(int)Math.Floor(.5+rolls.Next()*(difficulty-2)/3.2));

        internal static DoorSkillLock ArmoredLock(FactoryPlacedObject point,string level,WorldState world)
        {
            if(Home(level))return null;
            var parameters=point.Source.Params;
            int difficulty;
            if(parameters.TryGetValue("lock",out var raw))
            {
                if(!int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out difficulty) || difficulty>=100)
                    throw new FormatException($"Некорректный замок двери {point.Id}, lock={raw}.");
            }
            else difficulty=0;
            // Layout-only previews have no world seed. Only the authoritative installation rolls locks.
            int rank=0;
            if(world!=null)
            {
                var rolls=new FactoryContainerLoot.Stream(world.worldId+"|"+world.seed+"|"+point.Id+"|armored-lock-v1");
                if(raw==null)
                {
                    if(rolls.Next()<.8)
                        difficulty=LockSkillRules.RolledDifficulty(1.2,LockSkillRules.Mechanical,
                            FactoryEnemyScaling.Difficulty(level,point.Room.Cell.Floor),rolls.Next());
                    if(rolls.Next()<.2)difficulty++;
                    if(rolls.Next()<.7)difficulty=(difficulty+1)/2;
                }
                difficulty=Math.Min(difficulty,24);
                rank=MechanicalRank(difficulty,rolls);
            }
            return difficulty==0?null:new DoorSkillLock {kind=LockSkillRules.Mechanical,difficulty=difficulty,
                masterRank=rank,lockHealth=LockSkillRules.DefaultIntegrity};
        }
    }
}
