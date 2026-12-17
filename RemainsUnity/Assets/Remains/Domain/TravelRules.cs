namespace Remains.Domain
{
    public static class TravelRules
    {
        public static bool RegionOnMap(WorldState world,TravelPoint point,string destination) =>
            point!=null && point.kind==TravelPointKind.Map && point.level=="hub" &&
            WorldFactories.IsFactoryLevel(point.destination) && WorldFactories.IsRegion(destination) &&
            world!=null && WorldFactories.Find(world,destination)!=null;

        public static bool MatchesInterior(TravelPoint point,TravelPoint arrival)
        {
            if(arrival?.kind!=TravelPointKind.Interior || arrival.level!=point.destination ||
                arrival.destination!=point.level || arrival.id!=point.arrivalPoint)return false;
            return point.kind==TravelPointKind.TrialFinish
                ?arrival.arrivalPoint==point.level+":return" && arrival.id==point.level+":entrance"
                :point.kind==TravelPointKind.Interior && arrival.arrivalPoint==point.id;
        }

        public static string Rejection(ActorState actor, string source, string destination, int generation, int lifecycle, bool destinationPaused=false, TravelPoint point=null, WorldState world=null,string rune=null)
        {
            if (actor == null || !actor.connected) return TravelNotice.Disconnected;
            if (actor.generation != generation || actor.lifecycleSequence != lifecycle || actor.level != source)
                return TravelNotice.Changed;
            if (actor.down) return TravelNotice.Down;
            if(rune!=null)
            {
                if(point!=null || destination!="hub")return TravelNotice.Unavailable;
                return destinationPaused?TravelNotice.Paused:ReturnRune.Rejection(world,actor,rune);
            }
            if(point?.kind==TravelPointKind.Lift)
            {
                if(point.level!=source || (destination!=source && destination!="hub") ||
                    !LiftAccess.Granted(world,actor,point.id))return TravelNotice.Unavailable;
                return point.Rejection(actor)??(destinationPaused?TravelNotice.Paused:null);
            }
            bool interior=point!=null && (point.kind==TravelPointKind.Interior ||
                point.kind==TravelPointKind.TrialFinish && point.Available(world) &&
                WorldFactories.ParentLevel(source)==destination && point.arrivalPoint==source+":entrance") &&
                point.level==source && point.destination==destination && !string.IsNullOrEmpty(point.arrivalPoint) &&
                source!=destination && (WorldFactories.ParentLevel(source)==destination || WorldFactories.ParentLevel(destination)==source);
            bool onward=point!=null && point.kind==TravelPointKind.Exit && point.level==source &&
                point.destination==destination && WorldFactories.IsExitRoom(source) &&
                WorldFactories.NextRegion(WorldFactories.ParentLevel(source))==destination;
            if (!interior && !onward && !(source == "hub" && (WorldFactories.IsFactoryLevel(destination) || RegionOnMap(world,point,destination))) &&
                !(WorldFactories.IsMainLevel(source) && destination == "hub")) return TravelNotice.Unavailable;
            if(destinationPaused) return TravelNotice.Paused;
            return null;
        }

        public static void Apply(ActorState actor, string level, RoomLayout destination, TravelPoint arrival=null)
        {
            if(arrival!=null && arrival.level!=level)
                throw new System.ArgumentException($"Точка {arrival.id} относится к {arrival.level}, ожидался уровень {level}.");
            ActorHoldRules.Release(actor);
            BedRest.GetUp(actor);
            actor.climbing=false;
            actor.jumpSupportRemaining=0;
            actor.throwImpact=null;
            PropImpactCooldown.Clear(actor);
            actor.level = level;
            actor.x = arrival?.arrivalX ?? destination.spawnX;
            actor.y = arrival?.arrivalY ?? destination.spawnY;
            actor.vx = actor.vy = 0;
            actor.attackBusy = false;
            actor.attackRemaining = 0;
            ActorPose.Select(actor, "idle");
            actor.lifecycleSequence++;
            actor.revision++;
        }
    }
}
