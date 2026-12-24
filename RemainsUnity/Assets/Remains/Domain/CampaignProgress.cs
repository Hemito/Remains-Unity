using Remains.Content;

namespace Remains.Domain
{
    // The alternate rblStory route starts in the camp when training has been skipped.
    public static class CampaignProgress
    {
        public const string TutorialDoor="begin:2,0:begDoor";

        internal static bool Repeatable(string dialogue)=>
            dialogue is AwaySafe.Dialogue or SpectreState.Dialogue or "dialFC1" or "dialFC2" ||
            AutoDocRepair.Repeatable(dialogue) || CampaignPatient.Repeatable(dialogue);

        // beginLevit teaches the air jump once, even with no unspent points.
        public static bool TeachAirJump(ActorState player)
        {
            if(player is not {player:true,connected:true,level:"begin"})return false;
            var progress=player.progression??=new CharacterProgression();
            if(ProgressionCatalog.PerkRank(progress,"levitation")>0)return false;
            progress.perks["levitation"]=1;
            player.revision++;
            return true;
        }

        public const string Centurion="hql:7,1:EFkqJA9ftwMvEenA";
        public const string DocumentsSafe="hql:5,1:mKRFUEnDmFx1It31";
        public const string CommandPost="mbase:back:4,2";
        public const string ColdSight=CommandPost+":0,0:jRTiykFKiYLSq2P0";

        public static bool RecordDefeat(WorldState world,ActorState target,bool militaryRefill=false,double? levelTime=null)
        {
            var state=world.campaign;
            if(CampaignFinal.RecordDefeat(world,target,levelTime))return true;
            if(CampaignEnclave.ColonelDefeated(world,target))return true;
            if(state!=null && target.id==Centurion && target.level=="hql" && TrialProgress.IsDefeatedEnemy(target) &&
                state.Done(CampaignAllies.Community,3) && !state.Done(CampaignAllies.Community,5))
            {
                state.objectives[CampaignAllies.Community].Add(5);
                return true;
            }
            if(state==null || target.id!=ColdSight || target.level!=CommandPost || !TrialProgress.IsDefeatedEnemy(target) ||
                !state.Done("storyRanger",2) || state.Done("storyRanger",3))return false;
            state.objectives["storyRanger"].Add(3);
            if(militaryRefill)CampaignSupply.Refill(state);
            return true;
        }

        public const string MinistryHall="minst:back:1";
        public const string Mchavi=MinistryHall+":4,2:minstMchavi";
        public static void CollectBlackBook(WorldState world)
        {
            var state=world.campaign;
            if(state!=null && state.Done("storyCanter",2) && !state.Done("storyCanter",4))
                state.objectives["storyCanter"].Add(4);
        }

        public const string AlicornHall="mtn:back:1";
        public const string AlicornBoss=AlicornHall+":2,0:bossalicornF1";
        public static bool AlicornActive(CampaignState state,ActorState actor,RoomLayout room)
        {
            if(!string.IsNullOrEmpty(actor.creature?.dormantUntil) || actor.creature?.holdingField==true)return false;
            if(state==null)return true;
            if(actor.id==AlicornBoss)return state.Done("storyMane",4);
            return true;
        }

        public static void CollectAmulet(WorldState world)
        {
            var state=world.campaign;
            if(state!=null && state.Done("storyMane",2) && !state.Done("storyMane",5))
                state.objectives["storyMane"].Add(5);
        }

        public const string CogitatorField="core:0,0:coreD5";
        public const string CogitatorSafe="core:0,0:NQir8SFcEsO6917T";
        public static void CollectCogitator(WorldState world)
        {
            var state=world.campaign;
            if(state==null || !state.Done("storyStable",2) || state.Done("storyStable",3))return;
            var field=world.FindDoor(CogitatorField)??throw new System.InvalidOperationException("Не установлено поле "+CogitatorField);
            state.objectives["storyStable"].Add(3);
            field.switchLocked=false;
            field.open=true;
            field.revision++;
            WorldChanges.Mark(world,field);
        }

        public static void CollectSecurityKey(WorldState world)
        {
            var state=world.campaign;
            if(state==null || !state.Done("storyMain",2) || state.Done("storyMain",3))return;
            state.objectives["storyMain"].Add(3);
            UnlockDoors(world,"nio","key_sewer");
        }

        public static void UnlockDoors(WorldState world,string level,string key)
        {
            foreach(var door in world.doors)
            {
                if(door.level!=level || door.campaignKey!=key || !door.switchLocked)continue;
                door.switchLocked=false;
                door.revision++;
                WorldChanges.Mark(world,door);
            }
        }

