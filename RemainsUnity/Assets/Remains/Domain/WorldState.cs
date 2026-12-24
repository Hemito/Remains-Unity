using System;
using System.Collections.Generic;
using UnityEngine;
using Remains.Serialization;
using JsonUtility=Remains.Serialization.StateJson;

namespace Remains.Domain
{
    [Serializable]
    public sealed class ItemStack : ExtensibleState
    {
        public string id;
        public string definition;
        public int count;
        public WeaponItemState weaponState;
        // Null denotes factory condition. -1 denotes a broken piece removed from its slot.
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? armorDurability;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int armorRepairRevision;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int armorGrade;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string requiredLootPerk;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string requiredLootItem;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int requiredLootPerkRank;
        public ItemStack Copy()=>StateJson.Copy(this);
        public ItemStack ReservedCopy(int quantity)
        {
            if(quantity<=0 || quantity>count) throw new ArgumentOutOfRangeException(nameof(quantity));
            if(weaponState!=null && (count!=1 || quantity!=1))
                throw new InvalidOperationException($"Оружие нельзя разделить: item={id}, definition={definition}, count={count}, quantity={quantity}.");
            var result=Copy();result.count=quantity;
            if(quantity<count)
            {
                result.id=Guid.NewGuid().ToString("N");
                // In a legacy stack the leading piece is worn; a partial transfer takes spare pieces.
                result.armorDurability=null;result.armorRepairRevision=0;result.armorGrade=0;
            }
            return result;
        }
    }

