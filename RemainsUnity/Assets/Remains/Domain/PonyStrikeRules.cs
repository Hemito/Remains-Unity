using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // The body strike of a sapient pony (original WKick, UnitPlayer.keyPunch): a punch ahead, or with the run key a kick
    // behind — the same action for a player and a raider (user decision 2026-10-31: the actions are shared by players and
    // sapient ponies, not by zombies, robots or animals). Its numbers and shape are the weapon definitions Punch and Kick.
    public static class PonyStrikeRules
    {
        public const string Punch="punch",Kick="kick";
        public static string Weapon(bool kick)=>kick?Kick:Punch;
        public static float StructureDamage(WeaponDefinition weapon,CharacterProgression progress)
            =>weapon.id==Kick?ProgressionCatalog.Original.KickDestruction(progress):weapon.MeleeStructureDamage;

        public static bool Allowed(ActorState actor)=>SapientPonies.Is(actor) && !Stimulants.AttackBlocked(actor);

        // Player input also excludes either horizontal key, even if opposite directions cancel.
        // Do not start a full-body strike while coasting or dashing. Raiders have their own locomotion.
        public static bool CanBegin(ActorState actor,RoomLayout room)=>actor!=null && room!=null && Allowed(actor) && ActorPresence.IsPresent(actor) &&
            (!actor.player || !ActorTerrainMotion.GroundStride(actor)) && !actor.down && !actor.climbing && !actor.crouched && ActorTerrainMotion.Supported(room,Anatomy.Movement(actor),actor.Position);

        // The contact segments, outward from the body so that a wall stops them (WKick binds them from the far end).
        public static void Segments(ActorState actor,WeaponDefinition weapon,List<(Vector2 start,Vector2 end)> result)
        {
            var strike=weapon.strike;
            if(strike==null || !strike.Configured) throw new InvalidOperationException($"Оружие {weapon.id} не удар телом: actor={actor.id}.");
            result.Clear();
            float side=(actor.facing<0?-1:1)*(strike.behind?-1:1);var body=actor.BodyPosition;
            foreach(float height in strike.heights)
                result.Add((body+new Vector2(side*strike.near,height),body+new Vector2(side*strike.far,height)));
        }

        public static HashSet<string> ContactedWallBlocks(RoomLayout room,ActorState actor,WeaponDefinition weapon,float radius)
        {
            var segments=new List<(Vector2 start,Vector2 end)>();
            Segments(actor,weapon,segments);
            var targets=new HashSet<string>(StringComparer.Ordinal);
            foreach(var (start,end) in segments)
                if(ShotObstacles.FirstContact(room,start,end,out var surface,radius) is float t &&
                    TerrainDurability.Target(room,surface,Vector2.Lerp(start,end,t)) is {} id)
                    targets.Add(id);
            return targets;
        }

        public static bool ApplyStrikeToBlocks(WorldState world,RoomLayout room,ActorState actor,AttackEvent attack,float radius)
        {
            if(attack.weapon is not (Kick or Punch) || attack.attacker!=actor.id || attack.level!=actor.level)return false;
            var weapon=WeaponCatalog.Get(attack.weapon);
            if(world.wallBlocks.Exists(block=>block.level==actor.level && block.appliedAttacks.Contains(attack.id))) return false;

            // Resolve the whole strike against intact geometry before changing any block.
            var targets=PonyStrikeRules.ContactedWallBlocks(room,actor,weapon,radius);

            bool changed=false;
            float damage=StructureDamage(weapon,actor.progression);
            foreach(string id in targets)changed|=TerrainDurability.Damage(world,room,id,attack.id,damage);
            return changed;
        }

        // Whether a target stands in the reach of the punch (ahead) or the kick (behind).
        public static bool InReach(ActorState actor,ActorState target,bool kick)
        {
            if(target==null || target.level!=actor.level || !ActorPresence.IsPresent(target)) return false;
            var strike=WeaponCatalog.Get(Weapon(kick)).strike;
            float dx=(target.x-actor.x)*(actor.facing<0?-1:1)*(kick?-1:1);
            float top=0;foreach(float height in strike.heights) top=Mathf.Max(top,height);
            return dx>=0 && dx<=strike.far && Mathf.Abs(target.y-actor.y)<=top;
        }
    }
}
