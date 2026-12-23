using System;
using Remains.Content;

namespace Remains.Domain
{
    // One instance per world, separate from the story maps containing the same bosses.
    internal static class CampArena
    {
        private const string Prefix="arena:";
        public static bool IsLevel(string level)=>level!=null && level.StartsWith(Prefix,StringComparison.Ordinal);
        public static string Level(string id)=>Prefix+id;
        public static RoomTrial Trial(string level)
        {
            if(!IsLevel(level))throw new ArgumentException("Ожидалась арена тира "+level);
            var trial=RoomTrialCatalog.Load().Require(level.Substring(Prefix.Length));
            if(trial.land!="rbl" || !trial.boss)throw new FormatException("Неизвестная арена тира "+level);
            return trial;
        }

        public static bool CanEnter(WorldState world,ActorState actor,TravelPoint gate)
        {
            if(world?.campaign==null || actor==null || gate.level!="hub" || gate.kind!=TravelPointKind.Interior ||
                gate.arenaKey==null || gate.destination!=Level(gate.trialId) || gate.id!=gate.destination+":entrance")
                return false;
            // После установки комнаты замок уже открыт для всей группы. Ключ остаётся у владельца.
            return world.trials?.ContainsKey(gate.destination)==true ||
                (gate.arenaKey=="item:key_encl" && CampaignKeys.EnclaveAccess(world)) ||
                InventoryJournal.Count(actor,gate.arenaKey)>0;
        }
    }
}
