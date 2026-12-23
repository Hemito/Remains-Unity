using Remains.Domain;
using Remains.Content;
using UnityEngine;

namespace Remains.Gameplay
{
    // Continuous recovery of the 0..100 availability scale. No legacy tick algorithm.
    public sealed class MagicRecovery
    {
        private string actorId;
        private int generation,lifecycle;
        private float speed;
        private double observedHostManaSpent;
        public bool Step(ActorState actor,bool holding,float acceleration,float dt)
        {
            if(actor.id!=actorId || actor.generation!=generation || actor.lifecycleSequence!=lifecycle)
            {
                actorId=actor.id;generation=actor.generation;lifecycle=actor.lifecycleSequence;speed=0;
                observedHostManaSpent=actor.telekineticThrowManaSpent;
            }
            if(actor.telekineticThrowManaSpent>observedHostManaSpent)
            {
                // WMagic.shoot resets dmana only when a shot actually spends mana.
                // A stale local snapshot must not reset the recovery a second time.
                observedHostManaSpent=actor.telekineticThrowManaSpent;
                speed=0;
            }
            if(holding || actor.mana>=ActorState.MaxMana) {speed=0;return false;}
            if(dt<=0 || acceleration<=0) return false;
            float previous=actor.mana;
            float floor=actor is {player:true,progression:not null}
                ? ProgressionCatalog.Original.ManaRecoveryFloor(actor.progression) : 0f;
            if(CampaignSuit.Active(actor))floor+=CampaignCatalog.Load().suit["recManaMin"]*30f/10f;
            float timeBelowFloor=Mathf.Clamp((floor-speed)/acceleration,0f,dt);
            float floorBonus=timeBelowFloor*(floor-speed-.5f*acceleration*timeBelowFloor);
            actor.mana=Mathf.Min(ActorState.MaxMana,actor.mana+speed*dt+.5f*acceleration*dt*dt+floorBonus);
            speed+=acceleration*dt;
            if(actor.mana>=ActorState.MaxMana) speed=0;
            return actor.mana!=previous;
        }
    }
}