        // The level's dialogue slot belongs to the opening even before its first text is visible.
        internal static bool DialogueBusy(CampaignState state,string level)=>
            level==ThunderBoarding.Level && state?.boarding!=null ||
            level==CouncilVisit.Level && state?.council!=null ||
            level==ObserverDeparture.Level && state?.departure!=null ||
            level=="begin" && state?.lesson!=null || CampaignMeeting.Find(state,level)!=null || Pending(state,level)!=null;

        public static string Pending(CampaignState state,string level)
        {
            if(state==null || level==null)return null;
            if(level==ThunderBoarding.Level && state.boarding is {phase:not ThunderBoarding.Phase.Talking})return null;
            if(level==CouncilVisit.Level && state.council is {} visit)
                return visit.phase==CouncilVisit.Phase.Talking?CouncilVisit.Dialogue:null;
            if(state.pending.TryGetValue(level,out var dialogue))return dialogue;
            if(CampaignMeeting.Find(state,level)!=null || level==ObserverDeparture.Level && state.departure!=null)return null;
            if(level=="surf" && SurfaceIntroduction.Pending(state) is { } line)return line;
            // Only legacy saves already between the two conversations lack the encounter.
            if(level=="surf" && state.rescue==null && state.conversations.Contains("dialCalam1") && !state.conversations.Contains("dialCalam2"))return "dialCalam2";
            if(level=="nio:back:1" && state.conversations.Contains("storyDial2") && !state.conversations.Contains("velvetDial1"))return "velvetDial1";
            if(level=="core" && state.Done("storyStable",3) && !state.conversations.Contains("stableDialKogit"))return "stableDialKogit";
            if(level==AlicornHall && state.Done("storyMane",4) && state.Done("storyMane",5) &&
                !state.completed.Contains("storyMane"))return "maneDialAmul";
            if(level==MinistryHall && state.conversations.Contains("dialMinst1") && state.Done("storyCanter",4) &&
                !state.completed.Contains("storyCanter"))return "dialMinst2";
            if(level==ObserverDeparture.Level && state.Done(CampaignEnclave.Home,5) && !state.conversations.Contains(ObserverDeparture.Epilogue))return ObserverDeparture.Epilogue;
            var clue=CampaignSearch.Pending(state,level);
            if(clue!=null)return clue;
            var final=CampaignFinal.Pending(state,level);
            if(final!=null)return final;
            var storm=CampaignStorm.Pending(state,level);
            if(storm!=null)return storm;
            var ally=CampaignAllies.Pending(state,level);
            if(ally!=null)return ally;
            if(level!="hub" || state.TrainingDestination()!=null)return null;
            if(!state.conversations.Contains("storyDial1"))return "storyDial1";
            if(!state.Done("storyContact",1))return "rblDialM";
            return null;
        }