    [Serializable]
    public sealed class ActorState : ExtensibleState
    {
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public NpcOrders orders;
        public FactoryEnemyScaleState factoryEnemy;
        public Remains.Content.ContentManifest weaponContent;
        public List<Remains.Content.ContentManifest> weaponContentHistory=new();
        public string id;
        public string character;
        public CharacterAppearance appearance;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public CharacterProgression progression;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string fatalCryoWeapon;
        [System.Runtime.Serialization.OnDeserialized]
        internal void BindInventory(System.Runtime.Serialization.StreamingContext context)=>CarriedItems.Bind(this);
        public OrganHealth organs;
        public long hydraPulses;
        public float? actionPoints;
        public string owner;
        public string target;
        public TurretControl turretControl;
        public NpcPerceptionMemory perception=new();
        public NpcCreatureState creature;   // family AI of an original creature (null for other actors)
        public string level = "factory:0";
        public string anatomy = "pony";
        public string actorType = "pony";
        public int generation;
        public int lifecycleSequence;
        public long revision;
        public bool player;
        public bool connected;
        // Version 0 saves conflated loss of connection with gameplay knockdown.
        public int controlStateVersion;
        public bool down;
        public bool climbing;
        public bool crouched;
        // The bed it lies on (RoomLayout.beds id) and how (BedRest.Belly/Back); empty when not resting.
        public string rest,restPose;
        // Burning (FireRules: dop igni): on this level until burnUntil (its level time), burnDamage at every burnNext.
        public string acidLevel;
        public int acidPulses;
        public string pulseDamageType;
        public double acidNext;
        public float acidDamage;
        public string burnLevel;public double burnUntil,burnNext;public float burnDamage;
        public int holdEpoch;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int throwEpoch;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public ThrownBodyImpact throwImpact;
        public float levitationResistanceSeconds;
        public bool levitationRecovering;
        public ActorHoldState hold;
        [NonSerialized] public float crouchPressSeconds;
        [NonSerialized] public bool crouchPressConsumed;
        public float jumpSupportRemaining;
        public float stamina=1;
        public bool staminaExhausted;
        public float dashCooldown;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public float teleportCooldown;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public float shieldHealth;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public float shieldCooldown;
        [NonSerialized] public bool spendingMovementMana;
        public double staminaCombatUntil;
        public string staminaCombatLevel;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool airJumpUsed;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool flightActive;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public string psyHit;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<CurseEffects.Dose> curseDamage;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public CurseEffects.Hit curseHit;
        public int damageSequence;
        public List<string> resolvedExplosions = new();
        public List<string> resolvedAttacks = new();
        public double boxImpactUntil;
        public string boxImpactLevel;
        public float health = 100;
        public const float MaxMana=100f;
        public float mana = MaxMana;
        public double telekineticThrowManaSpent;
        // Monotonic owner debit. Host-only throws, cures and regeneration are not included.
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public double magicExertion;
        // A player's accumulated radiation (UnitPlayer.rad, PlayerRadiation): its owner's, it caps the health.
        public float radiation;
        // A missing value in older snapshots means a full breath.
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public float oxygenSpent;
        public float poison;
        public double poisonElapsed;
        public float pendingSelfHealing;
        public float x;
        public float y;
        public float vx;
        public float vy;
        public int facing = 1;
        public string pose = "idle";
        public float poseTime;
        public uint poseSequence;
        [NonSerialized] public float poseCorrectionRemaining;
        public uint motionSequence;
        public double motionSentAt;
        public int motionClockGeneration=-1;
        public int hair;
        public string weapon="pistol";
        public float weaponAngle;
        public bool weaponFlipY;
        public float weaponTipX,weaponTipY;
        public float weaponReach=1.4f;
        public float weaponLift;
        public WeaponRecoilPose weaponRecoil;
        public bool attackBusy;
        public float attackRemaining;
        public string attackId,attackTarget;
        public NpcWeaponActionState npcWeaponAction;
        public float attackCooldown;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public float stunRemaining;
        public List<ItemStack> inventory = new();
        public CosmeticEquipmentState cosmeticEquipment; // Null is the known legacy absence of visual equipment.
        public int loadoutVersion;
        public int weaponInventoryVersion;
        public long weaponSelectionRevision;
        public string equippedWeaponItem;
        public string heldItemId;
        // Part of the reliable selection. Old profiles start with the beam enabled.
        public bool flashlightOff;
        public float heldItemPoseX,heldItemPoseY;
        public bool heldItemPoseValid;
        public List<WeaponShortcut> weaponShortcuts=new();
        public List<WeaponMagazine> magazines = new();
        public List<InventoryUse> inventoryUses = new();
        public Dictionary<string,string> inventoryAliases = new();
        [NonSerialized] public Dictionary<string,int> inventoryReservations = new();
        public List<InjuryState> injuries = new();
        public Vector2 Position { get => new(x, y); set { x = value.x; y = value.y; } }
        // Derived body registration is transient; saves and motion packets retain the movement anchor.
        [NonSerialized] private Vector2? presentationBodyPosition;
        [NonSerialized] private bool presentationFootContact;
        internal Vector2 SampleBody(out bool footContact)
        {
            if(presentationBodyPosition.HasValue) {footContact=presentationFootContact;return presentationBodyPosition.Value;}
            var sample=ActorBodySupport.Sample(this);
            footContact=sample.HasContact;return sample.BodyPosition;
        }
        public Vector2 BodyPosition => SampleBody(out _);
        public Vector2 Velocity { get => new(vx, vy); set { vx = value.x; vy = value.y; } }
        public ActorState Copy() => JsonUtility.FromJson<ActorState>(JsonUtility.ToJson(this));
        // Read-only rendering shell: nested inventory/state references remain authoritative and must never be mutated.
        public ActorState PresentationCopy(Vector2 position,Vector2 bodyPosition,Vector2 tip,float phase,bool footContact)
        {
            var shown=(ActorState)MemberwiseClone();shown.Position=position;shown.presentationBodyPosition=bodyPosition;shown.presentationFootContact=footContact;
            shown.weaponTipX=tip.x;shown.weaponTipY=tip.y;shown.poseTime=phase;return shown;
        }
    }

    [Serializable] public sealed class InjuryState : ExtensibleState { public string id; public bool periodicDamage; }

