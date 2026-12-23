using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Serialization;

namespace Remains.Domain
{
    [Serializable]
    public sealed class OrganHealth : ExtensibleState
    {
        public const float Full=200;
        public float head=Full,torso=Full,legs=Full,blood=Full;
        public bool Exhausted=>head<=0 || torso<=0 || legs<=0 || blood<=0;
        public bool Injured=>head<Full || torso<Full || legs<Full || blood<Full;

        public static OrganHealth FromRanks(CharacterProgression p)
        {
            float Remaining(string id)=>Full-50*Math.Clamp(p?.perks.GetValueOrDefault(id)??0,0,3);
            return new OrganHealth {head=Remaining("trauma_head"),torso=Remaining("trauma_tors"),
                legs=Remaining("trauma_legs"),blood=Remaining("trauma_blood")};
        }

        public static bool AcceptOwnerDamage(ActorState previous,ActorState incoming)
        {
            if(incoming.hydraPulses<0 || incoming.hydraPulses>previous.hydraPulses) return false;
            long missed=previous.hydraPulses-incoming.hydraPulses;
            if(missed>0)
            {
                if(incoming.organs==null) incoming.organs=StateJson.Copy(previous.organs);
                incoming.progression=StateJson.Copy(previous.progression);
                CarriedItems.Bind(incoming);
                Stimulants.Pulse(incoming,missed);
                incoming.hydraPulses=previous.hydraPulses;
            }
            if(!previous.player || previous.damageSequence==incoming.damageSequence)
            {
                incoming.organs=previous.organs;
                return true;
            }
            if(incoming.damageSequence<previous.damageSequence) return false;
            var old=previous.organs??FromRanks(previous.progression);
            var next=incoming.organs??old;
            static bool Valid(float value,float limit)=>value>=0 && value<=limit;
            if(!Valid(next.head,old.head) || !Valid(next.torso,old.torso) ||
                !Valid(next.legs,old.legs) || !Valid(next.blood,old.blood) ||
                next.Exhausted && (!incoming.down || incoming.health!=0)) return false;
            incoming.organs=next;
            next.Sync(incoming.progression??=new CharacterProgression());
            return true;
        }

        public void Sync(CharacterProgression p)
        {
            void Set(string key,float amount)
            {
                if(!float.IsFinite(amount) || amount<0 || amount>Full)
                    throw new InvalidOperationException($"Некорректный запас органа {key}={amount}.");
                int rank=Math.Min(3,4-(int)Math.Ceiling(amount/50d));
                if(rank==0) p.perks.Remove(key);else p.perks[key]=rank;
            }
            Set("trauma_head",head);Set("trauma_tors",torso);Set("trauma_legs",legs);Set("trauma_blood",blood);
        }

        public static bool Damage(ActorState actor,string eventId,string type,string region,float amount)
        {
            // UnitPlayer.damage still deducts ordinary HP in the suit, but skips Pers.damage and bloodDamage.
            if(!actor.player || actor.down || amount<=0 || type==DamageTypes.Internal || CampaignSuit.Active(actor)) return false;
            var p=actor.progression??=new CharacterProgression();
            var body=actor.organs??=FromRanks(p);
            amount*=ProgressionCatalog.Original.OrganDamageScale(p);
            if(p.perks.GetValueOrDefault("radchild")>0)
                amount*=PlayerRadiation.HealthLimit(actor)/PlayerRadiation.FullHealth(actor);
            if(type==DamageTypes.Necrotic) amount*=.1f;
            if(type!=DamageTypes.Bleed)
            {
                if(region is not ("head" or "torso" or "legs"))
                {
                    double roll=EquippedArmorProtection.Roll("organ-v1",eventId,actor.id);
                    region=roll<.2?"head":roll<.6 || type is DamageTypes.Poison or DamageTypes.Venom?"torso":"legs";
                }
                if(region=="head") body.head=Math.Max(0,body.head-2*amount);
                else if(region=="torso") body.torso=Math.Max(0,body.torso-amount);
                else body.legs=Math.Max(0,body.legs-amount);
            }
            if(type is DamageTypes.Bleed or DamageTypes.Blade or DamageTypes.Bullet or DamageTypes.Fang)
            {
                float scale=type is DamageTypes.Bullet or DamageTypes.Fang?1.5f:3f;
                body.blood=Math.Max(0,body.blood-amount*scale*(float)EquippedArmorProtection.Roll("blood-v1",eventId,actor.id));
            }
            body.Sync(p);
            return body.Exhausted;
        }

        public bool Heal(float single,float all,float bloodAmount)
        {
            float h=head,t=torso,l=legs,b=blood;
            if(single>0)
            {
                if(legs<head && legs<torso) legs+=single;
                else if(head<torso) head+=single;
                else torso+=single;
            }
            head=Math.Min(Full,head+all);torso=Math.Min(Full,torso+all);
            legs=Math.Min(Full,legs+all);blood=Math.Min(Full,blood+bloodAmount);
            return head!=h || torso!=t || legs!=l || blood!=b;
        }

        public static void RestoreAfterDefeat(ActorState actor)
        {
            if(actor.organs is not {Exhausted:true} body) return;
            body.head=Math.Max(1,body.head);body.torso=Math.Max(1,body.torso);
            body.legs=Math.Max(1,body.legs);body.blood=Math.Max(1,body.blood);
            body.Sync(actor.progression??=new CharacterProgression());
        }
    }
}
