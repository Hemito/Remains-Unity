using System;
using System.Collections.Generic;
using System.Linq;
using Mirror;
using Remains.Domain;
using UnityEngine;

namespace Remains.Networking
{
    public struct ProjectileLaunchMessage : NetworkMessage {public string json;}
    public struct ProjectileRejectedMessage : NetworkMessage {public string id,reason;public Remains.Content.WeaponRequirementFailure weaponRequirement;}
    public struct ProjectileProgressMessage : NetworkMessage
    {public string id;public int generation;public uint sequence;public float traveled;public uint phoenixSample;public float phoenixAt;public bool finished;public ushort[] bearings;}
    public sealed partial class SessionProjectiles
    {
        private readonly CoopSession session;
        private readonly HashSet<string> pending=new(),localEffects=new();
        // Host only: when each flight finished (transient; a flight loaded finished is stamped when first seen).
        private readonly Dictionary<string,double> finishedAt=new(StringComparer.Ordinal);
        private readonly List<ProjectileState> expired=new();
        // A finished flight stays long enough for late hit reports of other peers (cross-connection, about a round trip);
        // the count cap bounds a burst. Both used to be only a 256-flight cap: ~2 minutes of shots in every tick and copy.
        private const double FinishedRetentionSeconds=10;
        private const int FinishedRetentionCap=256;
        public SessionProjectiles(CoopSession session) {this.session=session;}
        public void RegisterServer() {finishedAt.Clear();session.RegisterServerHandler<ProjectileProgressMessage>(Remains.Networking.MessageTiming.Server<ProjectileProgressMessage>(Progress));}
        public event Action Launched;
        public event Action<string> Confirmed;
        public event Action<string> Rejected;
        public bool IsPending(string id)=>pending.Contains(id);
        public bool AcceptEcho(string id)=>!localEffects.Remove(id);
        public void ResetClient() {pending.Clear();localEffects.Clear();}
        public void BeginLocal(AttackEvent attack,float speedMultiplier=1f)
        {
            var state=ProjectileLaunch.Create(attack,Remains.Content.WeaponCatalog.Get(attack.weapon),speedMultiplier);
            if(!pending.Add(attack.id)) throw new InvalidOperationException("Повтор локального запуска: "+attack.id);
            localEffects.Add(attack.id);session.World.projectiles.Add(state);Launched?.Invoke();
        }
        public void RegisterClient()
        {
            NetworkClient.RegisterHandler<ProjectileLaunchMessage>(Remains.Networking.MessageTiming.Client<ProjectileLaunchMessage>(message=>
                ReceiveLaunch(Remains.Serialization.StateJson.FromJson<ProjectileState>(message.json))));
            NetworkClient.RegisterHandler<ProjectileRejectedMessage>(Remains.Networking.MessageTiming.Client<ProjectileRejectedMessage>(ReceiveRejection));
            NetworkClient.RegisterHandler<ProjectileProgressMessage>(Remains.Networking.MessageTiming.Client<ProjectileProgressMessage>(message=>
        {
            var flight=session.World?.projectiles.Find(p=>p.launch.id==message.id);
            if(flight!=null) ProjectileLifecycle.AcceptProgress(flight,flight.owner,message.generation,message.sequence,message.traveled,message.finished,message.bearings);
        }));
        }
        public void SuppressLocalEcho(string id)=>localEffects.Add(id);
        private void ReceiveLaunch(ProjectileState state)
        {
            if(session.SharedHostWorld) return;
            if(session.World==null) return;
            state.Path();
            bool wasPending=pending.Remove(state.launch.id);
            if(wasPending) Confirmed?.Invoke(state.launch.id);
            var existing=session.World.projectiles.Find(p=>p.launch.id==state.launch.id);
            if(existing!=null)
            {
                if(!wasPending) return;
                // A recovery snapshot may have arrived with newer confirmed progress.
                if(existing.generation>state.generation || existing.generation==state.generation && existing.sequence>state.sequence)
                {
                    if(existing.generation==state.generation)
                    {
                        existing.launch.friendlyFireDecision=state.launch.friendlyFireDecision;
                        existing.launch.progressionDamageMultiplier=state.launch.progressionDamageMultiplier;
                        existing.launch.progressionFlatDamage=state.launch.progressionFlatDamage;
                        existing.launch.ammoVariant=state.launch.ammoVariant;
                        existing.launch.progressionArmorPiercing=state.launch.progressionArmorPiercing;
                        existing.launch.disintegrationChance=state.launch.disintegrationChance;
                        existing.launch.projectileAccuracy=state.launch.projectileAccuracy;
                        existing.launch.weaponImpact=state.launch.weaponImpact;
                        existing.launch.criticalHit=state.launch.criticalHit;
                    }
                    Launched?.Invoke();return;
                }
                session.World.projectiles.Remove(existing);
            }
            session.World.projectiles.Add(state);Launched?.Invoke();
        }
        private void ReceiveRejection(ProjectileRejectedMessage message)
        {
            session.FinishWeaponShot(message.id);
            pending.Remove(message.id);localEffects.Remove(message.id);
            session.World?.projectiles.RemoveAll(p=>p.launch.id==message.id);
            Rejected?.Invoke(message.id);
            if(message.reason=="sats-skip") return;
            session.ShowNotice(Remains.Content.ProgressionCatalog.WeaponRequirementNotice(
                message.weaponRequirement,nameof(SessionProjectiles))??WeaponConditionNotice(message.reason));
        }

