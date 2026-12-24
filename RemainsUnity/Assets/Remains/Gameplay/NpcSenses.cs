using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Gameplay
{
    public sealed class NpcSenses
    {
        private readonly CoopSession session;
        private static readonly bool traceHearing=Array.IndexOf(Environment.GetCommandLineArgs(),"-remainsHearing")>=0;
        private readonly SimulationGeometry geometry;
        private readonly Dictionary<string,NpcPerception> policies=new(StringComparer.Ordinal);
        private readonly Dictionary<string,float> elapsed=new(StringComparer.Ordinal);
        private readonly Dictionary<string,(string level,int lifecycle,double expires)> reveals=new(StringComparer.Ordinal);
        private IReadOnlyCollection<PropState> heldProps;
        private readonly Dictionary<(string level,string owner),PropState> propHolders=new();
        private readonly Dictionary<(string level,string actor),(MineState mine,GrenadeState grenade,float halfHeight)> throwableHolders=new();
        internal readonly LevitatedObjects Levitated=new();
        private const float RevealDecayPerSecond=150f; // Unit: five points per source tick at 30 Hz.
        private readonly HashSet<string> noLightWarned=new(StringComparer.Ordinal);
        private readonly Func<ActorState,float> brightness;
        // How lit a point of a level is on this computer, null without the light of that level.
        public Func<string,Vector2,float?> LevelBrightness {get;set;}
        private string reconciledWorld,reconciledOwner;
        private bool initialized;
        public NpcSenses(CoopSession session,SimulationGeometry geometry)
        {
            this.session=session;this.geometry=geometry;brightness=Brightness;
            session.AttackReceived+=Hear;
            session.Changed+=Reconcile;
            Reconcile();
        }
        private void Reconcile()
        {
            string world=session.World?.worldId,owner=session.LocalOwner;
            bool same=initialized && reconciledWorld==world && reconciledOwner==owner;
            initialized=true;reconciledWorld=world;reconciledOwner=owner;
            if(!same) {elapsed.Clear();reveals.Clear();}
            heldProps=session.HeldBodiesForRefresh();
            if(!same || session.LastChange.Any(WorldChangeKind.Skeleton|WorldChangeKind.Mines))
                ReconcileThrowableHolders(session.World);
            if(same && session.World!=null && session.LastChangedParts!=null && !session.LastChange.Any(WorldChangeKind.Identity))
            {
                foreach(string part in session.LastChangedParts)
                {
                    if(!part.StartsWith("actors:",StringComparison.Ordinal)) continue;
                    string id=part.Substring(7);var actor=session.World.Find(id);
                    if(actor==null || actor.owner!=session.LocalOwner || actor.down) elapsed.Remove(id);
                    PreparePolicy(actor);
                }
                return;
            }
            var remove=new List<string>();
            foreach(var id in elapsed.Keys)
            {
                var actor=session.World?.Find(id);
                if(actor==null || actor.owner!=session.LocalOwner || actor.down) remove.Add(id);
            }
            foreach(var id in remove) elapsed.Remove(id);
            if(session.World==null) return;
            foreach(var actor in session.World.actors)
                PreparePolicy(actor);
        }
        private void ReconcileThrowableHolders(WorldState world)
        {
            throwableHolders.Clear();
            if(world==null) return;
            foreach(var mine in world.mines)
                if(mine.holder!=null) throwableHolders[(mine.level,mine.holder)]=(mine,null,MineRules.Profile(mine).height*.5f);
            foreach(var grenade in world.grenades)
                if(grenade.holder!=null) throwableHolders[(grenade.level,grenade.holder)]=(null,grenade,0);
        }

        public void UpdatePlayerReveal(IReadOnlyList<ActorState> players)
        {
            Levitated.Clear();propHolders.Clear();
            foreach(var prop in heldProps)
                if(prop.held && prop.movable && prop.hasPhysicalBody && prop.owner!=null)
                    propHolders[(prop.level,prop.owner)]=prop;
            foreach(var player in players)
            {
                float reveal=MovementReveal(player.vx,player.vy);
                if(reveal>0f)reveal*=EquippedArmorProtection.Visibility(player);
                if(HasObjectHold(player))
                {
                    reveal=Mathf.Max(reveal,200f);
                    if(propHolders.TryGetValue((player.level,player.owner),out var prop))Levitated.Add(player,prop.Center);
                    if(throwableHolders.TryGetValue((player.level,player.id),out var item))
                    {
                        if(item.mine is {triggered:false} mine && mine.holder==player.id && mine.damageHealth!=0)
                            Levitated.Add(player,mine.Position+Vector2.up*item.halfHeight,mine);
                        if(item.grenade is {shattered:false} grenade && grenade.holder==player.id)
                            Levitated.Add(player,grenade.Position);
                    }
                }
                if(reveal>0f) RaiseReveal(player,reveal);
            }
        }

        private bool HasObjectHold(ActorState player)
            =>player.connected && !player.down && (propHolders.ContainsKey((player.level,player.owner)) ||
                throwableHolders.ContainsKey((player.level,player.id)));

        public static float MovementReveal(float vx,float vy,float armorSneak=0f)
        {
            const float threshold=10f*30f/50f;
            return Mathf.Abs(vx)>threshold || Mathf.Abs(vy)>threshold?200f*(1f-armorSneak):0f;
        }

        public void UpdateBodyHoldReveal(ActorState body)
        {
            var holder=BodyRevealSource(session.World,body);
            if(holder!=null)
            {
                RaiseReveal(holder,200f);
                Levitated.Add(holder,body.BodyPosition+Vector2.up*(Anatomy.Movement(body).height*.5f));
            }
        }

        public static ActorState BodyRevealSource(WorldState world,ActorState body)
        {
            if(!ActorHoldRules.Active(body) || !ActorPresence.IsPresent(body)) return null;
            var holder=world.Find(body.hold.holder);
            return holder!=null && holder.player && holder.connected && !holder.down && holder.level==body.level
                ? holder : null;
        }

        private void RaiseReveal(ActorState source,float amount)
        {
            if(session.Pause.IsPaused(source.level) || !session.LevelTime.HasLocal(source.level)) return;
            double expiry=session.LevelTime.ReadLocal(source.level)+Mathf.Max(amount,CurrentReveal(source))/RevealDecayPerSecond;
            reveals[source.id]=(source.level,source.lifecycleSequence,expiry);
        }
        internal float MaxHearingDistance {get;private set;}
        private void PreparePolicy(ActorState actor)
        {
            if(actor==null || actor.player || policies.ContainsKey(actor.actorType)) return;
            var definition=ActorTypes.Get(actor.actorType);
            if(!definition.combatAi)return;
            policies.Add(definition.id,new NpcPerception(definition.perception,definition.behavior==NpcCreatureBehaviours.Hellhound));
            MaxHearingDistance=Mathf.Max(MaxHearingDistance,definition.perception.hearingDistance);
        }
        private readonly List<ActorState> nearby=new();
        internal readonly GuardAlarm Guards=new();
        internal bool TrackPhoenix(ActorState actor,ActorState bird)
        {
            if(bird==null || !PhoenixTarget.CanAnswer(actor))return false;
            if(!policies.TryGetValue(actor.actorType,out var policy))
                throw new InvalidOperationException($"Нет политики восприятия: actor={actor.id}, type={actor.actorType}.");
            return TrackPhoenix(actor,bird,policy,geometry.Get(actor.level));
        }
        bool TrackPhoenix(ActorState actor,ActorState bird,NpcPerception policy,RoomLayout room)=>
            policy.TrackPhoenix(actor,bird,(from,to)=>RoomVisibility.Clear(room,from,to),
                NpcCreatureBehaviours.Mechanical(ActorTypes.Get(actor.actorType).behavior)?null:brightness,
                room.TurretSightScale(actor));
        // The controller publishes a change before continuing under the same ownership.
        public bool Step(ActorState actor,float dt,IReadOnlyList<ActorState> players=null,ActorFrameIndex index=null,ActorState bird=null)
        {
            elapsed.TryGetValue(actor.id,out float seconds);seconds+=dt;
            if(seconds<.1f) {elapsed[actor.id]=seconds;return false;}
            elapsed[actor.id]=0;
            if(!policies.TryGetValue(actor.actorType,out var perception))
                throw new InvalidOperationException($"Нет политики восприятия: actor={actor.id}, type={actor.actorType}.");
            string previous=actor.target;
            bool knewPosition=actor.perception.hasKnownPosition;
            var room=geometry.Get(actor.level);
            if(bird!=null && actor.target==bird.id && TrackPhoenix(actor,bird,perception,room))return false;
            if(previous!=null && ZombiePull.Enabled(ActorTypes.Get(actor.actorType).raider?.zombieSuper??0) &&
                perception.TrackPullAttacker(actor,index!=null?index.Find(previous):session.World.Find(previous),room,brightness))return false;
            if(actor.turretControl==TurretControl.Allied)
            {
                if(index==null) throw new InvalidOperationException("Нет индекса целей турели "+actor.id);
                index.NearbyNpcs(actor,ActorTypes.Get(actor.actorType).perception.sightDistance,nearby);
                players=nearby;
            }
            else if(NpcPost.Guard(actor))
            {
                // Unit.findCel проверяет только того, кто задел охранника.
                nearby.Clear();
                if(actor.target!=null && (index!=null?index.Find(actor.target):session.World.Find(actor.target)) is {} attacker)
                    nearby.Add(attacker);
                players=nearby;
            }
            perception.Step(actor,actor.perception,players??session.World.actors,(from,to)=>RoomVisibility.Clear(room,from,to),seconds,
                NpcCreatureBehaviours.Mechanical(ActorTypes.Get(actor.actorType).behavior)?null:brightness,
                (subject,distance)=>
                {
                    float radius=ProgressionCatalog.Original.FootstepNoiseRadius(subject.progression,subject.vx);
                    return radius>0f && distance<=radius*radius &&
                        ActorTerrainMotion.Supported(room,Anatomy.Movement(subject),subject.Position)?radius:0f;
                },CurrentReveal,room.TurretSightScale(actor),room.ObservationOffset(actor.id));
            Guards.Relay(actor,perception,room);
            return previous!=actor.target || knewPosition!=actor.perception.hasKnownPosition;
        }
        // The owner of an NPC plays near it, so its computer has that light. Without it the NPC sees as in full light.
        private float Brightness(ActorState subject)
        {
            var read=LevelBrightness?.Invoke(subject.level,subject.BodyPosition+Vector2.up*PhoenixTarget.AimHeight(subject,.8f));
            if(read.HasValue) return read.Value;
            if(noLightWarned.Add(subject.level))
                Debug.LogWarning($"Зрение NPC: на этом компьютере нет света уровня {subject.level}, NPC видят как на свету.");
            return 1;
        }
        internal bool TrackPullAttacker(ActorState actor,ActorState attacker)=>
            policies[actor.actorType].TrackPullAttacker(actor,attacker,geometry.Get(actor.level),brightness);

        public void Alarm(ActorState actor,ActorState attacker)
        {
            if(!policies.TryGetValue(actor.actorType,out var perception))
                throw new InvalidOperationException($"Нет политики восприятия: actor={actor.id}, type={actor.actorType}.");
            var room=geometry.Get(actor.level);
            perception.Alarm(actor,actor.perception,attacker,(from,to)=>RoomVisibility.Clear(room,from,to));
        }
        private void Hear(AttackEvent attack)
        {
            var source=session.World?.Find(attack.attacker);
            // A volley is one sound: its pellets leave from one point (attack.volley names the first shot).
            if(attack.volley!=null || source==null || !source.player || !source.connected || session.Pause.IsPaused(attack.level) ||
                WeaponCatalog.Get(attack.weapon).projectileSpeed<=0) return;
            float reveal=ProgressionCatalog.Original.ShotReveal(attack.weapon);
            if(reveal>0f && source.level==attack.level) RaiseReveal(source,reveal);
            EmitNoise(attack.id,attack.level,new Vector2(attack.originX,attack.originY),false);
        }

        public void EmitNoise(string eventId,string level,Vector2 origin,bool siren,IReadOnlyList<ActorState> listeners=null,bool laser=false,
            float? noiseVolume=null,Rect? bounds=null,string exclude=null)
        {
            var room=geometry.Find(level);
            if(room==null) return; // No active simulation on this level.
            foreach(var actor in listeners??session.World.actors)
            {
                if(actor.player || NpcPost.Guard(actor) || actor.level!=level || actor.owner!=session.LocalOwner ||
                    !policies.TryGetValue(actor.actorType,out var perception)) continue;
                if((exclude!=null && actor.id==exclude) || (bounds.HasValue && !bounds.Value.Contains(actor.Position)))continue;
                var result=perception.ListenToBroadcast(room,actor,eventId,level,origin,siren,laser,noiseVolume);
                if(traceHearing)
                    Debug.Log($"Слух NPC: событие={eventId}, уровень={level}, слушатель={actor.id}, тип={actor.actorType}, расстояние={Vector2.Distance(origin,actor.Position):F2}, результат={result}.");
                if(result==HearingResult.New) {actor.revision++;session.PublishActor(actor);}
            }
        }

        private float CurrentReveal(ActorState source)
        {
            if(!reveals.TryGetValue(source.id,out var reveal)) return 0f;
            if(reveal.level==source.level && reveal.lifecycle==source.lifecycleSequence && session.LevelTime.HasLocal(source.level))
            {
                double seconds=reveal.expires-session.LevelTime.ReadLocal(source.level);
                if(seconds>0d) return (float)(seconds*RevealDecayPerSecond);
            }
            reveals.Remove(source.id);
            return 0f;
        }
    }
}