    [Serializable]
    public sealed class WorldState : ExtensibleState
    {
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string,TrialProgress> trials;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public CampaignState campaign;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string,int> opponentDefeats;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string,Dictionary<string,TrialNest>> factoryNests;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string,Dictionary<string,GriffonOrdnance>> griffonOrdnance;
        public Dictionary<string,int> factoryLootLimits=new();
        public Remains.Content.ContentManifest weaponContent;
        public List<Remains.Content.ContentManifest> weaponContentHistory=new();
        [Newtonsoft.Json.JsonProperty(Required=Newtonsoft.Json.Required.Always)] public int schema = 1;
        [Newtonsoft.Json.JsonProperty(Required=Newtonsoft.Json.Required.Always)] public string worldId = Guid.NewGuid().ToString("N");
        public string branchId = Guid.NewGuid().ToString("N");
        public int historyVersion;
        public long checkpointSequence;
        public List<WorldAncestor> ancestors = new();
        public long revision;
        public int seed = 104;
        public bool friendlyFire = true;
        public string friendlyFireDecision=FriendlyFireDecision.Victim;
        public List<ActorState> actors = new();
        public List<string> contentPatches = new();
        public List<WorldRoom> rooms = new();
        public List<WorldFactory> factories = new();
        public int levelTimeVersion;
        public List<LevelSimulationTime> levelTimes = new();
        public int disabledDeviceCount;
        public Dictionary<string,PanelState> factoryPanels=new();
        public List<FactorySignal> factorySignals = new();
        public int mechanismVersion;
        public List<MovingPlatformState> movingPlatforms = new();
        public List<MechanismButtonState> mechanismButtons = new();
        public List<ContainerState> containers = new();
        public List<ItemStack> container; // Legacy schema: read only by explicit migration.
        public List<string> completedTransactions = new();
        public List<PendingGrant> pendingGrants = new();
        public List<PendingDeposit> pendingDeposits = new();
        public List<PropState> props = new();
        public List<DoorState> doors = new();
        public List<LampState> lamps = new();
        public long lampRevision;
        public List<GrenadeState> grenades = new();
        public List<FireState> fires = new();
        public List<ProjectileState> projectiles = new();
        public List<ExplosionState> explosions = new();
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<GasPulse> gasClouds;
        public List<MineState> mines = new();
        public List<HazardState> hazards = new();
        public List<WallBlockState> wallBlocks = new();
        public List<PaintPage> paintPages = new();
        // A tick can replace an entry, reorder the list or install another list of the same size.
        // Cache positions only and validate the current ID every time.
        private sealed class IdSlots<T> where T:class
        {
            private readonly Dictionary<string,int> slots=new(StringComparer.Ordinal);
            private readonly Func<T,string> key;
            private int scanned;
            public IdSlots(Func<T,string> key)=>this.key=key;
            public int Index(List<T> values,string id)
            {
                lock(slots)
                {
                    if(id!=null && slots.TryGetValue(id,out int slot))
                    {
                        if(slot<values.Count && key(values[slot])==id)return slot;
                        slots.Clear();scanned=0;
                    }
                    if(scanned>values.Count){slots.Clear();scanned=0;}
                    int previous=scanned;
                    for(int i=previous;i<values.Count;i++)
                    {
                        var current=key(values[i]);
                        if(current!=null)slots[current]=i;
                        scanned=i+1;
                        if(current==id)return i;
                    }
                    // A miss may be a new identity within an already scanned prefix.
                    for(int i=0;i<previous;i++)
                        if(key(values[i])==id)
                        {
                            if(id!=null)slots[id]=i;
                            return i;
                        }
                    return -1;
                }
            }
            public T Find(List<T> values,string id)
            {
                int slot=Index(values,id);
                return slot<0?null:values[slot];
            }
        }

