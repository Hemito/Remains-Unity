namespace Remains.Domain
{
    public static class TravelRules
    {
        public static bool RegionOnMap(WorldState world,TravelPoint point,string destination) =>
            point!=null && point.kind==TravelPointKind.Map && point.level=="hub" &&
            WorldFactories.IsFactoryLevel(point.destination) && WorldFactories.IsRegion(destination) && world!=null &&
            (destination switch
            {
                "begin" or "surf"=>world.campaign?.TrainingDestination()==destination,
                "nio"=>world.campaign?.Done("storyMain",2)==true && WorldFactories.Find(world,destination)!=null,
                "canter"=>world.campaign?.Done("storyCanter",1)==true,
                "minst"=>world.campaign?.conversations.Contains("dialCanter5")==true && WorldFactories.Find(world,destination)!=null,
                "workshop"=>world.campaign?.Done("storyHelpCamp",1)==true,
                "pi"=>world.campaign?.conversations.Contains("dialWat3")==true && !world.campaign.objectives.ContainsKey(CampaignStorm.Battle),
                "pi_atk"=>world.campaign?.objectives.ContainsKey(CampaignStorm.Battle)==true,
                "pis"=>world.campaign?.conversations.Contains("alicornArmor")==true,
                "thunder"=>world.campaign?.conversations.Contains(CampaignRoute.Flight)==true,
                "grave"=>world.campaign?.conversations.Contains("dialFB9")==true,
                "art"=>world.campaign?.Done("storyStorm",2)==true,
                "post"=>world.campaign?.objectives.ContainsKey("storyEncl")==true,
                "encl"=>world.campaign?.Done("storyEncl",1)==true && WorldFactories.Find(world,destination)!=null,
                "comm"=>world.campaign?.Done("storyEncl",2)==true && WorldFactories.Find(world,destination)!=null,
                "hql"=>world.campaign?.Done("storyHelpCovert",3)==true,
                _ when WorldFactories.BaseRegion(destination)=="bunker"=>world.campaign?.conversations.Contains("dialRanger6")==true &&
                    BunkerVisits.Destination(world)==destination,
                "mbase"=>world.campaign?.conversations.Contains(CampaignRoute.MilitaryDeparture)==true,
                ZebraEncounter.Village=>world.campaign?.conversations.Contains(ZebraEncounter.Dialogue)==true ||
                    world.campaign?.Done("storyRanger",4)==true,
                "src"=>world.campaign?.conversations.Contains("dialCanter5")==true,
                "mane"=>world.campaign?.Done("storyMane",1)==true,
                "mtn"=>world.campaign?.Done("storyMane",2)==true && WorldFactories.Find(world,destination)!=null,
                "raiders"=>world.campaign?.Done("storyStable",1)==true,
                "core"=>world.campaign?.Done("storyStable",2)==true && WorldFactories.Find(world,destination)!=null,
                "garages"=>world.campaign?.completed.Contains("storyStable")==true,
                _ when WorldFactories.Stage(destination)>0=>world.campaign!=null && WorldFactories.Find(world,destination)!=null &&
                    RegionOnMap(world,point,WorldFactories.BaseRegion(destination)),
                _=>!WorldFactories.IsCampaignMap(destination) && WorldFactories.Find(world,destination)!=null
            });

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
            if(world?.campaign?.council?.Includes(actor)==true || world?.campaign?.boarding?.Includes(actor)==true)return TravelNotice.Unavailable;
            if(source!=destination && CurseEffects.Fettered(actor))return TravelNotice.Unavailable;
            if(rune!=null)
            {
                if(point!=null || destination!="hub")return TravelNotice.Unavailable;
                return destinationPaused?TravelNotice.Paused:ReturnRune.Rejection(world,actor,rune);
            }
            if(CampArena.IsLevel(source) || CampArena.IsLevel(destination))
            {
                bool enter=source=="hub" && point!=null && point.destination==destination && CampArena.CanEnter(world,actor,point);
                bool leave=destination=="hub" && point?.level==source && point.kind==TravelPointKind.Interior &&
                    point.destination==destination && point.id==source+":return" && point.Available(world);
                if(!enter && !leave)return TravelNotice.Unavailable;
                return point.Rejection(actor)??(destinationPaused?TravelNotice.Paused:null);
            }
            if(point?.checkpointCode!=null)
            {
                if(point.level!=source || point.destination!=destination || !point.CanSelect(world,actor))
                    return TravelNotice.Unavailable;
                return point.Rejection(actor)??(destinationPaused?TravelNotice.Paused:null);
            }
            if(point?.kind==TravelPointKind.Lift)
            {
                if(point.level!=source || (destination!=source && destination!="hub") ||
                    !LiftAccess.Granted(world,actor,point.id))return TravelNotice.Unavailable;
                return point.Rejection(actor)??(destinationPaused?TravelNotice.Paused:null);
            }
            if(point?.kind==TravelPointKind.Interior && !point.Available(world))return TravelNotice.Unavailable;
            bool interior=point!=null && (point.kind==TravelPointKind.Interior ||
                point.kind==TravelPointKind.TrialFinish && point.Available(world) &&
                WorldFactories.ParentLevel(source)==destination && point.arrivalPoint==source+":entrance") &&
                point.level==source && point.destination==destination && !string.IsNullOrEmpty(point.arrivalPoint) &&
                source!=destination && (CampRooms.Link(source,destination) || WorldFactories.InteriorParent(source)==destination || WorldFactories.InteriorParent(destination)==source);
            if(WorldFactories.IsTraining(source))
            {
                bool allowed=world?.campaign!=null && point?.kind==TravelPointKind.Exit && point.level==source &&
                    point.destination==destination && point.id==source+":onward" && point.Rejection(actor)==null &&
                    (source=="begin" && destination=="surf" && world.campaign.TunnelsComplete ||
                     source=="surf" && destination=="hub" && world.campaign.conversations.Contains("dialCalam2"));
                if(!allowed)return TravelNotice.Unavailable;
                return destinationPaused?TravelNotice.Paused:null;
            }
            if(point?.kind==TravelPointKind.Exit && point.level==source && point.destination==destination &&
                CampaignRoute.IsPassage(point))
            {
                if(!point.Available(world))return TravelNotice.Unavailable;
                return point.Rejection(actor)??(destinationPaused?TravelNotice.Paused:null);
            }
            bool onward=point!=null && point.kind==TravelPointKind.Exit && point.level==source &&
                point.destination==destination && WorldFactories.IsExitRoom(source) &&
                WorldFactories.ExitDestination(source,world?.campaign!=null)==destination;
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
            CampaignSuit.Transfer(actor,level);
            actor.level = level;
            if(CampaignSuit.Active(actor))CampaignArmory.Reconcile(actor);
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
