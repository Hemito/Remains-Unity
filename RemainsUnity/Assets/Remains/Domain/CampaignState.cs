using System;
using System.Collections.Generic;
using Remains.Serialization;

namespace Remains.Domain
{
    public enum WorldMode { FreePlay, OriginalStory, StorySkipIntro }

    // Absence of the campaign section preserves the exact pre-campaign save format.
    [Serializable]
    public sealed class CampaignState : ExtensibleState
    {
        public int version=1;
        public bool training;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string,CampaignCheckpoints> checkpoints;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string,TunnelFlashlight> tunnelFlashlights;
        // Null preserves the personal hand-in for worlds created before the shared tutorial quest.
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? tutorialGears;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool tunnelChargeDestroyed;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool firstRaiderSpotted;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool firstRaiderKilled;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool fallsGateBypassed;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool workshopBypassed;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool workshopResupplied;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public FallsAlarmState fallsAlarm;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public EnclavePostState post;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string,CampaignMeeting> meetings;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public TunnelLesson lesson;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int reputation;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool catacombKey;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool raiderKey;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<string> freedCaptives;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public CryoTrial cryo;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public PhoenixFriendship phoenix;
        public Dictionary<string,string> pending=new();
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string,string> evidence;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string,int> huntTargets;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<string> fortPotionRecipients;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<string> suitRecipients;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public SurfaceRescue rescue;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public ObserverDeparture departure;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public CouncilVisit council;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public ThunderBoarding boarding;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool descending;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public DroneBattle droneBattle;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int thunderEscorts;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public UltraOrdnance ultraOrdnance;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public MinistrySummons summons;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public AlicornBlades blades;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public AlicornGrip grip;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string,GuardTelekinesis> guardMagic;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public MinistryGlyphs curses;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public EnclaveBattle enclaveBattle;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int bunkerEntries;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int bunkerPassed;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool powerArmorSale;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool sapperArmorSale;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool patientRecovered;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool paintKeyReady;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool enclaveArmorReady;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<string> resupplied;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<string> plantSupplyAttempts;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int vendorRefills;
        // A party wipe still brings everyone to the camp. The map then offers
        // the unfinished leg of the introduction instead of silently skipping it.
        internal bool TunnelsComplete=>lesson?.dialogue!=TunnelLesson.Exit && completed.Contains("toExit") && conversations.Contains("storyDial1");
        public string TrainingDestination()
        {
            if(!training || conversations.Contains("dialCalam2"))return null;
            return TunnelsComplete?"surf":"begin";
        }
        public static string EntryLevel(WorldState world)
        {
            if(world.campaign?.training!=true)return "hub";
            var player=world.actors.Find(actor=>actor.player && WorldFactories.IsTraining(actor.level));
            if(player!=null)return player.level;
            return world.actors.Exists(actor=>actor.player)?"hub":"begin";
        }
        public List<string> conversations=new();
        public Dictionary<string,List<int>> objectives=new();
        // Partial hand-ins only. A finished line is represented exclusively by its objective.
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string,Dictionary<int,int>> deliveries;
        public List<string> completed=new();
        public bool Done(string quest,int number)=>objectives.TryGetValue(quest,out var steps) && steps.Contains(number);

