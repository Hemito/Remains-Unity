using JsonUtility=Remains.Serialization.StateJson;
using System;
using System.Linq;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using Remains.Content;

namespace Remains.Gameplay
{
    public sealed class CombatController
    {
        private readonly CoopSession session;
        private readonly SimulationGeometry geometry;
        private DamageReceiver damage;
        public void ResolveThrowContacts(ActorFrameIndex actors)
        {
            var frame=actors.Frame;
            for(int i=0;i<frame.Count;i++)
            {
                var actor=frame[i];
                if(actor.throwImpact==null || actor.owner!=session.LocalOwner || !ActorPresence.IsPresent(actor) ||
                    session.Pause.IsPaused(actor.level) || !session.LevelTime.HasLocal(actor.level)) continue;
                if(ThrownBodyImpact.Resolve(actor,session.LevelTime.ReadLocal(actor.level),damage))
                    session.PublishActor(actor);
            }
        }
        public bool ApplyPhysicalContact(ActorState actor,PropImpactContact contact)
        {
            if(damage==null) throw new InvalidOperationException("Получатель физического урона не готов: "+actor?.id);
            return damage.ApplyPhysical(actor,contact);
        }
        public bool ApplyContact(ActorState actor,string contactId,string damageType,float amount)
        {
            if(damage==null) throw new InvalidOperationException("Получатель урона контакта не готов: "+actor?.id);
            return damage.ApplyContact(actor,contactId,damageType,amount);
        }
        // The radiation limit of a player's health (PlayerRadiation): the loss of a hit, knockdown at 0.
        public bool AdvancePoison(ActorState actor,float seconds)=>PlayerPoison.Advance(actor,seconds,damage);
        public bool Suffocate(ActorState actor,float seconds)=>damage.Suffocate(actor,seconds);
        public bool LimitHealth(ActorState actor)
        {
            if(damage==null) throw new InvalidOperationException("Получатель урона радиации не готов: "+actor?.id);
            return damage.LimitHealth(actor);
        }
        public bool SelfDestruct(ActorState actor,string id)
        {
            if(damage==null) throw new InvalidOperationException("Получатель урона самоподрыва не готов: "+actor?.id);
            return damage.SelfDestruct(actor,id);
        }
        public int AttackerDecidedHits {get;private set;}
        public int VictimDecidedHits {get;private set;}
        public event Action<string> NpcReplayRejected;
        public event Action<DamageResult> DamageApplied;
        // A locally observed contact is cosmetic evidence, not confirmation of damage.
        public event Action<AttackEvent,ActorState> ContactObserved;
        public event Action<AttackEvent,ActorState> LocalPlayerHurt;
        public event Action<AttackEvent,string,Vector2> SurfaceContactObserved;
        public event Action<AttackEvent,string,string,Vector2> PropContactObserved;
        private readonly SimulationTimer shotCooldown=new(),preparation=new();
        private string preparingItem;
        private int lastPreparationFrame=-2;
        public bool Preparing {get;private set;}
        public float ShotCooldownRemaining=>shotCooldown.Remaining;
        private ActorState swingActor;
        private MeleeSweep swingSweep;
        private string swingId,swingWeapon,swingItem;
        private string swingLevel;
        private int swingGeneration,swingLifecycle;
        public string Weapon { get; set; } = "pistol";
        public bool IsMeleeActive=>swingActor!=null;
        public string ActiveMeleeId=>IsMeleeActive?swingId:null;
        public float MeleeRemaining=>IsMeleeActive?swingSweep.Duration-swingSweep.Elapsed:0;
        public WeaponReloadController Reload { get; }
        private readonly WeaponRechargeController recharge;
        public ProjectileController Projectiles {get;}
        // The local player's body strikes (the raiders' own go through the same executor in NpcRaiderController).
        public PonyStrikes Strikes {get;}=new();
        private float nextResourceNotice;
        private string selectedActor;
        private int selectedGeneration;
        private bool resolvingExplosions;
        private readonly DeferredLevelActions pending=new();
        public int PendingHitCount=>pending.Count;
        public Func<string,int,Vector2?> LocalExplosionPosition { get; set; }
        public CombatController(CoopSession session,SimulationGeometry geometry)
        {
            this.session = session;
            this.geometry=geometry;
            session.ClientReady+=()=>{damage=new DamageReceiver(session.Rules.Damage,session.Rules.Knockdown,
                new TypeHitProtectionRule(actor=>DamageTargetContact.InRoom(actor,geometry.Get(actor.level))),session.Rules.NaturalAttackDamage);
                damage.LevelSeconds=session.LevelTime.ReadLocal;
                damage.SceneProtection=actor=>TunnelOpening.Protected(session.World?.campaign,actor);
                damage.GuardReaction=new GuardReaction(id=>session.World.Find(id),level=>geometry.Get(level),new System.Random());
                damage.ReflectsDamage=id=>Stimulants.Add(session.World?.Find(id)?.progression,"relat")>0;
                damage.Applied+=result=>DamageApplied?.Invoke(result);AttackerDecidedHits=VictimDecidedHits=0;};
            Reload=new WeaponReloadController(session);
            recharge=new WeaponRechargeController(session);
            Reload.Started+=(actor,_)=>session.Recoil.BeginReload(actor);
            Reload.Finished+=()=>session.Recoil.EndReload();
            Projectiles=new ProjectileController(session,geometry,ApplyAttackTarget);
            session.AttackReceived += ReceiveAttack;
            session.NpcHitReceived += ReceiveNpcHit;
            session.FriendlyHitReceived+=ReceiveFriendlyHit;
            session.Changed+=RestoreSelection;
            session.Changed+=ResolveExplosions;
            session.Pause.Changed+=ResolveExplosions;
            session.Changed+=()=>{if(session.World==null) pending.Clear();};
        }

