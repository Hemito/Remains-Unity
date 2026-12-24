using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // A mine in the world (original Mine.as): its weapon definition (hmine, mine...), the side it belongs to and its
    // trigger state. The host simulates mines; clients draw them. A level mine is hostile to players; a player's mine
    // to non-player actors.
    [Serializable]
    public sealed class MineState : Remains.Serialization.ExtensibleState
    {
        public FactoryEnemyScaleState factoryEnemy;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public float? progressionDamageMultiplier;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public float? blastRadiusMultiplier;
        public string id,level,definition,side;
        public string author;          // the player actor who placed it (null for a level mine)
        public float x,y;              // bottom centre on its support
        public bool triggered;
        public float remaining;        // seconds to the explosion once triggered
        public float arming;           // a placed mine's seconds until it senses (0 for a level mine)
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public float? damageHealth;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool sapperProtected;
        public string holder;          // the player actor holding it in telekinesis (null when lying)
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? disarmDifficulty, disarmAttempts;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int lightStepDetections;
        public Vector2 Position=>new(x,y);
    }

    public static class MineRules
    {
        public enum DisarmOutcome { Success, Retry, Trigger }

        // tr=5 and tr=6 are properties of level traps. Reusing the recovered weapon does not arm a chain.
        static bool Chains(MineState mine)=>mine.side==LevelSide && mine.definition=="zebmine";

        public static int RollDisarmDifficulty(MineState mine,double roll)
        {
            if(mine.side==LevelSide && mine.definition is "zebmine" or "balemine")
                return 5+Math.Min(2,(int)(roll*3));
            return RollDisarmDifficulty(mine.factoryEnemy?.enemyLevel??0,roll);
        }

        public static int RollDisarmDifficulty(int danger,double roll)
            =>Math.Min(7,(int)Math.Floor(1.5+roll*(Math.Clamp(danger,0,5)+1)));

        public static DisarmOutcome ResolveDisarm(int difficulty, int ability, double triggerRoll, double retryRoll)
        {
            int gap = difficulty - ability;
            if (gap > 0 && triggerRoll < (gap + 1) * 0.15) return DisarmOutcome.Trigger;
            return retryRoll < (gap + 2) * 0.20 ? DisarmOutcome.Retry : DisarmOutcome.Success;
        }
        public const string LevelSide="level",PlayerSide="player";
        // Original Mine.control: hostile units are checked every 4th frame at 30 fps.
        public const float SensePeriod=4f/30;
        private const int LightStepGraceDetections=10;

        public static bool RecordLightStepGrace(MineState mine,ActorState actor)
        {
            if(!actor.player || Remains.Content.ProgressionCatalog.Original.TrapActivation(actor)!=1 ||
                mine.lightStepDetections>=LightStepGraceDetections) return false;
            mine.lightStepDetections++;
            return true;
        }
        // Original WThrow.shoot for a placed mine (throwtip 1): it arms for 75 frames, and its countdown is 0.3 of the
        // definition's once triggered.
        public const float PlacedArmingSeconds=75f/30,PlacedDelayFactor=.3f;
        // How far below its release point a placed mine may fall onto a support.
        // The hold point is within the telekinesis reach around the body; PlaceReach bounds it generously on the host.
        public const float PlaceDrop=6f,PlaceReach=3f;
        // Original Mine.control: an armed mine held in telekinesis sets itself off with 10% every 10 frames at 30 fps.
        public const float HeldTriggerPeriod=10f/30,HeldTriggerChance=.1f;
        // A hold whose holder is gone (a new session) waits as this holder for its drop onto the support (SessionMines).
        public const string LostHolder="";
        public static bool CanTriggerHeld(MineState mine)=>!string.IsNullOrEmpty(mine.holder) && !mine.triggered && mine.arming<=0;
        // The common telekinesis rules (reach, mana, mass, sight) see a mine as this light body; it never enters WorldProps.
        public static PropState TelekinesisBody(MineState mine,MineProfile profile)
            =>TelekinesisBody(mine,profile,new PropState());
        internal static PropState TelekinesisBody(MineState mine,MineProfile profile,PropState view)
        {
            view.id=mine.id;view.level=mine.level;view.Position=mine.Position;
            view.mass=profile.mass;view.movable=true;view.hasPhysicalBody=true;
            // Mine coordinates are at the base. Sight must reach the hitbox centre above the floor.
            view.width=profile.width;view.height=profile.height;view.anchorHeight=0;
            return view;
        }
        // Where a released mine (its bottom centre) comes to rest: straight down onto the first support within PlaceDrop.
        public static bool TryDrop(RoomLayout room,Vector2 bottom,MineProfile profile,out Vector2 point)
        {
            var hull=new MovementHull {width=profile.width,height=profile.height};
            var start=bottom+Vector2.up*.1f;
            point=BodyMotion.Sweep(room,hull,start,Vector2.down*(PlaceDrop+.1f),false,false).Feet;
            return start.y-point.y<PlaceDrop+.09f;
        }

        // The mine weapon an inventory item places: the runtime ID (hmine) or the source item of loot and disarming
        // (weapon:hmine:grade:0). Other grades and items place nothing.
        public static string PlacedWeapon(string itemDefinition)
        {
            if(string.IsNullOrEmpty(itemDefinition)) return null;
            string id=itemDefinition;
            if(id.StartsWith("item:",StringComparison.Ordinal))
                id=id.Substring(5); // Imported loot, including stacks in existing worlds.
            else if(id.StartsWith("weapon:",StringComparison.Ordinal))
            {
                const string grade=":grade:0";
                if(!id.EndsWith(grade,StringComparison.Ordinal)) return null;
                id=id.Substring(7,id.Length-7-grade.Length);
            }
            return WeaponCatalog.IsMine(id)?id:null;
        }

        public static MineProfile Profile(MineState mine)
        {
            var weapon=WeaponCatalog.Get(mine.definition);
            if(!weapon.explosive || weapon.mine==null || !weapon.mine.Configured)
                throw new InvalidOperationException($"Мина {mine.id}: оружие {mine.definition} не описано как мина.");
            return weapon.mine;
        }

        public static void Validate(MineState mine)
        {
            if(mine==null || string.IsNullOrWhiteSpace(mine.id) || string.IsNullOrWhiteSpace(mine.level) || string.IsNullOrWhiteSpace(mine.definition) ||
                mine.side!=LevelSide && mine.side!=PlayerSide || mine.side==PlayerSide && string.IsNullOrWhiteSpace(mine.author) ||
                !float.IsFinite(mine.x) || !float.IsFinite(mine.y) || !float.IsFinite(mine.remaining) || mine.remaining<0 ||
                !float.IsFinite(mine.arming) || mine.arming<0 || mine.arming>0 && (mine.side!=PlayerSide || mine.triggered) ||
                mine.damageHealth is float hp && (!float.IsFinite(hp) || hp<0) ||
                mine.sapperProtected && mine.side!=PlayerSide ||
                mine.disarmDifficulty is <1 or >7 || mine.disarmAttempts is <1 || mine.disarmDifficulty.HasValue!=mine.disarmAttempts.HasValue)
                throw new InvalidOperationException($"Некорректная мина: id={mine?.id}, level={mine?.level}, definition={mine?.definition}, side={mine?.side}.");
        }

        // Whether this actor sets the mine off (Mine.control): a present, standing actor of the hostile side inside the
        // zone sensitivity wide on each side, up to sensitivity above and 0.4 × sensitivity below the mine. The
        // original lets small creatures (acttrap=1: rats, roaches) pass level mines; until creature kinds carry that
        // flag, level mines react to players only.
        public static bool Senses(MineState mine,ActorState actor,MineProfile profile)
        {
            if(mine.arming>0 || actor==null || actor.level!=mine.level || !ActorPresence.IsPresent(actor) || actor.down || actor.health<=0) return false;
            bool hostile=mine.side==LevelSide?actor.player:!actor.player;
            if(!hostile || Remains.Content.ProgressionCatalog.Original.TrapActivation(actor)==0) return false;
            float dx=actor.x-mine.x,dy=actor.y-mine.y,s=profile.sensitivity;
            return dx>-s && dx<s && dy<s && dy>-.4f*s;
        }

        // Only a proximity trigger binds its target. Shooting, failed disarm and telekinesis use Trigger directly.
        public static bool SenseContact(WorldState world,MineState mine,ActorState actor,MineProfile profile)
        {
            if(mine.triggered || mine.holder!=null || !Senses(mine,actor,profile))return false;
            if(!RecordLightStepGrace(mine,actor) && Trigger(mine,profile) && Chains(mine))
            {
                CurseEffects.Bind(actor,mine.Position);
                actor.revision++;
                WorldChanges.Mark(world,actor);
            }
            WorldChanges.Mark(world,mine);
            return true;
        }

        public static bool RemoteSelected(ActorState actor)
        {
            if(actor==null || actor.down || actor.health<=0 || Stimulants.AttackBlocked(actor))return false;
            if(!HeldItemSelection.HasSelection(actor))return WeaponInventory.Selected(actor)==null;
            string id=PlacedWeapon(HeldItemSelection.Selected(actor)?.definition);
            return id!=null && WeaponCatalog.Get(id).mine.remote;
        }
        public static bool RemoteTrigger(MineState mine,ActorState actor)
        {
            if(mine.author!=actor.id || mine.level!=actor.level || mine.side!=PlayerSide || mine.triggered || mine.holder!=null)return false;
            var profile=Profile(mine);
            return profile.remote && Trigger(mine,profile);
        }
        public static bool Trigger(MineState mine,MineProfile profile)
        {
            if(mine.triggered) return false;
            mine.triggered=true;mine.remaining=profile.delaySeconds*(mine.side==PlayerSide?PlacedDelayFactor:1);return true;
        }

        public static Rect HitBounds(MineState mine,MineProfile profile)
            =>new(mine.x-profile.width*.5f,mine.y,profile.width,profile.height);

        // Mine constructor in 1.04 uses dexter=5 for all authored variants.
        public static bool AllowsProjectileContact(MineState mine,AttackEvent segment,float entry)
            => ProjectileAccuracy.AllowsContact(segment,mine.id,entry,5f);

        public static float? FirstProjectileContact(IEnumerable<MineState> mines,AttackEvent segment,float limit,out MineState contacted,
            Func<MineState,float,bool> accepts=null)
        {
            contacted=null;
            float first=limit;
            foreach(var mine in mines)
            {
                if(mine.level!=segment.level || mine.damageHealth==0) continue;
                var entry=SurfaceContact.Entry(HitBounds(mine,Profile(mine)),segment.Origin,segment.End);
                if(!entry.HasValue || entry.Value>first || entry.Value==first &&
                    (contacted==null || string.CompareOrdinal(mine.id,contacted.id)>=0)) continue;
                if(!(accepts?.Invoke(mine,entry.Value) ?? AllowsProjectileContact(mine,segment,entry.Value))) continue;
                first=entry.Value;
                contacted=mine;
            }
            return contacted==null?null:first;
        }

        public static bool ApplyDamage(MineState mine,MineProfile profile,string damageType,float amount)
        {
            if(!float.IsFinite(amount) || amount<=0 || mine.damageHealth==0 || damageType==DamageTypes.Venom ||
                mine.sapperProtected && damageType is (DamageTypes.Explosion or DamageTypes.Plasma)) return false;
            mine.damageHealth=Mathf.Max(0,(mine.damageHealth??profile.health)-amount);
            if(mine.damageHealth==0)
            {
                mine.arming=0;
                mine.holder=null;
                mine.triggered=true;
                mine.remaining=0;
            }
            return true;
        }

        public static bool ApplyBlastDamage(MineState mine,AttackEvent blast,GrenadeCoverVolume[] cover,
            string damageType,float damage,float radius)
        {
            if(mine.level!=blast.level) return false;
            var profile=Profile(mine);
            var center=HitBounds(mine,profile).center;
            float distance=Vector2.Distance(center,blast.End);
            if(distance>=radius || !GrenadeRules.BlastClear(cover,blast.End,center)) return false;
            return ApplyDamage(mine,profile,damageType,ExplosionRules.Damage(damage,radius,distance,blast.id,mine.id));
        }

        public static AttackEvent Attack(MineState mine,MineProfile profile)=>new()
        {
            id=mine.id,attacker=mine.author??mine.id,level=mine.level,sourcePlayer=mine.side==PlayerSide,weapon=mine.definition,factoryEnemy=FactoryEnemyScaling.Capture(mine.factoryEnemy),
            progressionDamageMultiplier=mine.progressionDamageMultiplier,blastRadiusMultiplier=mine.blastRadiusMultiplier,
            // The blast centre is the middle of the mine's body.
            originX=mine.x,originY=mine.y+profile.height*.5f,endX=mine.x,endY=mine.y+profile.height*.5f
        };

        // Original World.actionDist (40000 px², 200 px): beyond the 2 m sensing zone, so a seen mine can be disarmed
        // without walking into it.
        public const float DisarmRadius=4f;
        // The pointer target of a tiny mine: its body, enlarged to a usable minimum around the bottom centre.
        public static Rect Bounds(MineState mine,MineProfile profile)
        {
            float width=Mathf.Max(profile.width,.6f),height=Mathf.Max(profile.height,.4f);
            return new Rect(mine.x-width*.5f,mine.y,width,height);
        }
        public static bool Visible(MineState mine,ActorState viewer,MineProfile profile)=>
            mine.triggered || mine.side==PlayerSide || mine.holder!=null || WithinDetectionRange(mine.level,mine.Position,viewer,Chains(mine)?180f/50:profile.visibility);
        public static bool WithinDetectionRange(string level,Vector2 position,ActorState viewer,float radius)=>
            viewer!=null && viewer.level==level && Vector2.Distance(viewer.Position,position)<=
                radius*(viewer.progression==null?1f:ProgressionCatalog.Original.TrapVisibilityMultiplier(viewer.progression));
        public static bool DisarmPathClear(RoomLayout room,ActorState actor,Rect target)
            => RoomVisibility.Clear(room,InventorySource.BodyBounds(actor).center,target.center);

        public static string DisarmRejection(MineState mine,ActorState actor,MineProfile profile,RoomLayout room=null)
        {
            if(mine==null) return "Мина больше недоступна.";
            if(actor==null || actor.down || !actor.connected || actor.health<=0) return "Обезвреживание недоступно: персонаж не может действовать.";
            if(actor.level!=mine.level || !Visible(mine,actor,profile)) return "Мина не видна.";
            if(mine.triggered) return "Мина уже сработала.";
            if(mine.holder!=null) return "Мину удерживают телекинезом.";
            if(Vector2.Distance(actor.Position,mine.Position)>DisarmRadius) return "Подойдите ближе к мине.";
            if(room!=null && !DisarmPathClear(room,actor,Bounds(mine,profile))) return "Мина не видна.";
            return null;
        }

        // Removes the mine and records its explosion (ExplosionRules.Record).
        public static ExplosionState Detonate(WorldState world,MineState mine,IEnumerable<string> enemyHits,RoomLayout room=null)
        {
            if(!world.mines.Contains(mine)) return null;
            var attack=Attack(mine,Profile(mine));
            var cover=room==null?null:GrenadeRules.CaptureCover(room,world,attack);
            world.mines.Remove(mine);
            return ExplosionRules.Record(world,attack,enemyHits,true,cover:cover);
        }
    }
}