        public void Validate()
        {
            if(version!=1 || pending==null || conversations==null || objectives==null || completed==null ||
               conversations.Exists(string.IsNullOrEmpty) || new HashSet<string>(conversations).Count!=conversations.Count)
                throw new System.IO.InvalidDataException("Повреждён прогресс кампании или неизвестна версия "+version);
            if(bunkerEntries<0 || bunkerEntries>WorldFactories.MaxIndex+1)
                throw new System.IO.InvalidDataException("Некорректный номер похода в бункер "+bunkerEntries);
            if(bunkerPassed<0 || bunkerPassed>bunkerEntries || powerArmorSale && !completed.Contains(PowerArmorOrder.Id) ||
                sapperArmorSale && !completed.Contains(CampaignOrders.SapperQuest))
                throw new System.IO.InvalidDataException("Повреждено прохождение бункера или состояние заказа броннику.");
            if(vendorRefills<0 || plantSupplyAttempts!=null &&
                (plantSupplyAttempts.Exists(id=>!WorldFactories.IsPlantExit(id)) ||
                 new HashSet<string>(plantSupplyAttempts).Count!=plantSupplyAttempts.Count))
                throw new System.IO.InvalidDataException("Повреждён журнал пополнения запасов завода.");
            if(resupplied!=null && (resupplied.Exists(id=>id!="factory:0" && !WorldFactories.HasStages(WorldFactories.BaseRegion(id))) ||
                new HashSet<string>(resupplied).Count!=resupplied.Count))
                throw new System.IO.InvalidDataException("Повреждён список участков пополнения запасов.");
            summons?.Validate();
            blades?.Validate();
            grip?.ValidateBoss(AlicornFight.Story);
            if(guardMagic!=null)foreach(var pair in guardMagic)
                (pair.Value??throw new System.IO.InvalidDataException("Нет магии охраны "+pair.Key)).Validate(pair.Key);
            CampaignCheckpoints.Validate(this);
            GearHunt.Validate(this);
            CampaignCaptives.Validate(this);
            fallsAlarm?.Validate();
            post?.Validate(this);
            CampaignMeeting.Validate(this);
            lesson?.Validate(this);
            PhoenixFriendship.Validate(this);
            if((cryo!=null)!=objectives.ContainsKey(CryoTrial.Id))
                throw new System.IO.InvalidDataException("Нет данных испытания криооружия.");
            cryo?.Validate(this);
            curses?.Validate();
            rescue?.Validate(this);
            departure?.Validate(this);
            council?.Validate(this);
            boarding?.Validate(this);
            if(descending && !CampaignFinal.AtDescent(this))
                throw new System.IO.InvalidDataException("Падение Тандерхеда вне финальной сцены.");
            if((firstRaiderKilled || firstRaiderSpotted) && !training ||
                conversations.Contains(SurfaceIntroduction.Hello) && !firstRaiderSpotted ||
                conversations.Contains(SurfaceIntroduction.Kill) && !firstRaiderKilled)
                throw new System.IO.InvalidDataException("Повреждена встреча с первой рейдершей.");
            if(suitRecipients!=null && (!conversations.Contains("alicornArmor") ||
                suitRecipients.Exists(string.IsNullOrEmpty) ||
                new HashSet<string>(suitRecipients).Count!=suitRecipients.Count))
                throw new System.IO.InvalidDataException("Повреждён список получателей брони аликорна.");
            if(fortPotionRecipients!=null && (!conversations.Contains("dialStorm2") ||
                fortPotionRecipients.Exists(string.IsNullOrEmpty) ||
                new HashSet<string>(fortPotionRecipients).Count!=fortPotionRecipients.Count))
                throw new System.IO.InvalidDataException("Повреждён список получателей зелья в форте Рокс.");
            if(evidence!=null)
                foreach(var clue in evidence)
                    if(clue.Key is not ("velvetDial6" or "slNote1" or "slNote2") ||
                        string.IsNullOrEmpty(clue.Value) || conversations.Contains(clue.Key) || !objectives.ContainsKey(CampaignSearch.Quest))
                        throw new System.IO.InvalidDataException("Некорректная сюжетная находка "+clue.Key);
            foreach(var pair in pending)
                if(string.IsNullOrEmpty(pair.Key) || string.IsNullOrEmpty(pair.Value) || conversations.Contains(pair.Value))
                    throw new System.IO.InvalidDataException("Повреждён ожидающий диалог "+pair.Key);
            if(completed.Exists(id=>string.IsNullOrEmpty(id) || !objectives.ContainsKey(id)) ||
                new HashSet<string>(completed).Count!=completed.Count)
                throw new System.IO.InvalidDataException("Повреждён список завершённых заданий.");
            if(paintKeyReady && !completed.Contains(CampaignOrders.Paints) ||
                !paintKeyReady && (conversations.Contains(CampaignOrders.PaintPickup) || pending.ContainsValue(CampaignOrders.PaintPickup)))
                throw new System.IO.InvalidDataException("Выдача ключа от подсобки без завершения заказа красок и пополнения запасов.");
            if(enclaveArmorReady && !completed.Contains(RangerOrders.Suit) || conversations.Contains(RangerOrders.Pickup) && !enclaveArmorReady)
                throw new System.IO.InvalidDataException("Выдача брони Анклава без заказа у Амаранты.");
            if(patientRecovered && !Done(CampaignPatient.Id,3) || Done(CampaignPatient.Id,3) && !Done(CampaignPatient.Id,2) ||
                Done(CampaignPatient.Id,2) && !Done(CampaignPatient.Id,1) || completed.Contains(CampaignPatient.Id) && !patientRecovered)
                throw new System.IO.InvalidDataException("Неверная последовательность лечения Зиры.");
            if(huntTargets!=null)CampaignHunts.ValidateCounts(this);
            if(deliveries!=null)
                foreach(var (id,lines) in deliveries)
                {
                    if(!objectives.ContainsKey(id) || completed.Contains(id) || lines==null)
                        throw new System.IO.InvalidDataException("Поставка без открытого заказа "+id);
                    foreach(var (line,count) in lines)
                        if(line<=0 || count<=0 || Done(id,line))
                            throw new System.IO.InvalidDataException($"Некорректная поставка {id}, этап {line}, количество {count}.");
                }
            foreach(var objective in objectives)
                if(objective.Value==null || objective.Value.Exists(x=>x<=0) ||
                   new HashSet<int>(objective.Value).Count!=objective.Value.Count)
                    throw new System.IO.InvalidDataException("Повреждены этапы задания "+objective.Key);
        }
    }
}
