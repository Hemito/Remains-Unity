using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Remains.Content;

namespace Remains.Domain
{
    // Long-term magical health belongs to the character, independent of the 0–100 action meter.
    // The fraction is invariant under capacity upgrades. Trauma is its discrete projection.
    public static class ManaHealth
    {
        internal const string Trauma="trauma_mana";
        private const float RegenerationPerSecond=.3f*30;
        public static float Maximum(CharacterProgression p)=>400+ProgressionCatalog.Original.SpiritBonus(p);
        private static double Fraction(CharacterProgression p)=>p?.manaHealthFraction ??
            1d-.25d*Math.Clamp(p?.perks.GetValueOrDefault(Trauma)??0,0,4);
        public static float Current(CharacterProgression p)=>(float)(Maximum(p)*Fraction(p));

        private static bool Set(CharacterProgression p,double value)
        {
            double fraction=Math.Clamp(value/Maximum(p),0,1);
            if(fraction==Fraction(p)) return false;
            p.manaHealthFraction=fraction;
            int rank=4-(int)Math.Ceiling(4*fraction);
            if(rank==0) p.perks.Remove(Trauma);
            else p.perks[Trauma]=rank;
            return true;
        }

        public static bool Restore(CharacterProgression p,float amount)
        {
            if(p==null || !float.IsFinite(amount) || amount<=0 || Fraction(p)>=1) return false;
            return Set(p,Fraction(p)*Maximum(p)+amount);
        }

        public static bool Spend(CharacterProgression p,double amount)
        {
            if(p==null || !double.IsFinite(amount) || amount<=0) return false;
            double floor=CarriedItems.Bonus(p,"manaMin")>0?1:0;
            return Set(p,Math.Max(floor,Fraction(p)*Maximum(p)-amount));
        }

        public static bool Regenerate(ActorState actor,double seconds,double levelTime)
        {
            if(actor is not {player:true,down:false,health:>0} || seconds<=0 || !double.IsFinite(seconds)) return false;
            var p=actor.progression;
            bool suit=CampaignSuit.Active(actor);
            if(p==null)return false;
            float limit=suit?Maximum(p):CarriedItems.Bonus(p,"manaMin");
            if(limit<=0 || !suit && PlayerStamina.InCombat(actor,levelTime)) return false;
            double before=Maximum(p)*Fraction(p);
            if(before>=limit) return false;
            double after=Math.Min(limit,before+(suit?.1f*30:RegenerationPerSecond)*seconds);
            // Advance continuously, but publish only displayed units and threshold transitions.
            return Set(p,after) && (Math.Floor(before)!=Math.Floor(after) || before==0 || after==limit ||
                Math.Ceiling(before*4/Maximum(p))!=Math.Ceiling(after*4/Maximum(p)));
        }

        // Movement and holds run on the owner. The host only accepts additional expenses,
        // never a replacement of the reserve or of item effects by a late movement packet.
        public static void OwnerSpend(ActorState actor,float amount)
        {
            if(actor is not {player:true} || amount<=0 || !float.IsFinite(amount)) return;
            ApplyExertion(actor,actor.magicExertion+amount);
        }

        public static void ApplyExertion(ActorState actor,double total)
        {
            if(!actor.player || total<=actor.magicExertion || !double.IsFinite(total)) return;
            actor.progression??=new CharacterProgression();
            CarriedItems.Bind(actor);
            Spend(actor.progression,total-actor.magicExertion);
            actor.magicExertion=total;
        }

        // A newer host debit can arrive with an older pose. Keep movement expenses
        // made locally since that snapshot, without rolling back the rest of the profile.
        public static bool AcceptLateDebit(ActorState local,ActorState confirmed)
        {
            if(confirmed.telekineticThrowManaSpent<=local.telekineticThrowManaSpent) return false;
            local.mana=WeaponAmmunition.ManaAfterHostDebits(local,confirmed.telekineticThrowManaSpent);
            local.telekineticThrowManaSpent=confirmed.telekineticThrowManaSpent;
            if(local.player && local.progression!=null && confirmed.progression?.manaHealthFraction!=null)
            {
                double pending=local.magicExertion-confirmed.magicExertion;
                Set(local.progression,Fraction(confirmed.progression)*Maximum(local.progression));
                if(pending>0) Spend(local.progression,pending);
                else local.magicExertion=confirmed.magicExertion;
            }
            return true;
        }

        private static class Doses
        {
            internal static readonly Dictionary<string,int> values=new(StringComparer.Ordinal);
            internal static readonly int radCola;
            static Doses()
            {
                foreach(string id in new[]{"potm1","potm2","potm3","sparklecola","radcola","potion_mage"})
                {
                    var item=ExportedContentCatalog.Load().Require("item:"+id);
                    var xml=XElement.Parse(item.rawXml);
                    int dose=(int?)xml.Attribute("hmana")??0;
                    if(dose<=0) throw new InvalidOperationException($"Некорректная доза магической силы у {item.key}.");
                    values.Add(id,dose);
                    values.Add(item.key,dose);
                    if(id=="radcola") radCola=-(int)xml.Attribute("hrad");
                }
                if(radCola<=0) throw new InvalidOperationException("Некорректная доза радиации у item:radcola.");
            }
        }

        public static int Dose(string id)=>id==null?0:Doses.values.GetValueOrDefault(id);
        public static bool Needed(string id,CharacterProgression p)
        {
            if(id is "item:potMP" or "potMP") return ProgressionCatalog.Original.SpiritNext(p)>0;
            // The mage potion has an independent timed effect even at full strength.
            if(Dose(id)==0 || id is "item:potion_mage" or "potion_mage") return true;
            return Maximum(p)-Current(p)>=1;
        }
        internal static float ColaRadiation(CharacterProgression p)=>Doses.radCola*ProgressionCatalog.Original.MedicineFactor(p);

        public static string Summary(string id,CharacterProgression p,string context)
        {
            string label=GameLocalization.Text("pip:mana[0]/n[0]","Магическая сила",context);
            if(id=="item:potMP") return $"\n{label}   {Maximum(p):0} → {Maximum(p)+ProgressionCatalog.Original.SpiritNext(p):0}";
            string result=$"\n{label} +{Dose(id)}";
            if(id=="item:radcola") result+="\n"+GameLocalization.Text("pip:rad[0]/n[0]","Радиация",context)+$" +{ColaRadiation(p):0.##}";
            return result;
        }
    }
}
