using System;
using System.Linq;
using System.Xml.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    public static class ProgressionRankChecks
    {
        // Pers.as 511, 995–1017 and 1421–1466. Independent of the runtime thresholds.
        private static readonly int[] Basic={2,5,9,14,20};
        private static readonly int[] Advanced={5,11,18,26,35,45,56,68,82,100};

        public static void RunBatch()
        {
            HostWorldChecks.RunProgressionReadingBatch();
            var source=XElement.Parse(Resources.Load<TextAsset>(ProgressionCatalog.Resource).text);
            var catalog=ProgressionCatalog.Original;
            int skills=0,perks=0,ranks=0,conditions=0;
            foreach(var skill in source.Elements("skill"))
            {
                string id=(string)skill.Attribute("id");
                var thresholds=(string)skill.Attribute("post")=="1"?Advanced:Basic;
                int cap=thresholds[^1];
                var p=new CharacterProgression {skillPoints=cap+1};
                if(thresholds==Advanced)
                {
                    // Pers.postPersLevel in 1.04. A point cannot be spent one XP before level 20.
                    int unlock=checked((int)CharacterProgression.ExperienceForNextLevel(19));
                    p.experience=unlock-1;
                    Check(!catalog.VisibleSkillIds(p).Contains(id) && !catalog.IncreaseSkill(p,id,true) &&
                        p.skillPoints==cap+1 && p.SkillPointsIn(id)==0,id,-1);
                    p.experience=unlock;
                    Check(catalog.VisibleSkillIds(p).Contains(id),id,0);
                }
                for(int points=0;points<=cap;points++)
                {
                    int rank=thresholds.Count(x=>x<=points);
                    Check(p.SkillPointsIn(id)==points && catalog.SkillRank(p,id)==rank &&
                        p.perkPoints==(id=="knowl"?rank:0) && p.skillPoints==cap+1-points,id,points);
                    Check(catalog.IncreaseSkill(p,id,true)==(points<cap),id,points);
                }
                Check(p.skillPoints==1 && p.SkillPointsIn(id)==cap,id,cap);
                skills++;
            }
            foreach(var perk in source.Elements("perk"))
            {
                string id=(string)perk.Attribute("id");
                bool purchasable=(string)perk.Attribute("tip")=="1";
                bool enabled=purchasable && !ProgressionCatalog.IsPerkEffectPending(id);
                int cap=(int?)perk.Attribute("lvl")??1;
                var p=new CharacterProgression {perkPoints=1,experience=10000000};
                foreach(string skill in catalog.SkillIds) p.skills[skill]=catalog.MaxSkillPoints(skill);
                Check(catalog.VisiblePerkIds(p).Contains(id)==purchasable,id,0);
                if(!purchasable)
                {
                    Check(!catalog.BuyPerk(p,id) && p.perkPoints==1 && !p.perks.ContainsKey(id),id,0);
                    continue;
                }
                perks++;
                for(int owned=0;owned<cap;owned++)
                {
                    p.perks[id]=owned;
                    p.perkPoints=0;
                    Check(!catalog.BuyPerk(p,id) && p.perks[id]==owned,id,owned);
                    p.perkPoints=1;
                    var requirements=catalog.NextPerkRequirements(p,id).ToArray();
                    Check(requirements.Length==perk.Elements("req").Count(),id,owned);
                    foreach(var req in perk.Elements("req"))
                    {
                        string key=(string)req.Attribute("id");
                        int need=((int?)req.Attribute("lvl")??1)+owned*((int?)req.Attribute("dlvl")??0);
                        Check(requirements.Any(r=>r.id==key && r.required==need),id,owned);
                        if(!enabled) continue;
                        if(key=="level")
                        {
                            int xp=need==1?0:checked((int)CharacterProgression.ExperienceForNextLevel(need-1));
                            if(xp>0) {p.experience=xp-1;Check(!catalog.CanBuyPerk(p,id),id,owned);}
                            p.experience=xp;
                            Check(catalog.CanBuyPerk(p,id),id,owned);
                            p.experience=10000000;
                        }
                        else
                        {
                            var choices=key=="guns"?new[]{"smallguns","energy"}:new[]{key};
                            int points=Basic[need-1];
                            foreach(string choice in choices) p.skills[choice]=points-1;
                            Check(!catalog.BuyPerk(p,id) && p.perkPoints==1 && p.perks[id]==owned,id,owned);
                            foreach(string choice in choices)
                            {
                                p.skills[choice]=points;
                                Check(catalog.CanBuyPerk(p,id),id,owned);
                                p.skills[choice]=points-1;
                            }
                            foreach(string choice in choices) p.skills[choice]=Basic[^1];
                        }
                        conditions++;
                    }
                    Check(catalog.BuyPerk(p,id)==enabled && p.perks[id]==owned+(enabled?1:0) &&
                        p.perkPoints==(enabled?0:1),id,owned);
                    if(enabled) ranks++;
                }
                p.perks[id]=cap;p.perkPoints=1;
                Check(!catalog.BuyPerk(p,id) && p.perkPoints==1 && p.perks[id]==cap &&
                    !catalog.NextPerkRequirements(p,id).Any(),id,cap);
            }
            Check(skills==16 && perks==65 && source.Elements("perk").Count()==84,"каталог",0);
            Debug.Log($"ProgressionRanks PASS skills={skills} perks={perks} ranks={ranks} conditions={conditions}");
        }

        private static void Check(bool valid,string id,int rank)
        {
            if(!valid) throw new InvalidOperationException($"Неверная граница прогрессии: id={id}, значение={rank}.");
        }
    }
}
