using System;
using System.Collections.Generic;
using Mirror;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Networking
{
    public struct WallBlockHitMessage : NetworkMessage
    {
        public string world, attack, block;
        public int generation;
        public float segmentStart, segmentEnd;
    }

    public sealed partial class CoopSession
    {
        internal RoomLayout CurrentServerBlastRoom(string level)
        {
            if (ServerWorld.actors.Exists(actor => actor.player && actor.connected && actor.level == level))
                return CurrentServerInteractionRoom(level);

            var geometry = new Remains.Gameplay.RoomDoorGeometry(RoomLayout.Load(level, ServerWorld));
            geometry.Reconcile(ServerWorld.doors, level, ServerWorld.wallBlocks);
            return geometry.Room;
        }

        private void ApplyMeleeToWallBlocks(AttackEvent attack,ActorState actor,WeaponDefinition weapon)
        {
            if(weapon==null || actor is not {player:true,down:false} || actor.health<=0 ||
                Pause.IsServerPaused(actor.level) || !PonyStrikeRules.Allowed(actor))return;
            if(weapon.id is PonyStrikeRules.Kick or PonyStrikeRules.Punch)
            {
                if(DoorDamage.BeginStrikeWallResolution(attack.id) &&
                    PonyStrikeRules.ApplyStrikeToBlocks(ServerWorld,CurrentServerInteractionRoom(actor.level),actor,attack,
                        Remains.Gameplay.MeleeSweep.ContactRadius)) CommitWorld();
            }
            else if(weapon.meleeMotion!=null && weapon.stopAtTerrain)
            {
                var room=CurrentServerInteractionRoom(actor.level);
                bool struck=ContainerStrikes.Apply(ServerWorld,room,actor,attack,weapon,LevelTime.ReadServer(actor.level),out int wear);
                if(struck)ApplyContainerWear(actor,attack,weapon,wear);
                if(ApplySwingToWall(ServerWorld,room,actor,attack,weapon) || struck)CommitWorld();
            }
        }

        internal readonly ContainerStrikeResolver ContainerStrikes=new();

        internal static bool ValidStructuralSwing(RoomLayout room,ActorState actor,AttackEvent attack,WeaponDefinition weapon)
        {
            if(attack.weapon!=weapon.id || actor.id!=attack.attacker || room.id!=actor.level || attack.level!=actor.level ||
                weapon.meleeMotion==null || !weapon.stopAtTerrain || !MeleeTerrainOcclusion.ValidatePlayerReach(actor,weapon,attack,out _))return false;
            var origin=Remains.Gameplay.WeaponPose.Origin(actor);
            float tolerance=.15f+ActorTypes.Get(actor.actorType).motion.runSpeed*.25f;
            var anchor=attack.meleeAnchor;
            return (origin-anchor.Start).sqrMagnitude<=tolerance*tolerance && (origin-anchor.End).sqrMagnitude<=tolerance*tolerance;
        }

        public static bool ApplySwingToWall(WorldState world,RoomLayout room,ActorState actor,AttackEvent attack,WeaponDefinition weapon)
        {
            if(!ValidStructuralSwing(room,actor,attack,weapon) ||
                world.wallBlocks.Exists(b=>b.level==actor.level && b.appliedAttacks.Contains(attack.id)))return false;
            // MeleeSweep already clips both ends to the terrain. Include tangency at either endpoint.
            float radius=MeleeTerrainOcclusion.SurfaceRadius(Remains.Gameplay.MeleeSweep.ContactRadius);
            if(ShotObstacles.FirstContact(room,attack.Origin,attack.End,out var surface,radius) is not float t ||
                !MeleeTerrainOcclusion.IsReachable(room,attack,t,true))return false;
            var id=TerrainDurability.Target(room,surface,Vector2.Lerp(attack.Origin,attack.End,t));
            return TerrainDurability.Damage(world,room,id,attack.id,weapon.MeleeStructureDamage);
        }

        private void ApplyContainerWear(ActorState actor,AttackEvent attack,WeaponDefinition weapon,int cost)
        {
            var item=WeaponInventory.Selected(actor);
            if(item?.weaponState==null || item.id!=attack.weaponItem)return;
            var wear=weapon.id=="crowbar"
                ? (weaponWear??=new OriginalWeaponWearCatalog(ExportedContentCatalog.Load())).Find(OriginalWeaponIds.Runtime("mont",0),null)
                : OriginalWear(actor,weapon);
            if(!wear.HasValue)return;
            var state=item.weaponState;
            state.InitializeCondition(item);
            state.conditionFraction=wear.Value.AfterContact(state.conditionFraction.Value,cost);
            PublishHostWeaponState(actor);
        }

        private readonly AlarmContainers alarmContainers=new();
        internal void ApplyWallBlockBlast(AttackEvent blast, RoomLayout room = null, GrenadeCoverVolume[] cover = null, bool projectile = false)
        {
            var weapon = WeaponCatalog.Get(blast.weapon);
            float radius = ExplosionRules.Radius(blast);
            if (!weapon.explosive || !float.IsFinite(radius) || radius <= 0) return;
            room ??= CurrentServerBlastRoom(blast.level);
            cover ??= GrenadeRules.CaptureCover(room, ServerWorld, blast);
            double levelNow=LevelTime.ReadServer(blast.level);
            alarmContainers.Blast(ServerWorld,blast,radius,cover,levelNow,projectile?weapon.wallBlockDamage:null);
            Mechanisms.Trials?.Blast(blast.level,blast.End,radius,weapon.damageType,cover,levelNow);
            StructuralBlast.Apply(ServerWorld,room,blast,cover,damageDoors:projectile && Rules.DoorDamage is CatalogDoorImpactDamage);
        }

        private void ReceiveWallBlockHit(NetworkConnectionToClient connection, WallBlockHitMessage message)
        {
            if(TryApplyWallBlockHit(ServerWorld,ConnectedActor(connection),message,Pause.IsServerPaused,CurrentServerInteractionRoom))
                CommitWorld();
        }

        public static bool TryApplyWallBlockHit(WorldState world,ActorState participant,WallBlockHitMessage message,
            Func<string,bool> paused,Func<string,RoomLayout> geometry)
        {
            if (world == null || participant == null || !participant.connected || !participant.player ||
                world.worldId != message.world || string.IsNullOrWhiteSpace(message.attack) ||
                string.IsNullOrWhiteSpace(message.block))
                return false;

            var flight = world.projectiles.Find(value => value.launch?.id == message.attack);
            var block = world.wallBlocks.Find(value => value.id == message.block);
            if (flight == null || flight.finished || flight.owner != participant.owner ||
                flight.generation != message.generation || flight.launch.level != participant.level ||
                block!=null && block.level != participant.level || paused(participant.level))
                return false;

            var weapon = WeaponCatalog.Get(flight.launch.weapon);
            if (!weapon.stopAtTerrain || !float.IsFinite(weapon.wallBlockDamage) || weapon.wallBlockDamage <= 0 ||
                block?.Destroyed==true || world.wallBlocks.Exists(value => value.level == participant.level &&
                    value.appliedAttacks.Contains(message.attack)))
                return false;

            var room = geometry(participant.level);
            var launch = flight.launch;
            const float precision = .001f;
            float range = Vector2.Distance(launch.Origin, launch.End);
            if (!float.IsFinite(message.segmentStart) || !float.IsFinite(message.segmentEnd) ||
                message.segmentStart < 0 || message.segmentStart < flight.traveled-precision ||
                message.segmentEnd < message.segmentStart || message.segmentEnd > range+precision)
                return false;

            float startDistance=0;
            if(weapon.flightGravity>0)
            {
                var path=flight.Path();
                var start=path.PositionAt(message.segmentStart);
                var end=path.PositionAt(message.segmentEnd);
                launch=Remains.Serialization.StateJson.Copy(launch);
                launch.originX=start.x;launch.originY=start.y;launch.endX=end.x;launch.endY=end.y;
                startDistance=message.segmentStart;
                range=message.segmentEnd-startDistance;
            }
            var terrain = ShotObstacles.FirstContact(room, launch.Origin, launch.End, out var surface);
            if (!terrain.HasValue || TerrainDurability.Target(room,surface,Vector2.Lerp(launch.Origin,launch.End,terrain.Value))!=message.block)
                return false;
            float contactDistance = startDistance + terrain.Value * range;
            if (contactDistance < message.segmentStart-precision || contactDistance > message.segmentEnd+precision)
                return false;

            if (weapon.stopAtFirstActor &&
                (AmmoVariants.Find(launch.ammoVariant)?.retained is not >0 && AttackContacts.Capture(world.actors, launch, world.friendlyFire, true, terrain.Value,
                    (target,fraction)=>ProjectileAccuracy.AllowsContact(launch,target,fraction)).Count > 0 ||
                 MineRules.FirstProjectileContact(world.mines, launch, terrain.Value, out _).HasValue))
                return false;

            return TerrainDurability.Damage(world,room,message.block,message.attack,weapon.wallBlockDamage);
        }
    }
}
