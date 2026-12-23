using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    // UnitBossDron.animate, dropLoot. Only cosmetic blasts. Never replay a wreck from an old save.
    internal sealed class BossBreakupEffects
    {
        readonly GameplayAudio audio;
        readonly ExplosionEffects effects;
        readonly NaturalHitEffects shards;
        string world,level;
        readonly AudioClip burst=AudioClipSource.Load("Original/Audio/grenade-explosion");
        readonly AudioClip finale=AudioClipSource.Load("Original/Audio/bale_e");
        readonly AudioClip unreal=AudioClipSource.Load("Original/Audio/unreal");
        int lastCast=-1;
        bool rose;
        internal int MchaviSounds {get;private set;}
        readonly System.Random random=new();
        string active;
        int previous;

        public BossBreakupEffects(GameplayAudio audio,ExplosionEffects effects,NaturalHitEffects shards)
        {this.audio=audio;this.effects=effects;this.shards=shards;}

        internal int AlicornSounds {get;private set;}

        // UnitBossAlicorn.dropLoot. This is separate from the optional snd.die voice.
        internal void PlayDeath(DamageResult death)
        {
            if(death.actorType is not ("bossalicorn" or "bossnecr"))return;
            // Unit.newPart uses the body centre before the actor disappears.
            var center=new Vector2(death.x,death.y+Anatomy.Movement(death.actorType).height*.5f);
            if(death.actorType=="bossnecr")
            {
                effects.PlayNecroDeath(death,center);
                if(audio.PlayContact(unreal,death.level,center,1))MchaviSounds++;
                return;
            }
            effects.PlayBlood(death,center);
            if(audio.PlayContact(finale,death.level,center,1))AlicornSounds++;
        }

        public void Observe(ActorState actor)
        {
            if(actor.actorType=="bossnecr")
            {
                if(actor.down || actor.creature?.necromancer is not {} mind)return;
                if(!rose && mind.phase==NecromancerCombat.Phase.Reviving)
                {
                    rose=true;
                    effects.PlayNecroCast(world,actor,true,NecromancerCombat.RevivalTicks-mind.ticks);
                }
                if(mind.phase==NecromancerCombat.Phase.Burst && mind.attacks>lastCast)
                {
                    lastCast=mind.attacks;
                    int elapsed=NecromancerCombat.BurstTicks-mind.ticks;
                    if(elapsed<30)effects.PlayNecroCast(world,actor,false,elapsed);
                }
                return;
            }
            if(!MachineDestruction.Pending(actor))
            {
                if(active==actor.id && actor.down && actor.health==0)
                {
                    Blast(actor,0,actor.Position+Vector2.up*(Anatomy.Movement(actor).height*.5f),1,finale);
                    active=null;
                }
                return;
            }
            int ticks=(int)System.Math.Ceiling(actor.creature.breakup);
            if(active!=actor.id || ticks>previous)
            {
                active=actor.id;
                previous=ticks;
            }
            // Owner poses can arrive in batches. Skip historical frames on a new observation.
            for(int t=System.Math.Min(previous-1,ticks+5);t>=ticks;t--)
            {
                if(random.NextDouble()>=MachineDestruction.Chance(t))continue;
                var point=actor.Position+new Vector2((float)random.NextDouble()*2.4f-1.2f,(float)random.NextDouble()*2.4f);
                Blast(actor,t,point,.45f,burst);
            }
            previous=ticks;
        }

        public void Begin(string worldId,string actorLevel)
        {
            if(worldId==world && actorLevel==level)return;
            world=worldId;
            level=actorLevel;
            rose=false;lastCast=-1;
            active=null;
        }

        void Blast(ActorState actor,int tick,Vector2 point,float scale,AudioClip clip)
        {
            effects.PlayCosmetic($"breakup:{world}:{actor.id}:{actor.lifecycleSequence}:{tick}",actor.level,point,scale,tick==0);
            shards.Metal(actor.level,point,tick==0?22:1);
            audio.PlayContact(clip,actor.level,point,1);
        }
    }
}