        private void RestoreSelection()
        {
            var actor=session.LocalActor;
            if(actor==null) {selectedActor=null;return;}
            if(selectedActor==actor.id && selectedGeneration==actor.generation) return;
            selectedActor=actor.id;selectedGeneration=actor.generation;
            Weapon=actor.weapon;shotCooldown.Restart(0);swingActor=null;
        }

        public bool Fire(ActorState attacker, Vector2 aim,bool usePreparedAim=false,SatsTarget sats=null)
        {
            Preparing=false;
            if(Stimulants.AttackBlocked(attacker) || HeldItemSelection.HasSelection(attacker)) return false;
            if(attacker?.weaponInventoryVersion==1) Weapon=WeaponInventory.Selected(attacker)?.definition;
            if(WeaponCatalog.IsGrenade(Weapon)) return false; // Throws use their own inventory transaction and flight.
            if(attacker!=null && preparingItem==attacker.equippedWeaponItem && !shotCooldown.Ready && lastPreparationFrame==Time.frameCount-1) lastPreparationFrame=Time.frameCount;
            if (string.IsNullOrEmpty(Weapon) || attacker == null || attacker.down || session.Pause.IsPaused(attacker.level) || Reload.Active || !shotCooldown.Ready || Strikes.Busy(attacker)) return false;
            var definition=WeaponCatalog.Get(Weapon);
            session.Recoil.Reconcile();
            attacker.weapon=Weapon;
            bool melee=WeaponCatalog.IsMelee(Weapon);
            if(!usePreparedAim || melee) WeaponPose.Aim(attacker,aim,geometry.Get(attacker.level));
            Vector2 origin=melee?WeaponPose.Origin(attacker):WeaponPose.Muzzle(attacker);
            Vector2 direction=WeaponPose.Direction(attacker);
            if(definition.CastFromHorn && !RoomVisibility.Clear(geometry.Get(attacker.level),InventorySource.BodyBounds(attacker).center,origin))
            {
                if(Time.unscaledTime>=nextResourceNotice)
                {
                    nextResourceNotice=Time.unscaledTime+1;
                    session.ShowNotice(GameLocalization.Text("info:noSpells[0]/n[0]","Использование заклинаний невозможно",nameof(CombatController)));
                }
                return false;
            }
            if(!melee && !definition.CastFromHorn && ShotObstacles.FirstContact(geometry.Get(attacker.level),WeaponPose.RangedAnchor(attacker),origin).HasValue)
            {
                if(Time.unscaledTime>=nextResourceNotice)
                {nextResourceNotice=Time.unscaledTime+1;session.ShowNotice(Remains.Content.GameLocalization.UiText("source.CombatController.3b7198e5acb0b567", "Ствол перекрыт препятствием.", "RemainsUnity/Assets/Remains/Gameplay/CombatController.cs"));}
                return false;
            }
            if(!WeaponAmmunition.CanSpendShot(attacker,definition,out string unavailable))
            {
                if(Time.unscaledTime>=nextResourceNotice)
                {nextResourceNotice=Time.unscaledTime+1;session.ShowNotice(unavailable);}
                return false;
            }
            bool hostSpends=session.HostSpendsShot(attacker,definition);
            if(hostSpends && !session.HasUnreservedShot(attacker,definition))return false;
            System.Collections.Generic.List<AttackEvent> ranged=null;
            if(!melee)
            {
                var pose=WeaponPose.SampleRanged(attacker);
                var end=origin+direction*definition.range;
                var shot=new AttackEvent {id=Guid.NewGuid().ToString("N"),attacker=attacker.id,weapon=Weapon,level=attacker.level,
                    originX=origin.x,originY=origin.y,endX=end.x,endY=end.y,rangedPose=pose.Capture(attacker,session.World.worldId)};
                ranged=session.PrepareVolley(shot);
                if(ranged!=null) ranged[0].sats=sats;
                if(ranged==null) return false;
            }
            if(definition.preparationSeconds>0)
            {
                if(lastPreparationFrame<Time.frameCount-1 || preparingItem!=attacker.equippedWeaponItem)
                    preparation.Restart(definition.preparationSeconds);
                lastPreparationFrame=Time.frameCount;
                preparingItem=attacker.equippedWeaponItem;
                if(!preparation.Ready) {Preparing=true;return false;}
                if(!definition.continuousPreparation)lastPreparationFrame=-2;
            }
            if(!hostSpends && !WeaponAmmunition.SpendShot(attacker,definition,out string reason))
            {
                if(Time.unscaledTime>=nextResourceNotice)
                {nextResourceNotice=Time.unscaledTime+1;session.ShowNotice(reason);}
                return false;
            }
            if(!hostSpends && (definition.manaCost>0 || definition.UsesMagazine))
            {attacker.revision++;session.PublishActor(attacker);}
            if(melee)
            {
                swingActor=attacker;swingWeapon=Weapon;swingItem=attacker.equippedWeaponItem;
                swingLevel=attacker.level;swingGeneration=attacker.generation;swingLifecycle=attacker.lifecycleSequence;
                float speedScale=attacker.player && attacker.progression!=null
                    ?ProgressionCatalog.Original.MeleeWeaponSpeedScale(attacker.progression):1f;
                swingId=Guid.NewGuid().ToString("N");swingSweep=new MeleeSweep(Weapon,WeaponPose.Origin(attacker),direction,
                    attacker.weaponReach,geometry.Get(attacker.level),speedScale,WeaponPose.MeleeReachLimit(attacker));
                shotCooldown.Restart(swingSweep.Duration);
                return true;
            }
            shotCooldown.Restart(definition.cooldown);
            session.FireVolley(ranged);
            return true;
        }

