namespace Remains.Domain
{
    internal static class CampaignRoute
    {
        // GameData: zebraWay, steel, postStory3, calam6, lp_fall and endgame. The server derives the destination
        // from the pending line, never from a level supplied by the client.
        public const string MilitaryDeparture="dialReadyToGo",EnclaveDeparture="dialEncl2",Flight="dialFB4";
        internal static string Departure(string dialogue)=>dialogue switch
        {
            ZebraEncounter.Dialogue=>ZebraEncounter.Village,
            MilitaryDeparture=>"mbase",
            EnclaveDeparture=>"encl",
            Flight=>"thunder",
            CampaignFinal.LastLine=>GraveOpening.Level,
            CampaignFinal.Ending=>"hub",
            _=>null
        };

        internal static bool CanDepart(CampaignState state,string source,string dialogue)=>
            state!=null && source!=null && !state.conversations.Contains(dialogue) &&
            CampaignProgress.Pending(state,source)==dialogue && (dialogue switch
            {
                ZebraEncounter.Dialogue=>source==ZebraEncounter.Road && state.Done("storyCanter",1),
                MilitaryDeparture=>source=="src" && state.Done("storyRanger",8),
                CampaignFinal.LastLine=>source==CampaignFinal.Reactor && state.descending,
                CampaignFinal.Ending=>source==GraveOpening.Level && CampaignFinal.CanEnter(state,dialogue),
                Flight=>source=="pis" && state.Done(CampaignStorm.Battle,3),
                EnclaveDeparture=>source==EnclavePostState.Level && CampaignEnclave.CanEnter(state,dialogue),
                _=>false
            });

        internal static bool Accompanies(ActorState member,string source)=>
            member is {player:true,connected:true,down:false,health:>0} && member.level==source;

        public const string WorkshopPassage="workshop:1,2:door1b";
        public const string Terminal="raiders:stableStory";
        public static bool IsPassage(TravelPoint point)=>point.kind==TravelPointKind.Exit &&
            (CampaignFinal.IsPassage(point) || point.level=="post" && point.id=="post:onward" && point.destination=="encl" ||
            WorldFactories.IsExitRoom(point.level) && IsRegionalExit(point.level,point.destination) ||
            point.level=="raiders" && point.id==Terminal && point.destination==WorldFactories.Stable);

        static bool IsRegionalExit(string room,string destination)
        {
            if(destination==null)return false;
            var parent=WorldFactories.ParentLevel(room);
            return destination==WorldFactories.ExitPassage(room) ||
                WorldFactories.HasStages(WorldFactories.BaseRegion(parent)) && destination==WorldFactories.NextRegion(parent);
        }

        public static bool Available(WorldState world,TravelPoint point)
        {
            if(CampArena.IsLevel(point.level))return world?.campaign!=null && TravelPoint.FinishOpen(world,point.level);
            if(CampArena.IsLevel(point.destination))return world?.campaign!=null;
            if(CampRooms.Link(point.level,point.destination))return CampRooms.Available(world?.campaign,point);
            if(point.id==WorkshopPassage)return world?.campaign?.workshopBypassed==true;
            if(point.id==CampaignKeys.CatacombDoor)return world?.campaign?.catacombKey==true;
            if(CampaignFinal.IsPassage(point))return CampaignFinal.Available(world?.campaign,point);
            if(point.level=="mbase" && point.destination==CampaignProgress.CommandPost)
                return world?.campaign?.Done("storyRanger",2)==true;
            if(point.level=="mtn" && point.destination==CampaignProgress.AlicornHall)
                return world?.campaign?.Done("storyMane",3)==true;
            if(point.level=="minst" && point.destination==CampaignProgress.MinistryHall)
                return world?.campaign?.Done("storyCanter",3)==true;
            if(!IsPassage(point))return true;
            if(WorldFactories.Stage(point.destination)>0)
                return WorldFactories.BaseRegion(point.destination) switch
                {
                    WorldFactories.Sewer or WorldFactories.Stable=>world?.campaign!=null,
                    "encl"=>world?.campaign?.Done("storyEncl",1)==true,
                    "canter"=>world?.campaign?.conversations.Contains("dialCanter5")==true,
                    "mane"=>world?.campaign?.Done("storyMane",2)==true,
                    _=>false
                };
            if(point.destination=="nio")return world?.campaign?.Done("storyMain",2)==true;
            if(point.destination=="raiders")return world?.campaign!=null;
            if(point.destination is "encl" or "comm")return world?.campaign?.Done("storyEncl",1)==true;
            if(point.destination=="minst")return world?.campaign?.conversations.Contains("dialCanter5")==true;
            if(point.destination=="mtn")return world?.campaign?.Done("storyMane",2)==true;
            if(point.id==Terminal)return world?.campaign?.Done("storyStable",1)==true;
            return point.destination=="core" && world?.campaign?.Done("storyStable",2)==true;
        }

        // Called only after the server has loaded the destination and accepted the transfer.
        public static void Arrive(WorldState world,TravelPoint point)
        {
            if(point?.id!=Terminal || !IsPassage(point) || !Available(world,point) ||
                world.campaign.Done("storyStable",2))return;
            world.campaign.objectives["storyStable"].Add(2);
        }
    }
}
