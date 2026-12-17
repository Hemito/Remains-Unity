using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Remains.Domain;

namespace Remains.Content
{
    // Invent.as applies the medicine multiplier to HP and radiation, not to organs.
    public sealed class Restorative
    {
        private static readonly Dictionary<string,Restorative> doses=new(StringComparer.Ordinal);
        public readonly string key;
        public readonly int instant,gradual,radiation,poison;
        private readonly OrganTreatment organs;

        static Restorative()
        {
            foreach(string id in new[]{"pot0","pot1","pot2","pot3","sars","milk","antiradin","potion_stim","antidote"})
            {
                var dose=new Restorative("item:"+id);
                doses.Add(id,dose);
                doses.Add(dose.key,dose);
            }
        }

        private Restorative(string id)
        {
            key=id;
            var xml=XElement.Parse(ExportedContentCatalog.Load().Require(id).rawXml);
            instant=(int?)xml.Attribute("hhp")??0;
            gradual=(int?)xml.Attribute("hhplong")??0;
            radiation=(int?)xml.Attribute("hrad")??0;
            poison=(int?)xml.Attribute("hpoison")??0;
            if(instant<0 || gradual<0 || radiation<0 || instant+gradual+radiation+Math.Abs(poison)==0 || xml.Attribute("hmana")!=null)
                throw new InvalidOperationException($"Некорректная доза {id} в каталоге предметов.");
            if(xml.Attribute("horgans")!=null || xml.Attribute("hblood")!=null) organs=OrganTreatment.Get(id);
        }

        public static Restorative Find(string definition)=>definition==null?null:doses.GetValueOrDefault(definition);

        public bool CanUse(ActorState actor)
        {
            if(actor is not {player:true,down:false,health:>0}) return false;
            float scale=ProgressionCatalog.Original.MedicineFactor(actor.progression);
            float limit=PlayerRadiation.HealthLimit(actor);
            if(poison>0 && actor.poison>0) return true;
            if(radiation>0 && actor.radiation>0 && scale>0) return true;
            if(scale>0 && (instant>0 && actor.health<limit ||
                gradual>0 && actor.health+actor.pendingSelfHealing<limit)) return true;
            return organs!=null && (actor.organs??OrganHealth.FromRanks(actor.progression)).Injured;
        }

        // Host only, after validating and debiting the exact inventory stack.
        public void Apply(ActorState actor)
        {
            float scale=ProgressionCatalog.Original.MedicineFactor(actor.progression);
            if(organs!=null)
            {
                var body=actor.organs??=OrganHealth.FromRanks(actor.progression);
                if(organs.Apply(body,actor.progression)) body.Sync(actor.progression);
            }
            if(poison!=0) PlayerPoison.Treat(actor,poison);
            if(radiation!=0) PlayerRadiation.Cure(actor,radiation*scale);
            actor.health=Math.Min(PlayerRadiation.HealthLimit(actor),actor.health+instant*scale);
            actor.pendingSelfHealing+=gradual*scale;
            // Stale owner snapshots must not undo new health or pending recovery.
            actor.lifecycleSequence++;
        }
    }
}