        // UnitPlayer.keyPunch: a punch, with the run key a kick behind; one action at a time (no strike during a swing, no
        // shot during a strike).
        public bool Strike(ActorState actor,bool kick)
        {
            if(actor==null || IsMeleeActive || session.Pause.IsPaused(actor.level)) return false;
            return Strikes.Begin(actor,kick,geometry.Get(actor.level));
        }

        public void Step(float dt)
        {
            pending.Drain(session.Pause.IsPaused);
            Projectiles.Step(dt);
            if(session.World!=null) Strikes.Step(session.World,session.LocalOwner,dt,session.Pause.IsPaused,session.Fire);
            if(session.LocalActor!=null && session.Pause.IsPaused(session.LocalActor.level)) dt=0;
            recharge.Step(session.LocalActor,dt,shotCooldown.Remaining);
            shotCooldown.Advance(dt);
            preparation.Advance(dt);
            Reload.Step(Weapon,dt);
            if(swingActor==null) return;
            var actor=session.World?.Find(swingActor.id);
            if(actor==null || actor.down || Stimulants.AttackBlocked(actor) || actor.owner!=session.LocalOwner || actor.level!=swingLevel ||
                actor.generation!=swingGeneration || actor.lifecycleSequence!=swingLifecycle ||
                actor.weaponInventoryVersion==1 && (actor.equippedWeaponItem!=swingItem || !WeaponInventory.Available(actor,swingWeapon))) { swingActor=null;return; }
            if(session.Pause.IsPaused(actor.level)) return;
            var origin=WeaponPose.Origin(actor);
            swingSweep.Advance(origin,dt,segment=>session.Fire(new AttackEvent { id=swingId,attacker=actor.id,weapon=swingWeapon,level=swingLevel,
                originX=segment.start.x,originY=segment.start.y,endX=segment.end.x,endY=segment.end.y,
                speed=segment.speed,radius=MeleeSweep.ContactRadius,meleeAnchor=segment.Anchor(),weaponItem=swingItem }),geometry.Get(actor.level));
            var tip=swingSweep.Tip;
            actor.weaponTipX=tip.x;actor.weaponTipY=tip.y;
            // Around a held point the hold stays (it places the drawn weapon; the closed swing ends at rest); otherwise the pose follows the tip.
            if(!WeaponCatalog.Get(swingWeapon).meleeAroundHold)
            {
                actor.weaponReach=Vector2.Distance(tip,origin);
                actor.weaponAngle=Mathf.Atan2(tip.y-origin.y,tip.x-origin.x)*Mathf.Rad2Deg;
            }
            if(swingSweep.Finished) swingActor=null;
        }

