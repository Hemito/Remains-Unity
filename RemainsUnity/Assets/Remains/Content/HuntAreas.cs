using System;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;

namespace Remains.Content
{
    internal static class HuntAreas
    {
        public static void Bind(FactoryLevelRoot root,WorldState world,TrialControls controls)
        {
            string level=root.Prepared.Level;
            bool bloat=world.trials[level].id=="bloat_breeding";
            if(world.campaign.objectives.ContainsKey(CampaignHunts.Ants) && (!bloat || world.campaign.Done(CampaignHunts.Bloats,1)))return;
            foreach(var p in root.Objects.Where(o=>o.Source.Type=="remains:obj:area" && o.Source.Extra!=null))
            foreach(var tag in p.Source.Extra.Items)
            {
                if(tag.Text?.Contains("<scr")!=true)continue;
                var steps=XElement.Parse(tag.Text).Elements("s").ToArray();
                if(!steps.Any(s=>(string)s.Attribute("act")=="quest" && (string)s.Attribute("val")==CampaignHunts.Ants))continue;
                if(bloat!=steps.Any(s=>(string)s.Attribute("act")=="stage" && (string)s.Attribute("val")==CampaignHunts.Bloats &&
                    (string)s.Attribute("n")=="1"))throw new FormatException("Изменился сценарий гнезда "+p.Id);
                CampaignOrderAreas.BindEntry(root,p,world,controls,CampaignHunts.Ants,
                    actor=>CampaignHunts.Enter(world.campaign,actor,bloat));
                return;
            }
            throw new FormatException("Нет входной зоны поручения в рассаднике "+level);
        }
    }
}