        [NonSerialized] private readonly IdSlots<PropState> propSlots=new(p=>p.id);
        [NonSerialized] private readonly IdSlots<ContainerState> containerSlots=new(c=>c.id);
        internal ContainerState FindContainer(string id)=>containerSlots.Find(containers,id);
        internal PropState PerchSupport(string id,bool container)=>container?FindContainer(id):propSlots.Find(props,id);
        [NonSerialized] private readonly IdSlots<ActorState> actorSlots=new(a=>a.id);
        [NonSerialized] private readonly IdSlots<MineState> mineSlots=new(m=>m.id);
        internal MineState FindMine(string id)=>mineSlots.Find(mines,id);
        [NonSerialized] private readonly IdSlots<DoorState> doorSlots=new(d=>d.id);
        public ActorState Find(string id)=>actorSlots.Find(actors,id);
        internal int ActorIndex(string id)=>actorSlots.Index(actors,id);
        public bool IsTargeted(ActorState actor)=>actors.Exists(enemy=>
            !enemy.player && !enemy.down && enemy.health>0 && enemy.level==actor.level && enemy.target==actor.id);
        public DoorState FindDoor(string id)=>doorSlots.Find(doors,id);
        public int DoorIndex(string id)=>doorSlots.Index(doors,id);
        public WorldState Copy() => JsonUtility.FromJson<WorldState>(JsonUtility.ToJson(this));
    }

    [Serializable]
    public class PropState : ExtensibleState
    {
        public PropImpactJournal impacts;
        public bool impactFriendlyPlayers;
        public string definition="prototype-crate";
        public uint sequence;
        public string id;
        public string owner;
        public int generation;
        public float x,y,vx,vy;
        [NonSerialized] public string impactAuthorityEpoch;
        public float mass = 8;
        public bool movable=true;
        public bool hasPhysicalBody=true;
        public float width=.8f,height=.6f,anchorHeight=.3f;
        public string level="factory:0";
        public bool held;
        public Vector2 Position { get=>new(x,y); set { x=value.x;y=value.y; } }
        public Vector2 Center=>Position+Vector2.up*(height*.5f-anchorHeight);
    }

    [Serializable]
    public sealed class PendingGrant : ExtensibleState
    {
        public string transaction;
        public string recipient;
        public string containerId;
        // Only campaign clues need the location after the reservation has been backed up.
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public string clueLevel;
        public ItemStack item;
        public long preparedRevision;
    }

    [Serializable]
    public sealed class AttackEvent : ExtensibleState
    {
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public string ammoVariant;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public float? curveFrom,curveTo;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int precedingContacts;
        // Zero uses the ordinary silhouette, negative skips the hull, positive selects a sample on the segment.
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public float hullSample;
        public SatsTarget sats;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public float? progressionDamageMultiplier;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public float? progressionFlatDamage;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public float? progressionArmorPiercing;
        public float? disintegrationChance;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public ProjectileAccuracyProfile? projectileAccuracy;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public WeaponImpactProfile? weaponImpact;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public CriticalHitProfile? criticalHit;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool sneakCriticalHit;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public float? blastRadiusMultiplier;
        public FactoryEnemyScaleState factoryEnemy;
        public string friendlyFireDecision=FriendlyFireDecision.Victim;
        public string id;
        public string attacker;
        public string level;
        public string sourceOwner;
        public bool sourcePlayer;
        public string weapon;
        public RangedShotPose rangedPose;
        public float originX;
        public MeleeAttackAnchor meleeAnchor;
        public string naturalAttackType;
        public string naturalAttackTarget;
        // A natural attack deals its type's damage times (1 + this): 0 is the table damage (udarUnit: −0.6…0.2).
        public float naturalAttackVariation;
        // A pellet of a volley (WeaponDefinition.pellets): the ID of the volley's first shot. The shot's own effects
        // (sound, casing, recoil, firing frames) belong to that first shot only.
        public string volley;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public string guidedTarget;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public float fuseDistance;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string weaponItem;
        public float originY;
        public float endX;
        public float endY;
        public float speed;
        public float radius;
        public Vector2 Origin => new(originX, originY);
        public Vector2 End => new(endX, endY);
    }
}