        private void ResolveBlast(ExplosionState explosion)
        {
            if(session.World==null || session.LocalOwner==null)return;
            var world=session.World;
            foreach(string id in explosion.players.Concat(explosion.enemies).ToArray())
            {
                var actor=world.Find(id);
                if(!ActorPresence.IsPresent(actor) || actor.owner!=session.LocalOwner ||
                    session.Pause.IsPaused(actor.level) || actor.resolvedExplosions.Contains(explosion.attack.id))continue;
                var local=explosion.stationary || explosion.hostGrenadeContact
                    ?explosion.attack.End:LocalExplosionPosition?.Invoke(explosion.attack.id,explosion.generation);
                if(actor.player && !local.HasValue)
                    Debug.LogWarning($"Восстановленное решение о взрыве без локального полёта: grenade={explosion.attack.id}, actor={actor.id}, generation={explosion.generation}.");
                if(GrenadeRules.Resolve(actor,explosion,damage,local ?? explosion.attack.End,
                    GasPulse.Cloud(explosion.attack) && actor.level==explosion.attack.level ? geometry.Get(actor.level) : null)) session.PublishActor(actor);
            }
        }

        private void ResolveExplosions()
        {
            if(resolvingExplosions || session.World==null || session.LocalOwner==null) return;
            resolvingExplosions=true;
            try
            {
                foreach(var explosion in session.World.explosions.ToArray())ResolveBlast(explosion);
            }
            finally {resolvingExplosions=false;}
        }

