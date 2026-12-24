using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // Only the flight and fire clocks follow motion. The arena and escort loadout belong to the encounter.
    public sealed class DroneMotion
    {
        public int evadeTicks,tick,retreat,delay,ammo,preparation;
        public double remainder;
        public float distanceSquared;

        public static DroneMotion Capture(ActorState actor)
            =>!actor.player && actor.creature?.drone is {} d && DroneCombat.IsDrone(actor.actorType)
                ?new DroneMotion {evadeTicks=d.evadeTicks,tick=d.tick,retreat=d.retreat,delay=d.delay,
                    ammo=d.ammo,preparation=d.preparation,remainder=d.remainder,distanceSquared=d.distanceSquared}
                :null;

        public bool ValidFor(ActorState actor)
        {
            if(actor.player || !DroneCombat.IsDrone(actor.actorType) || tick<0 || retreat is <0 or >39 ||
                evadeTicks<0 || evadeTicks>(actor.actorType=="dron3"?45:0) ||
                preparation<0 || preparation>(actor.actorType=="dron1"?10:0) ||
                !(remainder>=0 && remainder<1) || !float.IsFinite(distanceSquared) || distanceSquared<0)return false;
            if(actor.actorType==DroneCombat.Boss)return ammo==0 && delay==0 && retreat==0;
            var id=DroneCombat.Gun(actor);
            if(!WeaponCatalog.Contains(id))return false;
            var gun=WeaponCatalog.Get(id);
            return ammo>=0 && ammo<=gun.magazineSize && delay>=0 &&
                delay<=Mathf.RoundToInt(Mathf.Max(gun.cooldown,gun.reloadSeconds)*30);
        }

        internal void Restore(ActorState actor)
        {
            var d=(actor.creature??=new NpcCreatureState()).drone??=new DroneCombat();
            d.evadeTicks=evadeTicks;d.tick=tick;d.retreat=retreat;d.delay=delay;d.ammo=ammo;
            d.preparation=preparation;d.remainder=remainder;d.distanceSquared=distanceSquared;
        }
    }

    [System.Serializable]
    public sealed class DroneCombat
    {
        public const string Rocket="weapon:dronmlau:grade:0",Grenade="item:drongr";
        public const string Laser="weapon:dronlaser:grade:0",Plasma="weapon:dronplasma:grade:0",Spark="weapon:dronpspark:grade:0";
        public static string Gun(string type)=>type switch {"dron1"=>Laser,"dron2"=>Plasma,"dron3"=>Spark,_=>null};
        public const string Escort="dront";

        // AllData, fraction 4. Bullet.expl applies friendlyExpl before the victim's armour.
        internal static bool SameFaction(ActorState target)
        {
            if(NpcPost.PlayerSide(target) || string.IsNullOrEmpty(target.actorType))return false;
            string type=target.actorType;
            int weapon=type.IndexOf('-');
            if(weapon>0)type=type.Substring(0,weapon);
            return IsDrone(type) || type is "ranger1" or "ranger2" or "ranger3" or "encl1" or "encl2" or "encl3" or "encl4"
                or "bossencl1" or "bossencl2" or "bossencl3" or "hellhound1" or "robobrain" or "protect" or "protect1"
                or "gutsy" or "gutsy1" or "eqd" or "sentinel" or "bossultra" or "spritebot" or "roller" or "roller2"
                or "msp" or "turret0" or "turret1" or "turret2" or "turret3" or "turret4" or "turret5" or "thunderhead";
        }

        [System.Serializable]
        public sealed class AirWing
        {
            public float x,y,width,height;
            public string weapon;
            public AirWing(){}
            public AirWing(Rect bounds,string gun)
            {x=bounds.x;y=bounds.y;width=bounds.width;height=bounds.height;weapon=gun;}
            public bool Active(Vector2 point)=>new Rect(x,y,width,height).Contains(point);

            // The open arena has no floor or ceiling. Unlike the ship, escorts must
            // stay inside it even while recoiling or coasting without a target.
            internal Vector2 Constrain(Vector2 feet,MovementHull hull)
            {
                return BodyMotion.Confine(new Rect(x,y,width,height),hull,feet);
            }
        }
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public AirWing airWing;
        public static string Gun(ActorState actor)=>actor.actorType==Escort
            ?actor.creature?.drone?.airWing?.weapon:Gun(actor.actorType);
        public int evadeTicks;
        public int tick=80,retreat,delay,ammo,preparation;
        public double remainder;
        public float distanceSquared=1;
        // A pre-fix snapshot can already contain an escort below the arena.
        // Repair on the current owner before perception or any room lookup.
        internal static bool RestoreEscort(ActorState actor)
        {
            if(actor.creature?.drone?.airWing is not {} wing || wing.Active(actor.Position))return false;
            var outside=actor.Position;
            var inside=wing.Constrain(outside,Anatomy.Movement(actor));
            if(!wing.Active(inside))
                throw new System.InvalidOperationException($"Некорректная арена дрона {actor.id} в {actor.level}, начало ({wing.x}, {wing.y}), размер ({wing.width}, {wing.height}).");
            actor.Position=inside;
            if(inside.x!=outside.x)actor.vx=0;
            if(inside.y!=outside.y)actor.vy=0;
            Debug.LogWarning($"Дрон {actor.id} в {actor.level} за границей воздушной арены, позиция восстановлена с {outside} до {inside}.");
            return true;
        }

        public static ActorState Closest(ActorState actor,RoomLayout room,System.Collections.Generic.IReadOnlyList<ActorState> players)
            =>Closest(actor,room.BoundsAt(actor.Position),players);

        internal static ActorState Closest(ActorState actor,Rect bounds,System.Collections.Generic.IReadOnlyList<ActorState> players)
        {
            ActorState best=null;
            float distance=float.PositiveInfinity;
            foreach(var p in players)
            {
                if(!p.connected || p.level!=actor.level || p.down || p.health<=0 || !bounds.Contains(p.Position))continue;
                float squared=(actor.Position-p.Position).sqrMagnitude;
                if(squared>distance || squared==distance && string.CompareOrdinal(p.id,best?.id)>=0)continue;
                distance=squared;best=p;
            }
            return best;
        }

        public static bool Evades(ActorState actor,AttackEvent hit)
        {
            if(actor.actorType!="dron3" || actor.creature?.drone?.evadeTicks>0 || hit.sats?.id==actor.id || hit.speed>=600)return false;
            var weapon=WeaponCatalog.Get(hit.weapon);
            bool club=weapon.meleeMotion!=null && weapon.projectileSpeed<=0;
            if(!club && (weapon.projectileSpeed<=0 || hit.speed<=0))return false;
            var direction=hit.End-hit.Origin;
            if(direction.sqrMagnitude<.000001f)return false;
            // UnitDron.udarBullet. Скорость пули в пикселях за кадр, интервал ударов в кадрах.
            float pass=club?6f/(30f*weapon.cooldown):hit.speed/(300f*.6f);
            if(EquippedArmorProtection.Roll("drone-hit",hit.id,actor.id)<pass)return false;
            int side=EquippedArmorProtection.Roll("drone-side",hit.id,actor.id)<.5?-1:1;
            actor.Velocity+=Vector2.Perpendicular(direction.normalized)*(side*ActorTypes.Get(actor.actorType).motion.walkSpeed*9);
            var brain=(actor.creature??=new NpcCreatureState()).drone??=new DroneCombat();
            brain.evadeTicks=45;
            return true;
        }

        public bool Step(ActorState actor,CreatureMotionSettings motion,RoomLayout room,ActorState target,float dt)
        {
            bool boss=actor.actorType==Boss;
            bool engaged=target is {down:false,connected:true,health:>0} && target.level==actor.level;
            if(!engaged){actor.Velocity=Vector2.zero;ActorPose.Select(actor,"idle");}
            bool fire=false;
            remainder+=dt*30d;
            while(remainder>=1)
            {
                remainder--;
                if(evadeTicks>0)evadeTicks--;
                if(!engaged)continue;
                tick++;
                var delta=target.Position-actor.Position;
                float distance=delta.sqrMagnitude;
                float speed=motion.walkSpeed;
                var force=delta.normalized*motion.acceleration;
                if(boss)
                {
                    float hp=actor.health/(actor.factoryEnemy?.maxHealth??5000f);
                    // UnitBossDron.control checks active flight, not a jump or an airborne fall.
                    speed*=(2-hp)*(1-Mathf.Sin(tick/12f)*.3f)*(target.flightActive?1.6f:1f);
                    force*=Mathf.Min(1,distanceSquared/.4f);
                }
                else
                {
                    speed*=3;
                    if(retreat>0){force=-force;retreat--;}
                    else if(actor.actorType is not ("dron2" or Escort) && distance>=25)
                        force=new Vector2(Mathf.Sin(.97f*tick),Mathf.Cos(.97f*tick))*motion.acceleration;
                    if(delay>0)delay--;
                    if(retreat==0 && distance>25 && delay==0 && !fire)
                    {
                        var gun=WeaponCatalog.Get(Gun(actor));
                        if(ammo==0)
                        {
                            ammo=gun.magazineSize;
                            preparation=actor.actorType=="dron1"?10:0;
                        }
                        if(preparation>0)preparation--;
                        else
                        {
                            fire=true;
                            delay=Mathf.RoundToInt((--ammo==0?gun.reloadSeconds:gun.cooldown)*30);
                        }
                    }
                }
                var velocity=Vector2.ClampMagnitude(actor.Velocity+force/30f,speed);
                if(boss && distanceSquared<.4f)velocity*=.8f;
                distanceSquared=distance;
                FlyerMotion.Step(actor,room,velocity,(actor.Velocity-velocity).magnitude*30+1,1f/30);
                actor.facing=delta.x>0?1:-1;
            }
            if(engaged)ActorPose.Select(actor,"jump");
            return fire;
        }
        public const string Boss="bossdron";
        public static bool IsDrone(string id)=>id is Boss or Escort or "dron1" or "dron2" or "dron3";
    }
}
