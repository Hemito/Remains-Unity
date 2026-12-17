using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;

namespace Remains.Networking
{
    public sealed partial class CoopSession
    {
        private sealed class MeleeWearSwing
        {
            public string actor,owner,level,weapon,item;
            public int generation,lifecycle;
            public float damageScale;
            public bool terrainContact;
            public bool training;
            public readonly HashSet<string> targets=new(StringComparer.Ordinal);

            public bool Matches(ActorState source,AttackEvent attack)
                => source!=null && actor==source.id && owner==source.owner && level==source.level &&
                    generation==source.generation && lifecycle==source.lifecycleSequence &&
                    weapon==attack.weapon && item==attack.weaponItem && level==attack.level;
        }

        private const int RetainedMeleeWearSwings=256;
        private readonly Dictionary<string,MeleeWearSwing> meleeWearSwings=new(StringComparer.Ordinal);
        private readonly Queue<string> meleeWearOrder=new();
        private WorldState meleeWearWorld;

        private bool ApplyMeleeWear(ActorState actor,WeaponDefinition definition,AttackEvent attack,out string reason)
        {
            reason=null;
            if(OriginalWear(actor,definition) is not { } wear) return true;
            if(string.IsNullOrEmpty(attack.id) || WeaponInventory.Selected(actor) is not {weaponState:not null} item ||
                item.definition!=definition.id || item.id!=attack.weaponItem || !WeaponInventory.Available(actor,definition.id))
                return false;
            if(!ReferenceEquals(meleeWearWorld,ServerWorld))
            {
                meleeWearSwings.Clear();
                meleeWearOrder.Clear();
                meleeWearWorld=ServerWorld;
            }
            var state=item.weaponState;
            state.InitializeCondition(item);
            if(!meleeWearSwings.TryGetValue(attack.id,out var swing))
            {
                if(state.conditionFraction.Value==0)
                {
                    reason="weapon-condition:Broken:"+definition.id;
                    return false;
                }
                if(meleeWearSwings.Count>=RetainedMeleeWearSwings)
                    meleeWearSwings.Remove(meleeWearOrder.Dequeue());
                swing=new MeleeWearSwing {actor=actor.id,owner=actor.owner,level=actor.level,weapon=definition.id,
                    item=item.id,generation=actor.generation,lifecycle=actor.lifecycleSequence,
                    damageScale=WeaponWear.MeleeDamageScale(state.conditionFraction.Value),
                    training=HubTrainingContent.IsAtRange(actor,ServerWorld)};
                meleeWearSwings.Add(attack.id,swing);
                meleeWearOrder.Enqueue(attack.id);
            }
            if(!swing.Matches(actor,attack)) return false;
            attack.progressionDamageMultiplier=(attack.progressionDamageMultiplier??1f)*swing.damageScale;
            if(swing.training || state.conditionFraction.Value==0) return true;

            var room=CurrentServerInteractionRoom(attack.level);
            bool Reachable(float fraction)=>MeleeTerrainOcclusion.IsReachable(room,attack,fraction,definition.stopAtTerrain);
            double condition=state.conditionFraction.Value;
            if(!swing.terrainContact && ShotObstacles.FirstContact(room,attack.Origin,attack.End,out _,attack.radius) is float terrain &&
                Reachable(terrain))
            {
                swing.terrainContact=true;
                condition=wear.AfterContact(condition,1);
            }
            float limit=MeleeTerrainOcclusion.ContactLimit(room,attack,definition.stopAtTerrain);
            foreach(var target in AttackContacts.Capture(ServerWorld.actors,attack,ServerWorld.friendlyFire,
                definition.stopAtFirstActor,limit,(targetActor,entry)=>
                    !PlayerStamina.DashEvasionActive(targetActor) && Reachable(entry)))
            {
                if(!swing.targets.Add(target.id)) continue;
                var targetActor=ServerWorld.Find(target.id);
                var targetType=ActorTypes.Get(targetActor.actorType);
                int wearCost=targetType.naturalAttack?.damageType==DamageTypes.Acid?3:1;
                condition=wear.AfterContact(condition,wearCost);
            }
            if(condition!=state.conditionFraction.Value)
            {
                state.conditionFraction=condition;
                PublishHostWeaponState(actor);
            }
            return true;
        }

        internal void ApplyMeleeMineWear(AttackEvent attack,MineState mine)
        {
            var actor=ServerWorld.Find(attack.attacker);
            if(!TryMeleeWearScale(actor,attack,out _) ||
                WeaponInventory.Selected(actor) is not {weaponState:not null} item || item.id!=attack.weaponItem ||
                OriginalWear(actor,WeaponCatalog.Get(attack.weapon)) is not { } wear ||
                meleeWearSwings[attack.id].training || !meleeWearSwings[attack.id].targets.Add("mine:"+mine.id)) return;
            var state=item.weaponState;
            double condition=state.conditionFraction.Value;
            state.conditionFraction=wear.AfterContact(condition,mine.damageHealth==0?15:1);
            if(state.conditionFraction.Value!=condition) PublishHostWeaponState(actor);
        }

        private bool TryMeleeWearScale(ActorState source,AttackEvent attack,out float scale)
        {
            scale=1;
            if(!ReferenceEquals(meleeWearWorld,ServerWorld) || string.IsNullOrEmpty(attack.id) ||
                !meleeWearSwings.TryGetValue(attack.id,out var swing) || !swing.Matches(source,attack)) return false;
            scale=swing.damageScale;
            return true;
        }
    }
}