        private void ReceiveAttack(AttackEvent attack)
        {
            if (session.World == null) return;
            if(Remains.Content.WeaponCatalog.IsExplosive(attack.weapon)) return; // Persisted explosion decisions are processed from World.
            if(!LevelActivity.HasConnectedPlayer(session.World,attack.level)) return;
            if(NpcNaturalAttack.IsNatural(attack))
            {
                foreach(var target in NpcNaturalAttack.Contacts(session.World,attack,geometry.Get(attack.level)))
                    if(session.Pause.IsPaused(attack.level)) pending.Add(attack.level,()=>ApplyAttackTarget(attack,target));
                    else ApplyAttackTarget(attack,target);
                return;
            }
            var definition=WeaponCatalog.Get(attack.weapon);
            if(definition.projectileSpeed>0) return;
            bool melee=definition.meleeMotion!=null;
            if(melee && !MeleeTerrainOcclusion.Validate(attack,out string reason)) {Debug.LogWarning(reason);return;}
            var room=geometry.Get(attack.level);
            bool Reachable(float fraction)=>!melee || MeleeTerrainOcclusion.IsReachable(room,attack,fraction,definition.stopAtTerrain);
            var terrain=ShotObstacles.FirstContact(room,attack.Origin,attack.End,out var surface,
                melee?MeleeTerrainOcclusion.SurfaceRadius(attack.radius):attack.radius);
            if(terrain.HasValue && Reachable(terrain.Value))
            {
                var position=Vector2.Lerp(attack.Origin,attack.End,terrain.Value);
                position=new Vector2(Mathf.Clamp(position.x,surface.x,surface.x+surface.width),
                    Mathf.Clamp(position.y,surface.y,surface.y+surface.height));
                void ObserveSurface()
                {
                    SurfaceContactObserved?.Invoke(attack,surface.texture,position);
                    if(attack.sourceOwner==session.LocalOwner && !string.IsNullOrEmpty(surface.sourceDoorId))
                        session.DoorDamage.Report(attack,surface.sourceDoorId,position);
                }
                if(session.Pause.IsPaused(attack.level)) pending.Add(attack.level,ObserveSurface);
                else ObserveSurface();
            }
            float limit=melee?MeleeTerrainOcclusion.ContactLimit(room,attack,definition.stopAtTerrain):definition.stopAtTerrain?terrain??1:1;
            session.Lamps.ReportContacts(attack,limit,0,Reachable);
            session.Hazards.ReportContacts(attack,limit,0,Reachable);
            foreach(var prop in WorldProps.All(session.World))
            {
                if(!prop.hasPhysicalBody || prop.level!=attack.level) continue;
                var bounds=new Rect(prop.x-prop.width*.5f,prop.y-prop.anchorHeight,prop.width,prop.height);
                var contact=SurfaceContact.Entry(bounds,attack.Origin,attack.End,attack.radius);
                if(!contact.HasValue || contact.Value>limit || !Reachable(contact.Value)) continue;
                var center=Vector2.Lerp(attack.Origin,attack.End,contact.Value);
                var point=new Vector2(Mathf.Clamp(center.x,bounds.xMin,bounds.xMax),Mathf.Clamp(center.y,bounds.yMin,bounds.yMax));
                string id=prop.id,type=prop.definition;
                if(session.Pause.IsPaused(attack.level)) pending.Add(attack.level,()=>PropContactObserved?.Invoke(attack,id,type,point));
                else PropContactObserved?.Invoke(attack,id,type,point);
            }
            foreach(var target in AttackContacts.Capture(session.World.actors,attack,session.World.friendlyFire,
                definition.stopAtFirstActor,limit,melee?(_,entry)=>Reachable(entry):null))
            {
                if(session.Pause.IsPaused(attack.level)) pending.Add(attack.level,()=>ApplyAttackTarget(attack,target));
                else ApplyAttackTarget(attack,target);
            }
        }
        private void ApplyAttackTarget(AttackEvent attack,AttackTargetSnapshot target,string decisionOwner=null)
        {
                var actor=session.World?.Find(target.id);
                if(!target.CanApply(actor) || !AttackScope.CanAffect(attack,actor,session.World.friendlyFire)) return;
                bool contact=target.contact;
                if(contact) ContactObserved?.Invoke(attack,actor);
                if (actor.player)
                {
                    if(FriendlyFireDecision.UsesAttacker(attack,actor))
                    {
                        if((decisionOwner??attack.sourceOwner)==session.LocalOwner && contact)
                            session.ReportFriendlyHit(new FriendlyHitMessage {target=actor.id,generation=actor.generation,lifecycle=actor.lifecycleSequence,attackJson=JsonUtility.ToJson(attack)});
                        return;
                    }
                    float healthBefore=actor.health;
                    if (actor.owner == session.LocalOwner && ApplyVictim(actor, attack, contact))
                    {
                        if(actor.health<healthBefore)LocalPlayerHurt?.Invoke(attack,actor);
                        VictimDecidedHits++;
                        session.PublishActor(actor);
                        Debug.Log($"Урон принят пострадавшим: {actor.id}, событие={attack.id}, здоровье={actor.health}, нокдаун={actor.down}.");
                    }
                }
                else if ((decisionOwner??attack.sourceOwner) == session.LocalOwner && contact)
                {
                    session.ReportNpcHit(new NpcHitMessage { target = actor.id, generation = actor.generation,
                        attackJson = JsonUtility.ToJson(attack) });
                }
        }

