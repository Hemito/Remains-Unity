using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirror;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Networking
{
    public struct HazardActionRequest : NetworkMessage {public string world,actor,hazard;public int generation,lifecycle;public bool closed;}
    public struct HazardActionReply : NetworkMessage {public string hazard,reason,skill;public bool accepted;public int rank;}
    // What happened to a trap or charge, for every client's sound and animation (a removal alone does not say why).
    public struct HazardEventMessage : NetworkMessage {public string hazard,definition,level,kind;public float x,y;}
    public struct HazardHitRequest : NetworkMessage {public string json;}
    public struct HazardHitRejected : NetworkMessage {public string hazard,reason;}
    [Serializable] public sealed class HazardHitRequestData : AttackContactRequest {public string hazard;}

    // The host simulates the traps and charges of levels with a connected player (UnitTrap/UnitDamager.control): an
    // open trap checks the actors every TrapSensePeriod and bites the first that springs it, breaking itself; damage
    // from attacks and explosions wears hazards down, and a destroyed charge explodes through the common explosion path
    // (its blast damages the hazards around it in turn). Players disarm and rearm through requests the host checks.
    public sealed class SessionHazards
    {
        public const string Laser="laser",LaserQuiet="laserQuiet";
        internal static void EmitLaser(string id,string level,Vector2 origin,bool noise)
            =>NetworkServer.SendToAll(new HazardEventMessage {hazard=id,level=level,kind=noise?Laser:LaserQuiet,x=origin.x,y=origin.y});

        public const string Snap="snap",Rearm="rearm",Disarm="disarm",Bite="bite",Break="break",Ring="ring";
        private readonly List<HazardState> rings=new(),signals=new(),spent=new();
        private readonly CoopSession session;
        internal event Action<MineState,AttackEvent> MineDamaged;
        private readonly Dictionary<string,float> senseClocks=new(StringComparer.Ordinal);   // host-local, not saved
        private readonly List<(HazardState trap,ActorState victim)> bites=new();
        private readonly ActiveLevelSchedule<HazardState> schedule=new(item=>item.level);
        private readonly ConnectedPlayers connected=new();
        private readonly Queue<(HazardState hazard,float amount)> damage=new();
        private readonly DoorDamageAttackLedger ledger=new();
        private readonly HashSet<string> resolvedHits=new(StringComparer.Ordinal);private readonly Queue<string> resolvedOrder=new();
        private readonly HashSet<string> reported=new(StringComparer.Ordinal);private string clientWorld;
        private string pending;
        private double deadline;
        public int Bites {get;private set;}
        public int Explosions {get;private set;}
        public int Actions {get;private set;}
        public int Hits {get;private set;}
        public bool Pending=>pending!=null;
        public event Action<HazardEventMessage> EventHeard;
        public SessionHazards(CoopSession session) {this.session=session;}
        public void ResetServer() {schedule.Clear();rings.Clear();senseClocks.Clear();bites.Clear();damage.Clear();ledger.Clear();resolvedHits.Clear();resolvedOrder.Clear();}

        public void RegisterServer()
        {
            ResetServer();
            session.RegisterServerHandler<HazardActionRequest>(MessageTiming.Server<HazardActionRequest>(ReceiveAction));
            session.RegisterServerHandler<HazardHitRequest>(MessageTiming.Server<HazardHitRequest>(ReceiveHit));
        }
        public void RegisterClient()
        {
            pending=null;reported.Clear();clientWorld=null;
            NetworkClient.RegisterHandler<HazardActionReply>(MessageTiming.Client<HazardActionReply>(reply=>
            {
                if(reply.hazard!=pending) return;
                pending=null;
                if(!reply.accepted && !string.IsNullOrEmpty(reply.skill)) session.ShowNotice(SkillNotice(reply.skill,reply.rank));
                else if(!reply.accepted && !string.IsNullOrEmpty(reply.reason)) session.ShowNotice(reply.reason);
            }));
            NetworkClient.RegisterHandler<HazardEventMessage>(MessageTiming.Client<HazardEventMessage>(message=>EventHeard?.Invoke(message)));
            NetworkClient.RegisterHandler<HazardHitRejected>(MessageTiming.Client<HazardHitRejected>(reply=>
                Debug.LogWarning($"Контакт с ловушкой отклонён: ловушка={reply.hazard}, причина={reply.reason}.")));
        }

        // ---- Disarming and rearming --------------------------------------------------------------------------------
        private static string SkillNotice(string skill,int rank)
        {
            return GameLocalization.SkillRequirement(skill,skill=="sneak"?"Скрытность":skill=="repair"?"Ремонт":"Взрывчатка",rank,nameof(SessionHazards));
        }

        public bool RequestAction(string hazardId)
        {
            var actor=session.LocalActor;var hazard=session.World?.hazards.Find(h=>h.id==hazardId);
            if(actor==null || !NetworkClient.isConnected) return false;
            if(Pending) {session.ShowNotice("Действие с ловушкой ещё подтверждается…");return false;}
            if(session.Pause.IsPaused(actor.level)) {session.ShowNotice("Локация на паузе.");return false;}
            string reason=hazard==null?"Ловушка больше недоступна.":HazardRules.DisarmRejection(hazard,actor,HazardRules.Profile(hazard));
            if(reason!=null) {session.ShowNotice(reason);return false;}
            var requirement=HazardRules.SkillRequirement(hazard,HazardRules.Profile(hazard));
            if(!HazardRules.MeetsSkillRequirement(actor,requirement.skill,requirement.rank))
            {session.ShowNotice(SkillNotice(requirement.skill,requirement.rank));return false;}
            pending=hazard.id;deadline=Time.unscaledTimeAsDouble+10;
            session.PublishActor(actor);
            session.SendToServer(new HazardActionRequest {world=session.World.worldId,actor=actor.id,hazard=hazard.id,generation=actor.generation,lifecycle=actor.lifecycleSequence,closed=hazard.closed});
            return true;
        }
        public void StepClient()
        {
            if(!Pending || Time.unscaledTimeAsDouble<deadline) return;
            Debug.LogWarning($"Подтверждение действия с ловушкой не получено: мир={session.World?.worldId}, ловушка={pending}.");
            pending=null;session.ShowNotice("Подтверждение не получено. Проверьте подключение.");
        }
        private void ReceiveAction(NetworkConnectionToClient connection,HazardActionRequest request)
        {
            var world=session.ServerWorld;var actor=session.ConnectedActor(connection);
            var hazard=world?.hazards.Find(h=>h.id==request.hazard);
            string reason=world==null || request.world!=world.worldId || actor==null || request.actor!=actor.id ||
                actor.generation!=request.generation || actor.lifecycleSequence!=request.lifecycle?"Действие отменено: мир или персонаж изменился.":
                hazard==null?"Ловушка больше недоступна.":session.Pause.IsServerPaused(hazard.level)?"Локация на паузе.":
                HazardRules.DisarmRejection(hazard,actor,HazardRules.Profile(hazard));
            if(reason==null && !MineRules.DisarmPathClear(session.CurrentServerInteractionRoom(actor.level),actor,HazardRules.Bounds(hazard,HazardRules.Profile(hazard))))
                reason=HazardRules.Profile(hazard).title+": не видно.";
            if(reason!=null) {connection.Send(new HazardActionReply {hazard=request.hazard,reason=reason});return;}
            if(hazard.closed!=request.closed)
            {connection.Send(new HazardActionReply {hazard=request.hazard});return;}
            var profile=HazardRules.Profile(hazard);string kind;
            var requirement=HazardRules.SkillRequirement(hazard,profile);
            if(!HazardRules.MeetsSkillRequirement(actor,requirement.skill,requirement.rank))
            {connection.Send(new HazardActionReply {hazard=request.hazard,skill=requirement.skill,rank=requirement.rank});return;}
            bool levelHazard=hazard.side==MineRules.LevelSide;
            if(profile.kind==HazardRules.Chime || HazardRules.Sensor(profile.kind))
            {
                hazard.closed=true;kind=Disarm;senseClocks.Remove(hazard.id);WorldChanges.Mark(world,hazard);
            }
            else if(profile.kind==HazardRules.Trap && !hazard.closed)
            {
                // UnitTrap.disarm on an open trap: klac — it snaps shut without biting anyone.
                hazard.closed=true;kind=Snap;WorldChanges.Mark(world,hazard);
            }
            else if(profile.kind==HazardRules.Trap)
            {
                // A shut trap rearmed: it is the player's from now on (fraction F_PLAYER, rearm saved).
                hazard.closed=false;hazard.side=MineRules.PlayerSide;hazard.author=actor.id;kind=Rearm;
                senseClocks.Remove(hazard.id);WorldChanges.Mark(world,hazard);
            }
            else
            {
                // UnitDamager.disarm (tip 3): removed; the dynamite lies where it stood (LootGen.lootCont "bomb").
                List<ContainerState> drops;
                try {drops=PrepareDisarmDrops(world,hazard,profile);}
                catch(InvalidOperationException error)
                {
                    Debug.LogError($"Обезвреживание отменено: world={world.worldId}, hazard={hazard.id}, item={profile.disarmItem}. {error.Message}");
                    connection.Send(new HazardActionReply {hazard=hazard.id,reason="Не подготовлены данные добычи ловушки. Объект сохранён; подробности в журнале."});return;
                }
                world.hazards.Remove(hazard);schedule.Removed(world.hazards,hazard);world.containers.AddRange(drops);kind=Disarm;
            }
            if(levelHazard) session.AwardSkillPractice(actor,requirement.skill);
            Actions++;
            session.CommitWorld();
            connection.Send(new HazardActionReply {hazard=hazard.id,accepted=true});
            Announce(hazard,kind);
        }
        public static List<ContainerState> PrepareDisarmDrops(WorldState world,HazardState hazard,HazardDefinition profile,Func<string,Vector2> sizeForItem=null,bool destroyed=false)
        {
            var drops=new List<ContainerState>();
            int count=profile.disarmCount;
            string loot=profile.disarmItem,ammo=null;
            if(profile.kind==HazardRules.Rack){loot=hazard.launcher.profile;count=LinkedTraps.Remaining(hazard);}
            if(profile.kind==HazardRules.Gun)
            {
                loot="item:frag";
                ammo=destroyed?null:WeaponCatalog.Get(hazard.launcher.profile).ammo;
                count=!string.IsNullOrEmpty(ammo) && LinkedTraps.Remaining(hazard)>0?2:1;
            }
            for(int i=0;i<count;i++)
            {
                string itemId=$"drop:hazard:{hazard.id}:{i}";
                if(WorldProps.Find(world,itemId)!=null)throw new InvalidOperationException("Предмет обезвреженной ловушки уже существует: "+itemId);
                var item=ammo!=null && i==1?ExportedContentCatalog.Load().CreateFormalItem(ammo,0,LinkedTraps.Remaining(hazard)):
                    ExportedContentCatalog.Load().CreateFormalItem(loot,0,1);
                var size=sizeForItem==null?DroppedItemTransfer.Size(item.definition):sizeForItem(item.definition);
                if(!float.IsFinite(size.x)||!float.IsFinite(size.y)||size.x<=0||size.y<=0)throw new InvalidOperationException("Неверный размер добычи ловушки: "+item.definition);
                float x=hazard.x+(i-(count-1)*.5f)*size.x;
                drops.Add(new ContainerState {id=itemId,definition="loose-item",presentationItem=item.definition,level=hazard.level,
                    x=x,y=hazard.y+size.y*.5f,width=size.x,height=size.y,anchorHeight=size.y*.5f,mass=.1f,generation=1,items=new List<ItemStack> {item}});
            }
            return drops;
        }
        private void Announce(HazardState hazard,string kind)=>
            NetworkServer.SendToAll(new HazardEventMessage {hazard=hazard.id,definition=hazard.definition,level=hazard.level,kind=kind,x=hazard.x,y=hazard.y});

        // ---- Traps -------------------------------------------------------------------------------------------------
        public void Step(float dt)
        {
            var world=session.ServerWorld;
            if(!NetworkServer.active || world==null || world.hazards.Count==0 || dt<=0) return;
            bool changed=false;rings.Clear();bites.Clear();signals.Clear();spent.Clear();connected.RefreshActors(session.ServerPlayers);
            var active=schedule.Select(world.hazards,connected);
            for(int index=0;index<active.Count;index++)
            {
                var hazard=active[index];
                if(hazard.closed || session.Pause.IsServerPaused(hazard.level)) continue;
                var profile=HazardRules.Profile(hazard);
                if(profile.kind==HazardRules.Charge) continue;
                if(hazard.launcher!=null)
                {
                    if(hazard.launcher.pending<=0)continue;
                    double now=session.LevelTime.ReadServer(hazard.level);
                    if(now<hazard.launcher.nextAt)continue;
                    var owner=NearbySimulationClient.Select(connected.AllPlayers,hazard.level,hazard.Position);
                    if(LinkedTraps.Fire(world,hazard,now,owner,LaunchShot))
                    {
                        changed=true;
                        if(LinkedTraps.Remaining(hazard)==0)spent.Add(hazard);
                    }
                    continue;
                }
                senseClocks.TryGetValue(hazard.id,out float clock);clock+=dt;
                if(clock<HazardRules.TrapSensePeriod) {senseClocks[hazard.id]=clock;continue;}
                senseClocks[hazard.id]=clock%HazardRules.TrapSensePeriod;
                if(HazardRules.Sensor(profile.kind))
                {
                    var room=profile.kind==HazardRules.Plate?session.CurrentServerInteractionRoom(hazard.level):null;
                    if(LinkedTraps.Sample(hazard,profile,connected.AllPlayers,room))
                    {
                        WorldChanges.Mark(world,hazard);changed=true;
                        if(hazard.occupied)signals.Add(hazard);
                    }
                    continue;
                }
                if(profile.kind==HazardRules.Chime)
                {
                    if(HazardRules.UpdateChime(hazard,profile,connected.AllPlayers))
                    {
                        WorldChanges.Mark(world,hazard);changed=true;
                        if(hazard.occupied)rings.Add(hazard);
                    }
                    continue;
                }
                // A level trap catches players only (HazardRules.Springs): ask the players, not every NPC of the level.
                var candidates=hazard.side==MineRules.LevelSide?connected.AllPlayers:world.actors;
                for(int i=0;i<candidates.Count;i++)
                    if(HazardRules.Springs(hazard,candidates[i],profile)) {bites.Add((hazard,candidates[i]));break;}
            }
            if(bites.Count==0 && !changed)return;
            foreach(var device in spent)
            {
                if(device.definition=="damshot")world.containers.AddRange(PrepareDisarmDrops(world,device,HazardRules.Profile(device)));
                world.hazards.Remove(device);schedule.Removed(world.hazards,device);
            }
            var attacks=new List<AttackEvent>();
            foreach(var (trap,victim) in bites)
            {
                // The snap bites the victim and breaks the trap (no corpse, trup 0).
                attacks.Add(HazardRules.Bite(trap,HazardRules.Profile(trap),victim,session.LocalOwner));
                world.hazards.Remove(trap);schedule.Removed(world.hazards,trap);senseClocks.Remove(trap.id);Bites++;
            }
            foreach(var sensor in signals)Signal(world,sensor);
            if(signals.Count>0)Resolve();
            session.CommitWorldAtFrameEnd();
            foreach(var attack in attacks) NetworkServer.SendToAll(AttackMessage.From(attack));
            foreach(var (trap,_) in bites) Announce(trap,Bite);
            foreach(var chime in rings) Announce(chime,Ring);
        }

        // ---- Damage ------------------------------------------------------------------------------------------------
        // Host: an explosion (grenade, mine, charge) damages every hazard its blast reaches.
        public void Blast(AttackEvent blast)
            =>Blast(blast,null);

        internal void Blast(AttackEvent blast,GrenadeCoverVolume[] cover)
        {
            var world=session.ServerWorld;
            if(world==null || blast==null) return;
            Enqueue(world,blast,cover);
            Resolve();
        }
        // Every hazard the blast reaches, with the blast's damage at its distance (ExplosionRules.Damage, as on actors).
        private void Enqueue(WorldState world,AttackEvent blast,GrenadeCoverVolume[] cover=null)
        {
            var weapon=WeaponCatalog.Get(blast.weapon);float factor=FactoryEnemyScaling.AttackFactor(blast);
            float radius=ExplosionRules.Radius(blast);
            float mineDamage=(weapon.damage+(blast.progressionFlatDamage??0f))*factor*(blast.progressionDamageMultiplier??1f);
            foreach(var mine in world.mines)
            {
                if(MineRules.ApplyBlastDamage(mine,blast,cover,weapon.damageType,mineDamage,radius))
                {
                    WorldChanges.Mark(world,mine);
                    session.CommitWorldAtFrameEnd();
                }
            }
            foreach(var hazard in world.hazards)
            {
                var profile=HazardRules.Profile(hazard);
                if(!HazardRules.InBlast(hazard,profile,blast)) continue;
                if(cover!=null && !GrenadeRules.BlastClear(cover,blast.End,HazardRules.ClosestBlastPoint(hazard,profile,blast.End))) continue;
                float amount=ExplosionRules.Damage(weapon.damage,ExplosionRules.Radius(blast),HazardRules.BlastDistance(hazard,profile,blast),blast.id,hazard.id)*factor;
                if(amount>0) damage.Enqueue((hazard,amount));
            }
        }
        void LaunchShot(AttackEvent attack)=>session.Projectiles.Launch(attack);

        void Signal(WorldState world,HazardState sensor)
        {
            if(!string.IsNullOrEmpty(HazardRules.Profile(sensor).snapSound))Announce(sensor,Ring);
            LinkedTraps.Signal(world,sensor,device=>ResolveCharge(world,device,HazardRules.Profile(device)));
        }

        internal void TriggerScript(HazardState hazard)
        {
            var world=session.ServerWorld;
            var profile=HazardRules.Profile(hazard);
            if(!world.hazards.Contains(hazard) || profile.kind!=HazardRules.Charge)
                throw new InvalidOperationException("Неверная цель события комнаты "+hazard.id);
            ResolveCharge(world,hazard,profile);
            Resolve();
        }

        private void ResolveCharge(WorldState world,HazardState hazard,HazardDefinition profile)
        {
            // A destroyed charge explodes (UnitDamager.dropLoot → iExpl); its blast reaches the hazards around it.
            var blast=HazardRules.Blast(hazard,profile);
            var hits=world.actors.Where(actor=>!actor.player && AttackScope.Includes(blast,actor) && HitGeometry.Contacts(actor,blast)).Select(actor=>actor.id).ToArray();
            var explosion=HazardRules.Detonate(world,hazard,hits);
            if(explosion==null)return;
            schedule.Removed(world.hazards,hazard);
            session.ApplyWallBlockBlast(explosion.attack);
            FactoryContentSources.Security(world,hazard.level)?.OnHazardEvent(world,hazard);
            Explosions++;
            session.CommitWorldAtFrameEnd();
            NetworkServer.SendToAll(AttackMessage.From(explosion.attack));
            Enqueue(world,explosion.attack);
        }

        private void Resolve()
        {
            var world=session.ServerWorld;bool changed=false;
            while(damage.Count>0)
            {
                var (hazard,amount)=damage.Dequeue();
                if(!world.hazards.Contains(hazard)) continue;
                var profile=HazardRules.Profile(hazard);
                changed=true;WorldChanges.Mark(world,hazard);
                if(!HazardRules.Damage(hazard,profile,amount)) continue;
                if(profile.kind is not (HazardRules.Charge or HazardRules.Rack))
                {
                    world.hazards.Remove(hazard);schedule.Removed(world.hazards,hazard);senseClocks.Remove(hazard.id);
                    if(HazardRules.Sensor(profile.kind) && !hazard.closed && !hazard.occupied)Signal(world,hazard);
                    if(profile.kind==HazardRules.Gun)world.containers.AddRange(PrepareDisarmDrops(world,hazard,profile,destroyed:true));
                    Announce(hazard,Break);
                    continue;
                }
                ResolveCharge(world,hazard,profile);
            }
            if(changed) session.CommitWorldAtFrameEnd();
        }

        // Client: an attack this client simulates touched hazards (as lamps: SessionLamps.ReportContacts).
        public void ReportContacts(AttackEvent attack,float limit,int projectileGeneration=0,Func<float,bool> reachable=null,
            Func<MineState,float,bool> acceptMine=null)
        {
            if(attack==null || session.World==null || !NetworkClient.isConnected ||
                session.World.hazards.Count==0 && session.World.mines.Count==0) return;
            var participant=session.LocalActor;var source=session.World.Find(attack.attacker);
            if(participant==null || participant.level!=attack.level || session.Pause.IsPaused(attack.level)) return;
            if(NpcNaturalAttack.IsNatural(attack) || WeaponCatalog.IsExplosive(attack.weapon)) return;
            var weapon=WeaponCatalog.Get(attack.weapon);
            if(weapon.projectileSpeed>0)
            {
                var flight=session.World.projectiles.Find(value=>value.launch?.id==attack.id);
                if(flight==null || flight.owner!=session.LocalOwner || flight.generation!=projectileGeneration) return;
            }
            else if(source==null || source.owner!=session.LocalOwner || attack.sourceOwner!=session.LocalOwner) return;
            if(clientWorld!=session.World.worldId) {reported.Clear();clientWorld=session.World.worldId;}
            foreach(var hazard in session.World.hazards)
            {
                if(hazard.level!=attack.level) continue;
                Report(hazard.id,HazardRules.Body(hazard,HazardRules.Profile(hazard)));
            }
            foreach(var mine in session.World.mines)
            {
                if(mine.level!=attack.level) continue;
                if(mine.damageHealth==0) continue;
                Report(mine.id,MineRules.HitBounds(mine,MineRules.Profile(mine)),mine);
            }

            void Report(string id,Rect bounds,MineState mine=null)
            {
                var entry=SurfaceContact.Entry(bounds,attack.Origin,attack.End,weapon.projectileSpeed>0?0:attack.radius);
                if(!entry.HasValue || entry.Value>limit || reachable!=null && !reachable(entry.Value)) return;
                if(mine!=null && acceptMine!=null && !acceptMine(mine,entry.Value)) return;
                if(!reported.Add(attack.id+"|"+id)) return;
                session.SendToServer(new HazardHitRequest {json=StateJson.ToJson(new HazardHitRequestData {world=session.World.worldId,hazard=id,
                    decisionActor=participant.id,decisionGeneration=participant.generation,decisionLifecycle=participant.lifecycleSequence,
                    sourceGeneration=source?.generation??0,sourceLifecycle=source?.lifecycleSequence??0,projectileGeneration=projectileGeneration,
                    attack=StateJson.Copy(attack)})});
            }
        }
        // Host: an accepted melee or instant attack may later report hazard contacts (CoopSession.RelayAttack).
        internal string RecordAccepted(AttackEvent attack,ActorState source)
        {
            if(NpcNaturalAttack.IsNatural(attack) || WeaponCatalog.IsExplosive(attack.weapon) || WeaponCatalog.Get(attack.weapon).projectileSpeed>0) return null;
            return ledger.Record(session.ServerWorld.worldId,source,attack);
        }
        private void ReceiveHit(NetworkConnectionToClient connection,HazardHitRequest message)
        {
            HazardHitRequestData request=null;
            try
            {
                request=StateJson.FromJson<HazardHitRequestData>(message.json);
                var world=session.ServerWorld;
                string reason=AttackContactRules.Validate(world,session.ConnectedActor(connection),request,ledger,"с ловушкой",null,out var weapon);
                if(reason!=null) throw new InvalidOperationException(reason);
                var hazard=world.hazards.Find(h=>h.id==request.hazard);
                if(hazard==null)
                {
                    ApplyMineContact(world,request,weapon);
                    return;
                }
                if(hazard.level!=request.attack.level) return;
                var profile=HazardRules.Profile(hazard);
                if(!SurfaceContact.Entry(HazardRules.Body(hazard,profile),request.attack.Origin,request.attack.End,weapon.projectileSpeed>0?0:request.attack.radius).HasValue)
                    throw new InvalidOperationException("Сегмент не касается ловушки.");
                if(session.Pause.IsServerPaused(hazard.level)) throw new InvalidOperationException("Локация ловушки на паузе.");
                if(!RecordHit(request.attack.id,hazard.id)) return;
                Hits++;
                damage.Enqueue((hazard,session.Rules.Damage.Calculate(request.attack.weapon,request.attack.speed)*FactoryEnemyScaling.AttackFactor(request.attack)));
                Resolve();
            }
            catch(Exception error) when(error is ArgumentException || error is InvalidOperationException || error is IOException)
            {
                connection.Send(new HazardHitRejected {hazard=request?.hazard,reason=error.Message});
                Debug.LogWarning($"Контакт с ловушкой отклонён: ловушка={request?.hazard}, атака={request?.attack?.id}, соединение={connection.connectionId}, причина={error.Message}.");
            }
        }

        private bool RecordHit(string attack,string target)
        {
            string key=attack+"|"+target;
            if(!resolvedHits.Add(key)) return false;
            resolvedOrder.Enqueue(key);
            if(resolvedOrder.Count>1024) resolvedHits.Remove(resolvedOrder.Dequeue());
            return true;
        }

        private void ApplyMineContact(WorldState world,HazardHitRequestData request,WeaponDefinition weapon)
        {
            var attack=request.attack;
            var mine=world.mines.Find(value=>value.id==request.hazard);
            if(mine==null || mine.level!=attack.level || session.Pause.IsServerPaused(mine.level)) return;
            var profile=MineRules.Profile(mine);
            float radius=weapon.projectileSpeed>0?0:attack.radius;
            var entry=SurfaceContact.Entry(MineRules.HitBounds(mine,profile),attack.Origin,attack.End,radius);
            if(!entry.HasValue) throw new InvalidOperationException("Сегмент не касается мины.");
            var room=session.CurrentServerInteractionRoom(mine.level);
            var canonical=weapon.projectileSpeed>0?world.projectiles.Find(value=>value.launch.id==attack.id)?.launch:attack;
            if(weapon.projectileSpeed>0)
            {
                attack.projectileAccuracy=canonical?.projectileAccuracy;
                if(!MineRules.AllowsProjectileContact(mine,attack,entry.Value)) return;
            }
            if(weapon.stopAtTerrain &&
                (weapon.meleeMotion!=null && !MeleeTerrainOcclusion.IsReachable(room,attack,entry.Value,true) ||
                 ShotObstacles.FirstContact(room,attack.Origin,attack.End,out _,radius) is float obstruction && obstruction<entry.Value))
                return;
            if(weapon.projectileSpeed>0 && weapon.stopAtFirstActor)
            {
                float terrain=weapon.stopAtTerrain?
                    ShotObstacles.FirstContact(room,attack.Origin,attack.End)??float.PositiveInfinity:float.PositiveInfinity;
                MineRules.FirstProjectileContact(world.mines,attack,terrain,out var nearest);
                if(nearest!=mine || AttackContacts.Capture(world.actors,attack,world.friendlyFire,true,entry.Value,
                    (target,fraction)=>ProjectileAccuracy.AllowsContact(attack,target,fraction)).Count>0)
                    return;
            }
            if(!RecordHit(attack.id,mine.id)) return;
            float amount=(session.Rules.Damage.Calculate(attack.weapon,attack.speed)+(canonical?.progressionFlatDamage??0f))*
                FactoryEnemyScaling.AttackFactor(attack)*(canonical?.progressionDamageMultiplier??1f);
            if(!MineRules.ApplyDamage(mine,profile,weapon.damageType,amount)) return;
            MineDamaged?.Invoke(mine,attack);
            if(weapon.meleeMotion!=null) session.ApplyMeleeMineWear(attack,mine);
            WorldChanges.Mark(world,mine);
            session.CommitWorldAtFrameEnd();
        }
    }
}