        public static bool Finish(CampaignState state,string level,string dialogue,CampaignCatalog catalog,out int xp,double? levelTime=null,string visitor=null,
            System.Collections.Generic.IReadOnlyList<ActorState> party=null)
        {
            xp=0;
            if(string.IsNullOrEmpty(dialogue) || Pending(state,level)!=dialogue ||
                state.conversations.Contains(dialogue) || !catalog.conversations.ContainsKey(dialogue))return false;
            if(CampaignRoute.Departure(dialogue)!=null && !CampaignRoute.CanDepart(state,level,dialogue))return false;
            switch(dialogue)
            {
                case CouncilVisit.Invitation:
                    if(!CouncilVisit.Begin(state,level,levelTime,visitor,party))return false;
                    break;
                case CouncilVisit.Dialogue:
                    if(!CouncilVisit.Finish(state,level,levelTime))return false;
                    break;
                case string local when PiConversations.Matches(level,local):
                    break;
                case PhoenixFriendship.WhistleLesson:
                    if(!state.completed.Contains(PhoenixFriendship.Id))return false;
                    break;
                case SpectreState.Dialogue:
                case AwaySafe.Dialogue:
                    break;
                case FallsSprings.Warning:case FallsSprings.Sewer:case FallsSprings.Approach:
                case FallsSprings.Overseer:case FallsSprings.Butch:case FallsSprings.Stable:
                    if(level!=CampaignCaptives.Level)return false;
                    // GameData.raiders is a fixed land. Land.refill needs no XP threshold here.
                    if(dialogue==FallsSprings.Stable)CampaignSupply.Refill(state);
                    break;
                case CampaignCaptives.Intro:
                    if(level!=CampaignCaptives.Level)return false;
                    state.objectives.TryAdd(CampaignCaptives.Id,new());
                    break;
                case CampaignOrders.PaintPickup:
                    if(level!="hub" || !CampaignOrders.PaintAvailable(state))return false;
                    break;
                case RangerOrders.Pickup:
                    if(level!=RangerOrders.Level || !RangerOrders.CanCollect(state))return false;
                    xp=1000;
                    break;
                case TunnelCharge.Dialogue:
                case "begDial":case "begDialPodkradun":case "begDialWater":
                case SurfaceIntroduction.Hello:case SurfaceIntroduction.Kill:
                case "begDialBloat2":case "surfDialFirst":case "surfDialNora":case "surfDialSome":
                case FactoryPanel.CoreReport:break;
                case "dialCalam1":
                    state.rescue=new SurfaceRescue();
                    break;
                case "dialCalam2":
                    if(state.rescue is {landed:false})return false;
                    break;
                case TutorialStation.Dialogue:
                    // Старые сохранения открывали диалог сразу, без постановки.
                    if(level!="begin" || CampaignMeeting.Find(state,level) is {tick:not TutorialStation.Ready})return false;
                    state.objectives.TryAdd("toExit",new());
                    break;
                case TunnelLesson.Jump:case TunnelLesson.Exit:
                    if(level!="begin" || !TunnelLesson.Finish(state,dialogue,catalog,levelTime,out xp))return false;
                    break;
                case "plantNio":case "velvetDial1":case "velvetDial2":break;
                case "nioDial1":
                    if(!state.Done("storyMain",3))return false;
                    state.objectives["storyMain"].Add(4);
                    break;
                case "storyDial2":
                    if(!state.Done("storyMain",4))return false;
                    state.objectives["storyMain"].Add(5);
                    state.completed.Add("storyMain");
                    xp=catalog.quests["storyMain"].xp;
                    state.objectives.TryAdd("storyStable",new());
                    break;
                case "vendor_bar_stable":
                    state.objectives["storyStable"].Add(1);
                    break;
                case CampDialogue.ZebraIntro:case CampDialogue.ZebraEnding:
                    if(level!=CraftingStation.ZambeziLevel || CampDialogue.Zambezi(state)!=dialogue)return false;
                    break;
                case string topic when CampDialogue.Optional(topic):
                    if(level!="hub")return false;
                    break;
                case CampDialogue.Clue:
                    if(level!="hub" || !state.conversations.Contains("velvetDial2"))return false;
                    state.objectives["storyFind"].Add(1);
                    xp=3000;
                    break;
                case CampaignSearch.SharpDialogue:
                    if(level!=CampaignSearch.SharpLevel)return false;
                    break;
                case "stableDialKogit":break;
                case "storyDial3":
                    if(!state.Done("storyStable",3))return false;
                    state.objectives["storyStable"].Add(4);
                    state.completed.Add("storyStable");
                    xp=catalog.quests["storyStable"].xp;
                    state.objectives.TryAdd("storyMeet",new());
                    break;
                case "meetDial1":
                    if(!state.Done("storyMeet",1))return false;
                    break;
                case "meetDial2":
                    if(!state.conversations.Contains("meetDial1"))return false;
                    // The robot has already been destroyed. Handing it the item is impossible.
                    state.objectives["storyMeet"].Add(3);
                    state.completed.Add("storyMeet");
                    xp=catalog.quests["storyMeet"].xp;
                    state.objectives.TryAdd("storyMane",new());
                    break;
                case "vendor_bar_mane":
                    state.objectives["storyMane"].Add(1);
                    break;
                case "maneMtn":
                case "sewerNextLevel":
                case "stableNextLevel":
                case "stableNextLevel2":
                case "canterNextLevel":
                    break;
                case "maneNextLevel":
                    if(!state.Done("storyMane",1))return false;
                    state.objectives["storyMane"].Add(2);
                    break;
                case "dialAlicorn1":
                    if(!state.Done("storyMane",2))return false;
                    // Older saves can have a pending dialogue without a timed opening.
                    if(!state.Done("storyMane",3))state.objectives["storyMane"].Add(3);
                    break;
                case "dialAlicorn2":
                    if(!state.Done("storyMane",3))return false;
                    state.objectives["storyMane"].Add(4);
                    break;
                case "maneDialAmul":
                    state.completed.Add("storyMane");
                    xp=catalog.quests["storyMane"].xp;
                    state.objectives.TryAdd("storyCanter",new());
                    break;
                case ZebraEncounter.Welcome:
                    if(level!=ZebraEncounter.Village)return false;
                    break;
                case ZebraEncounter.Dialogue:
                case CampaignRoute.MilitaryDeparture:
                    break;
                case "dialCanter1":
                    state.objectives["storyCanter"].Add(1);
                    break;
                case "dialCanter3":
                    if(!state.Done("storyCanter",1))return false;
                    state.objectives["storyCanter"].Add(2);
                    break;
                case Transmitter.Intro:
                    if(level!=Transmitter.IntroLevel || CampaignMeeting.Find(state,level)==null)return false;
                    break;
                case "dialCanter5":
                    if(!state.Done("storyCanter",2))return false;
                    break;
                case "dialMinst1":
                    if(!state.Done("storyCanter",3))return false;
                    break;
                case "dialMinst2":
                    state.completed.Add("storyCanter");
                    xp=catalog.quests["storyCanter"].xp;
                    state.objectives.TryAdd("storyHome",new());
                    break;
                case "dialMinst3":
                    if(!state.completed.Contains("storyCanter"))return false;
                    state.objectives["storyHome"].Add(1);
                    state.objectives.TryAdd("storyRanger",new());
                    break;
                case "dialRanger1":
                    if(!state.Done("storyHome",1))return false;
                    state.objectives["storyRanger"].Add(1);
                    break;
                case PowerArmorOrder.Report:
                    if(!PowerArmorOrder.Finish(state,catalog))return false;
                    break;
                case PowerArmorOrder.Offer:
                    state.objectives.TryAdd(PowerArmorOrder.Id,new());
                    state.objectives["storyRanger"].Add(8);
                    break;
                case "dialRanger2":case "dialRanger3":case "dialRanger4":case "dialRanger6":case "termTextBunker":break;
                case "dialRanger5":
                    state.objectives["storyRanger"].Add(4);
                    break;
                case "dialRanger9":
                    if(!state.Done("storyRanger",4))return false;
                    state.objectives["storyRanger"].Add(7);
                    state.objectives.TryAdd("storyHelpCovert",new());
                    break;
                case "dialRanger7":
                    state.objectives["storyRanger"].Add(5);
                    break;
                case "dialRanger8":
                    state.objectives["storyRanger"].Add(6);
                    state.completed.Add("storyRanger");
                    xp=catalog.quests["storyRanger"].xp;
                    state.objectives.TryAdd("storyHelpCamp",new());
                    break;
                case "plantNextLevel":
                    if(!state.Done("storyMain",1))return false;
                    state.objectives["storyMain"].Add(2);
                    break;
                case "storyDial1":
                    state.objectives.TryAdd("storyContact",new());
                    state.objectives.TryAdd("storyFind",new());
                    state.objectives.TryAdd("storyMain",new());
                    break;
                case "vendor_cook_hi":case "vendor_maps_key":case "dialEnd_vendor_bar":
                case "dialCalam3":case "dialCalam4":case "dialCalam5":
                    if(level!=CampRooms.Bar)return false;
                    break;
                case "rblDialM":
                    state.objectives["storyContact"].Add(1);
                    break;
                case "vendor_bar_hi":
                    xp=catalog.quests["storyContact"].xp;
                    state.objectives["storyContact"].Add(2);
                    state.completed.Add("storyContact");
                    break;
                case "vendor_bar_task":
                    state.objectives["storyMain"].Add(1);
                    break;
                default:
                    if(!CampaignOrders.Finish(state,dialogue,catalog) && !LostPistol.Finish(state,dialogue,catalog) && !Hydroponics.Finish(state,dialogue,catalog) &&
                        !CampaignPatient.Finish(state,dialogue,catalog,out xp) &&
                        !CampaignAllies.Finish(state,dialogue,catalog,out xp) &&
                        !CampaignEnclave.Finish(state,dialogue,catalog,out xp,level,levelTime,visitor) &&
                        !CampaignStorm.Finish(state,dialogue,catalog,out xp) &&
                        !CampaignFinal.Finish(state,dialogue,catalog,out xp) &&
                        !CampaignSearch.Finish(state,dialogue,catalog,out xp))return false;
                    break;
            }
            // Older saves can have the dialogue pending without a pre-dialogue timer.
            if(dialogue==ThunderBoarding.Dialogue)
                state.boarding=ThunderBoarding.Start(ThunderBoarding.Phase.Pulling,levelTime);
            if(dialogue==EnclavePostState.Dialogue)
            {
                if(level!=EnclavePostState.Level || !levelTime.HasValue || !double.IsFinite(levelTime.Value) || levelTime.Value<0)
                    throw new System.InvalidOperationException("Для встречи с охраной Анклава нужны часы поста.");
                (state.post??=new EnclavePostState()).dialogueEnded=levelTime;
            }
            bool interlude=MentorVisit.BeginInterlude(state,level,dialogue,levelTime);
            state.pending.Remove(level);
            if(!interlude && (CampaignMeeting.Dialogue(level)==dialogue ||
                level==MentorVisit.Level && dialogue==MentorVisit.Second))state.meetings?.Remove(level);
            if(!Repeatable(dialogue))state.conversations.Add(dialogue);
            return true;
        }
    }
}
