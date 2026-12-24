using System;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    public enum TurretControl { Normal, Offline, Allied }
    public enum PanelKind { Alarm, Cell, Robots, Locks, Data, Trigger, TrialHelp, Lift, Conversation, Pulse, Captive, DarkSphere, RetreatingSafe, Phoenix, Checkpoint }
    [Serializable] public sealed class PanelState
    {
        public int attempts;
        public int? remaining;
        public bool resolved,allied;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public float? lockHealth;
    }

    public sealed class FactoryPanel
    {
        public readonly string id,level;
        public readonly Rect area;
        public readonly PanelKind kind;
        public string LiftNumber {get;}
        public string Dialogue {get;}
        readonly double actionDuration;
        internal (string id,bool container,Vector2 feet) perch {get;private set;}
        internal static FactoryPanel ForPhoenix(string level,string id,bool container,Vector2 feet)=>
            new FactoryPanel(PhoenixFriendship.Prefix+id,level,new Rect(feet.x-.38f,feet.y,.76f,.76f),null,1,PanelKind.Phoenix)
                {perch=(id,container,feet)};
        internal const string CoreReport="coreDialOpen";
        private string[] reportFields;
        internal static FactoryPanel ForCoreReport(string id,Rect area,double duration,string[] targets)=>
            new FactoryPanel(id,"core",area,CoreReport,duration) {reportFields=targets};

        internal static FactoryPanel ForCampInspection(string id,string level,Rect area,double duration)=>
            new FactoryPanel(id,level,area,CampaignSearch.CampInspection,duration);

        internal static FactoryPanel ForPulse(string id,string level,Rect area,double duration,string[] targets)=>
            new FactoryPanel(id,level,area,null,duration,PanelKind.Pulse) {reportFields=targets};

        // The switch remains usable. Its counter rejects a replay without consuming the sphere.
        internal bool BindSphere(WorldState world,ActorState actor,RoomLayout room)
        {
            if(kind!=PanelKind.DarkSphere || !actor.player || !Available(world,actor,room))return false;
            if(!world.factoryPanels.TryGetValue(id,out var state))state=new PanelState();
            if(state.attempts==int.MaxValue)return false;
            CurseEffects.Bind(actor,area.center);
            state.attempts++;
            world.factoryPanels[id]=state;
            actor.revision++;
            WorldChanges.Mark(world,actor);
            return true;
        }

        internal bool Discharge(WorldState world,ActorState actor,RoomLayout room)
        {
            if(kind!=PanelKind.Pulse || !Available(world,actor,room))return false;
            var gates=ResolveFields(world,level,reportFields);
            if(Array.Exists(gates,d=>d.Destroyed || d.open || d.trialSealed) ||
                !InventoryJournal.Consume(actor,HubTrade.PulseBomb,1,"empbomb"))return false;
            world.factoryPanels[id]=new PanelState{attempts=1,resolved=true};
            OpenFields(world,gates);
            actor.revision++;
            WorldChanges.Mark(world,actor);
            return true;
        }

        public static FactoryPanel ForConversation(string id,string level,Rect area,string script,double duration=0)
        {
            string dialogue=(WorldFactories.BaseRegion(level),script) switch
            {
                ("bunker",BunkerEncounter.Notice)=>BunkerEncounter.Notice,
                ("hub",_) when CampDialogue.Contact(script)=>script,
                (CampRooms.Bar,_) when CampRooms.Contact(script)=>script,
                ("surf","calam")=>"dialCalam2",
                ("pis",_)=>CampaignFinal.SurfaceContact(level,script),
                (MentorVisit.Level or GraveOpening.Level,_)=>PiConversations.Dialogue(level,script),
                (ZebraEncounter.Village,ZebraEncounter.Guide)=>ZebraEncounter.Welcome,
                (ObserverDeparture.Level,ObserverDeparture.Npc)=>ObserverDeparture.First,
                ("covert",CampaignPatient.Contact)=>CampaignPatient.Contact,
                ("covert","velvet")=>CampaignPatient.Report,
                (CraftingStation.ZambeziLevel,CraftingStation.Zambezi)=>CraftingStation.Zambezi,
                ("src","steel")=>Hydroponics.Offer,
                ("src","vendor_sr")=>Hydroponics.Report,
                ("garages","brspr")=>"meetDial2",
                ("workshop","helpCampOk")=>"dialHelpCamp3",
                ("art","fortRocks2")=>"dialStorm3",
                _=>null
            };
            return dialogue==null?null:new FactoryPanel(id,level,area,dialogue,duration);
        }

        private FactoryPanel(string id,string level,Rect area,string dialogue,double duration,PanelKind kind=PanelKind.Conversation)
            :this(id,level,area,kind) { Dialogue=dialogue;actionDuration=duration; }

        private bool CanRead(CampaignState state,ActorState actor)
        {
            if(state==null || CampaignProgress.DialogueBusy(state,level))return false;
            if(level=="pis")return CampaignFinal.SurfaceTopic(state,Dialogue)!=null;
            if(state.conversations.Contains(Dialogue) && !(Dialogue==Hydroponics.Report && RangerOrders.CanCollect(state)))return false;
            return Dialogue switch
            {
                _ when level=="hub"=>CampDialogue.Next(state,Dialogue,actor)!=null,
                CraftingStation.Zambezi=>CampDialogue.Zambezi(state)!=null,
                _ when level==CampRooms.Bar=>CampRooms.NextDialogue(state,Dialogue,actor.progression)!=null,
                _ when level is MentorVisit.Level or GraveOpening.Level=>PiConversations.CanStart(state,level,Dialogue),
                CoreReport or BunkerEncounter.Notice=>true,
                CampaignSearch.CampInspection=>CampaignSearch.CanDiscover(state,Dialogue),
                ZebraEncounter.Welcome=>ZebraEncounter.Visible(state,ZebraEncounter.Guide),
                ObserverDeparture.First=>ObserverDeparture.Offered(state),
                "dialCalam2"=>state.rescue?.landed==true,
                CampaignPatient.Contact=>CampaignPatient.CanVisit(state),
                CampaignPatient.Report=>state.patientRecovered && !state.completed.Contains(CampaignPatient.Id),
                Hydroponics.Offer=>true,
                Hydroponics.Report=>Hydroponics.CanReport(state) || RangerOrders.CanCollect(state),
                "meetDial2"=>state.conversations.Contains("meetDial1") && state.Done("storyMeet",1),
                "dialHelpCamp3"=>state.conversations.Contains("dialHelpCamp2"),
                "dialStorm3"=>CampaignStorm.CanEnter(state,Dialogue),
                _=>false
            };
        }

        // Progress lives in the shared journal. A read does not spend a hacking attempt.
        internal bool BeginConversation(WorldState world,ActorState actor,RoomLayout room)
        {
            if(kind!=PanelKind.Conversation || !Available(world,actor,room))return false;
            if(Dialogue==Hydroponics.Report && RangerOrders.CanCollect(world.campaign))
                return world.campaign.pending.TryAdd(level,RangerOrders.Pickup);
            if(level=="pis")return world.campaign.pending.TryAdd(level,CampaignFinal.SurfaceTopic(world.campaign,Dialogue));
            if(level=="hub")return CampDialogue.Ask(world.campaign,Dialogue,actor);
            if(Dialogue==CraftingStation.Zambezi)return world.campaign.pending.TryAdd(level,CampDialogue.Zambezi(world.campaign));
            if(level==CampRooms.Bar)return CampRooms.Ask(world.campaign,Dialogue,actor.progression);
            if(Dialogue==CampaignPatient.Contact)return CampaignPatient.Visit(world,actor);
            var targets=reportFields==null?null:ResolveFields(world,level,reportFields);
            if(!world.campaign.pending.TryAdd(level,Dialogue))return false;
            if(targets!=null)OpenFields(world,targets);
            return true;
        }

        internal static DoorState[] ResolveFields(WorldState world,string level,string[] keys)=>
            Array.ConvertAll(keys,key=>world.FindDoor(key) is { } door && door.level==level?door:
                throw new InvalidOperationException($"На уровне {level} отсутствует поле {key}"));

        internal static void OpenFields(WorldState world,DoorState[] doors)
        {
            foreach(var door in doors)
            {
                if(door.Destroyed || door.open || door.trialSealed)continue;
                if(door.skillLock!=null)door.skillLock.unlocked=true;
                door.open=true;
                door.revision++;
                WorldChanges.Mark(world,door);
            }
        }

        private readonly string requiredHazard;
        private readonly int difficulty,masterRank;
        private readonly int? attempts;
        private readonly DoorState door;
        private readonly ContainerState box;
        public FactoryPanel Alarm {get;}
        private readonly string protectedTerminal;
        public bool Attached=>door!=null || box!=null || protectedTerminal!=null;
        private FactoryPanel(FactoryPanel terminal,int alarmLevel)
            :this(terminal.id+":alarm",terminal.level,terminal.area,PanelKind.Alarm,alarmLevel)
            =>protectedTerminal=terminal.id;
        public static string SignalText()=>Content.GameLocalization.Text("gui:signal[0]/n[0]","Сигнализация",nameof(FactoryPanel));
        public FactoryPanel(DoorState target):this(target.id,target.level,target.InteractionBounds,PanelKind.Alarm)=>door=target;
        public FactoryPanel(ContainerState target):this(target.id,target.level,((InventorySource)target).Bounds,PanelKind.Alarm)=>box=target;
        public static bool InformationLock(ContainerState box)=>box is {definition:"term3",trialSealed:false,AlarmArmed:false} &&
            LockSkillRules.IsLocked(box) && LockSkillRules.Type(box)==LockSkillRules.Electronic;
        private readonly bool information;
        private FactoryPanel(ContainerState target,int difficulty):this(target.id,target.level,
            ((InventorySource)target).Bounds,PanelKind.Data,difficulty,LockSkillRules.MasterRank(target))=>information=true;
        public static FactoryPanel Information(ContainerState target)=>new FactoryPanel(target,target.lockLevel);
        public static FactoryPanel AttachedTo(WorldState world,string level,string id)
        {
            var door=world.doors.Find(d=>d.id==id && d.level==level && d.alarmLevel>0 && d.CanInteract && !d.open);
            if(door!=null) return new FactoryPanel(door);
            var box=world.containers.Find(b=>b.id==id && b.level==level && b.AlarmArmed);
            return box==null?null:new FactoryPanel(box);
        }
        public void ClearProtection(WorldState world)
        {
            if(door!=null)
            {
                door.alarmLevel=0;
                door.revision++;
                WorldChanges.Mark(world,door);
            }
            if(box!=null)
            {
                box.mineLevel=0;
                WorldChanges.Mark(world,box);
            }
        }
        private readonly FactoryPanel withKey;
        internal FactoryPanel ForWorld(WorldState world)=>withKey!=null &&
            (kind==PanelKind.Captive?world.campaign?.raiderKey==true:CampaignKeys.EnclaveAccess(world))?withKey:this;

        public FactoryPanel(string id,string level,Rect area,PanelKind kind,int? difficulty=null,int masterRank=0,int? attempts=null,string requiredHazard=null,int alarmLevel=0,string liftNumber=null,bool enclaveKey=false)
        {
            LiftNumber=liftNumber;this.id=id;this.level=level;this.area=area;this.kind=kind;
            this.difficulty=difficulty??(kind==PanelKind.Robots?3:2);
            if(enclaveKey || kind==PanelKind.Captive && this.difficulty>0)withKey=new FactoryPanel(id,level,area,kind,0);
            if(alarmLevel>0) Alarm=new FactoryPanel(this,alarmLevel);
            this.masterRank=masterRank;this.attempts=attempts;this.requiredHazard=requiredHazard;
        }

        public static bool Expert(ActorState actor)=>actor.progression!=null &&
            actor.progression.perks.TryGetValue("security",out int rank) && rank>0;

        internal bool Mechanical=>kind is PanelKind.Captive or PanelKind.Checkpoint;
        internal int LockKind=>Mechanical?LockSkillRules.Mechanical:LockSkillRules.Electronic;
        internal int Difficulty=>difficulty;
        internal bool NeedsQuickTool(CharacterProgression progress)=>kind is not (PanelKind.Lift or PanelKind.Conversation or PanelKind.Pulse or PanelKind.Phoenix) && RequiresHold &&
            LockTools.NeedsQuickTool(LockKind,difficulty,masterRank,progress);
        // Interact clears both the lock and the mine for lock="0".
        public bool OpenTerminal=>kind is PanelKind.Data or PanelKind.Locks && !Attached && difficulty==0 && masterRank==0;
        public bool RequiresHold=>Mechanical && difficulty>0 || actionDuration>0 || kind is PanelKind.Lift or PanelKind.Cell or PanelKind.Robots ||
            kind is PanelKind.Data or PanelKind.Locks && !OpenTerminal;
        public double HoldSeconds(ActorState actor)=>!RequiresHold?0:actionDuration>0?actionDuration:
            LockSkillRules.AttemptRating(LockKind,actor.progression)>difficulty ? .6 : 1;
        public bool AcceptsDuration(ActorState actor,double seconds)=>
            double.IsFinite(seconds) && seconds>=HoldSeconds(actor);

        public bool Available(WorldState world,ActorState actor,RoomLayout room)
        {
            if(actor.level!=level || actor.down || actor.health<=0 || room==null) return false;
            if(kind==PanelKind.Phoenix && (RatForm.Active(actor) || !PhoenixFriendship.Visible(world,this) ||
                CampaignProgress.DialogueBusy(world.campaign,level)))return false;
            if(kind==PanelKind.RetreatingSafe && (RatForm.Active(actor) || !AwaySafe.Ready(world,level,id)))return false;
            if(kind==PanelKind.Checkpoint && (world.campaign==null || RatForm.Active(actor)))return false;
            if(kind==PanelKind.Captive && (RatForm.Active(actor) || !CampaignCaptives.Available(world.campaign,id)))return false;
            if(kind is PanelKind.Pulse or PanelKind.DarkSphere && (world.campaign==null || RatForm.Active(actor)))return false;
            if(kind==PanelKind.Conversation && (RatForm.Active(actor) || !CanRead(world.campaign,actor)))return false;
            // An already completed terminal in an older save must never re-arm.
            if(protectedTerminal!=null && world.factoryPanels.TryGetValue(protectedTerminal,out var terminal) && terminal.resolved) return false;
            if(Alarm!=null && !(world.factoryPanels.TryGetValue(Alarm.id,out var guard) && guard.resolved) &&
                !(world.factoryPanels.TryGetValue(id,out var prior) && prior.resolved)) return false;
            if(door!=null)
            {
                if(door.alarmLevel<=0 || !door.CanInteract || door.open || door.DistanceTo(actor.Position)>2) return false;
            }
            else if(box!=null)
            {
                if(!box.AlarmArmed || (actor.Position-box.Position).sqrMagnitude>4f) return false;
            }
            else if(kind is PanelKind.DarkSphere or PanelKind.Phoenix or PanelKind.Trigger)
            {
                // World.actionDist = 200² source pixels, measured between the two bases.
                if((actor.Position-new Vector2(area.center.x,area.yMin)).sqrMagnitude>16f)return false;
            }
            else if((actor.BodyPosition-area.center).sqrMagnitude>4f) return false;
            if(kind==PanelKind.Lift && LiftAccess.Granted(world,actor,id))return false;
            if(!information && world.factoryPanels.TryGetValue(id,out var state) && state.resolved &&
                !(kind==PanelKind.Robots && !state.allied && Expert(actor))) return false;
            if(kind==PanelKind.Alarm && world.factorySignals.Exists(s=>s.id==id) ||
                kind==PanelKind.Cell && world.contentPatches.Contains(id)) return false;
            if(requiredHazard!=null && !world.hazards.Exists(h=>h.id==requiredHazard && h.level==level))return false;
            var start=actor.BodyPosition+Vector2.up*.55f;
            var end=area.center;
            if(door!=null)
            {
                var bounds=door.Bounds;
                end=new Vector2(Mathf.Clamp(start.x,bounds.xMin,bounds.xMax),Mathf.Clamp(start.y,bounds.yMin,bounds.yMax));
                end=Vector2.MoveTowards(end,start,.02f);
            }
            return RoomVisibility.Clear(room,start,end);
        }

        public enum Result { Success, Retry, Triggered, Locked }
        public Result Attempt(PanelState state,ActorState actor,System.Random rolls,bool usedTool=false)
        {
            if(kind is PanelKind.TrialHelp or PanelKind.Conversation or PanelKind.Pulse or PanelKind.DarkSphere or PanelKind.RetreatingSafe or PanelKind.Phoenix || kind==PanelKind.Lift && (state.resolved || usedTool ||
                !LiftAccess.CanHack(actor,level)))return Result.Locked;
            if(kind==PanelKind.Alarm)
            {
                int gap=(door?.alarmLevel??box?.mineLevel??(protectedTerminal!=null?difficulty:1))-(1+Content.ProgressionCatalog.Original.SkillRank(actor.progression,"sneak"));
                var outcome=Disarm(gap,rolls);
                if(outcome==Result.Triggered && Attached) state.resolved=true;
                if(outcome!=Result.Success) return outcome;
            }
            else if(Mechanical)
            {
                if(state.resolved)return Result.Locked;
                if(difficulty>0 && !usedTool)
                {
                    if(state.lockHealth==0 || !LockSkillRules.HasTool(actor,LockKind))return Result.Locked;
                    double chance=LockSkillRules.SuccessChance(LockKind,difficulty,masterRank,actor.progression);
                    if(chance<=0)return Result.Locked;
                    if(rolls.NextDouble()>=chance)return Result.Retry;
                }
            }
            else if(kind!=PanelKind.Trigger && !OpenTerminal && !state.resolved && !usedTool)
            {
                if(state.remaining==0) return Result.Locked;
                double chance=LockSkillRules.SuccessChance(LockSkillRules.Electronic,difficulty,masterRank,actor.progression);
                if(rolls.NextDouble()>=chance)
                {
                    state.remaining=LockSkillRules.RemainingAfterHackFailure(actor.progression,state.remaining??attempts);
                    return Result.Retry;
                }
            }
            state.resolved=true;
            state.allied=kind==PanelKind.Robots && Expert(actor);
            return Result.Success;
        }
        public static Result Disarm(int gap,System.Random rolls)
        {
            if(gap>0 && rolls.NextDouble()<(gap+1)*.15) return Result.Triggered;
            return rolls.NextDouble()<(gap+2)*.2?Result.Retry:Result.Success;
        }
    }
}