        public event System.Action<ActorState,AttackEvent> NpcDamaged;
        private void ReceiveNpcHit(NpcHitMessage message)
        {
            var actor = session.World?.Find(message.target);
            if (actor == null || actor.player || actor.owner != session.LocalOwner || actor.generation != message.generation) return;
            if(session.Pause.IsPaused(actor.level)) {pending.Add(actor.level,()=>ReceiveNpcHit(message));return;}
            var attack = JsonUtility.FromJson<AttackEvent>(message.attackJson);
            if(actor.resolvedAttacks.Contains(attack.id)) {NpcReplayRejected?.Invoke(attack.id);return;}
            if (ApplyVictim(actor, attack, true)) {NpcDamaged?.Invoke(actor,attack);session.PublishActor(actor);}
        }
        // udarUnit: a body contact lands at most once per the victim's window (Unit.neujaz, shared with spikes and Box),
        // whoever touches: two raiders cannot both hit in one window.
        private bool ApplyVictim(ActorState actor,AttackEvent attack,bool contact)
        {
            if(!NpcNaturalAttack.IsNatural(attack)) return damage.Apply(actor,attack,contact);
            if(!session.LevelTime.HasLocal(actor.level))
            {
                Debug.LogWarning($"Касание без часов уровня — окно жертвы не проверено: actor={actor.id}, attack={attack.id}, level={actor.level}.");
                return damage.Apply(actor,attack,contact);
            }
            double now=session.LevelTime.ReadLocal(actor.level);
            if(PropImpactCooldown.Active(actor,now) || !damage.Apply(actor,attack,contact)) return false;
            PropImpactCooldown.Record(actor,actor.level,now+SpikeRules.Cooldown(actor));
            return true;
        }
        private void ReceiveFriendlyHit(FriendlyHitMessage message)
        {
            var actor=session.World?.Find(message.target);
            if(actor==null || actor.owner!=session.LocalOwner || actor.generation!=message.generation || actor.lifecycleSequence!=message.lifecycle) return;
            if(session.Pause.IsPaused(actor.level)) {pending.Add(actor.level,()=>ReceiveFriendlyHit(message));return;}
            var attack=JsonUtility.FromJson<AttackEvent>(message.attackJson);
            if(!FriendlyFireDecision.UsesAttacker(attack,actor) || !AttackScope.CanAffect(attack,actor,session.World.friendlyFire)) return;
            if(damage.Apply(actor,attack,true)) {AttackerDecidedHits++;session.PublishActor(actor);}
        }
    }
}