        private static string WeaponConditionNotice(string reason)
        {
            const string prefix="weapon-condition:";
            if(reason==null || !reason.StartsWith(prefix,StringComparison.Ordinal)) return reason;
            int separator=reason.IndexOf(':',prefix.Length);
            if(separator<0) return reason;
            const string context=nameof(SessionProjectiles);
            return reason.Substring(prefix.Length,separator-prefix.Length) switch
            {
                nameof(WeaponFireCondition.Broken)=>Remains.Content.GameLocalization.Text(
                    "info:brokenWeapon[0]/n[0]","Оружие @1 сломано",context)
                    .Replace("@1",Remains.Content.ItemTextCatalog.Load().Name(reason.Substring(separator+1),context)),
                nameof(WeaponFireCondition.Jammed)=>Remains.Content.GameLocalization.Text(
                    "info:weaponJammed[0]/n[0]","Оружие заклинило",context),
                nameof(WeaponFireCondition.Misfire)=>Remains.Content.GameLocalization.Text(
                    "info:misfire[0]/n[0]","Осечка!",context),
                _=>reason
            };
        }
        internal static bool HasLaunch(WorldState world,string id)
            => world.completedTransactions.Contains("projectile:"+id) ||
                world.projectiles.Any(flight=>flight.launch.id==id);

        internal static bool CanJoinVolley(WorldState world,AttackEvent pellet,int pellets)
        {
            if(pellet.volley==null || pellets<=1 || HasLaunch(world,pellet.id)) return false;
            var first=world.projectiles.Find(flight=>flight.launch.id==pellet.volley)?.launch;
            return first!=null && first.volley==null && first.attacker==pellet.attacker &&
                first.weapon==pellet.weapon && first.weaponItem==pellet.weaponItem && first.level==pellet.level &&
                world.projectiles.Count(flight=>flight.launch.volley==pellet.volley)<pellets-1;
        }

        public bool Launch(AttackEvent attack,float speedMultiplier=1f)
        {
            var world=session.ServerWorld;
            string key="projectile:"+attack.id;
            if(HasLaunch(world,attack.id)) return false;
            var definition=Remains.Content.WeaponCatalog.Get(attack.weapon);
            var state=ProjectileLaunch.Create(attack,definition,speedMultiplier);
            world.projectiles.Add(state);world.completedTransactions.Add(key);
            // Gameplay deltas are live state. Existing 3-second recovery checkpoints persist
            // them together with actor damage; a shot does not write/send the whole save.
            world.revision++;
            session.BroadcastState(new ProjectileLaunchMessage {json=Remains.Serialization.StateJson.ToJson(state)});
            if(session.SharedHostWorld) Launched?.Invoke();
            return true;
        }
        public bool IsDecisionOwner(string owner,AttackEvent attack)
        {
            var flight=session.ServerWorld?.projectiles.Find(p=>p.launch.id==attack.id);
            return flight!=null && flight.owner==owner && flight.launch.attacker==attack.attacker &&
                flight.launch.weapon==attack.weapon && flight.launch.level==attack.level && flight.launch.sourcePlayer==attack.sourcePlayer &&
                flight.launch.friendlyFireDecision==attack.friendlyFireDecision && FactoryEnemyScaling.Same(flight.launch.factoryEnemy,attack.factoryEnemy);
        }
        private void Progress(NetworkConnectionToClient connection,ProjectileProgressMessage message)
        {
            var actor=session.ConnectedActor(connection);
            var flight=session.ServerWorld?.projectiles.Find(p=>p.launch.id==message.id);
            float previous=flight?.traveled??0;
            if(actor==null || flight==null || session.Pause.IsServerPaused(flight.launch.level) ||
                !ProjectileLifecycle.AcceptProgress(flight,actor.owner,message.generation,message.sequence,message.traveled,message.finished,message.bearings)) return;
            if(message.phoenixSample!=0)session.AcceptPhoenixContact(flight,message.phoenixSample,message.phoenixAt,previous);
            session.BroadcastState(message);
            if(session.Mechanisms.Trials?.HasTargets(flight.launch.level)==true && flight.traveled>previous)
            {
                var path=flight.Path();
                var type=Remains.Content.WeaponCatalog.Get(flight.launch.weapon).damageType;
                if(session.Mechanisms.Trials.Flight(flight.launch.level,path.PositionAt(previous),path.Position,type,
                    session.CurrentServerInteractionRoom(flight.launch.level),session.LevelTime.ReadServer(flight.launch.level)))session.CommitWorld();
            }
            if(!flight.finished) return;
            PruneFinished(session.ServerWorld,Time.unscaledTimeAsDouble);
            session.ServerWorld.revision++;
            var launch=flight.launch;
            string effect=Remains.Content.WeaponCatalog.Get(launch.weapon).impactBlast;
            if(string.IsNullOrEmpty(effect)) return;
            // AcceptProgress принимает завершение ровно один раз, включая смену владельца.
            var point=flight.Path().Position;
            var blast=new AttackEvent {id="impact:"+launch.id,weapon=effect,
                level=launch.level,attacker=launch.attacker,sourcePlayer=launch.sourcePlayer,
                friendlyFireDecision=launch.friendlyFireDecision,sourceOwner=launch.sourceOwner,
                ammoVariant=launch.ammoVariant,progressionDamageMultiplier=launch.progressionDamageMultiplier,
                originX=point.x,originY=point.y,endX=point.x,endY=point.y};
            if(EnclaveWing.Rocket(launch.attacker,launch.weapon))
                blast.progressionDamageMultiplier=(launch.progressionDamageMultiplier??1)*.6f;
            if(GasPulse.Handles(effect))
            {
                blast.factoryEnemy=launch.factoryEnemy;
                StartCloud(blast);
            }
            else session.DeathBlasts.Detonate(blast,projectile:true);
        }
        // Drops finished flights past the retention, with their launch key: while the flight exists Launch already refuses
        // the same attack, and no other code reads projectile keys, so the journal no longer grows by one entry per shot.
        private void PruneFinished(WorldState world,double now)
        {
            int finished=0;
            foreach(var flight in world.projectiles) if(flight.finished) {finished++;if(!finishedAt.ContainsKey(flight.launch.id)) finishedAt.Add(flight.launch.id,now);}
            expired.Clear();
            foreach(var flight in world.projectiles)
                if(flight.finished && (now-finishedAt[flight.launch.id]>=FinishedRetentionSeconds || finished-expired.Count>FinishedRetentionCap)) expired.Add(flight);
            foreach(var flight in expired)
            {
                world.projectiles.Remove(flight);world.completedTransactions.Remove("projectile:"+flight.launch.id);finishedAt.Remove(flight.launch.id);
            }
        }
        public void Publish(ProjectileState state,float traveled,bool finished,ushort[] bearings=null,uint phoenixSample=0,float phoenixAt=0)
        {
            state.sequence++;
            session.SendToServer(new ProjectileProgressMessage {id=state.launch.id,generation=state.generation,sequence=state.sequence,traveled=traveled,finished=finished,bearings=bearings,phoenixSample=phoenixSample,phoenixAt=phoenixAt});
        }
    }
}
