using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;

namespace Remains.Content
{
    public sealed class CraftingCatalog
    {
        private static CraftingCatalog loaded;
        public static CraftingCatalog Load()=>loaded??=new CraftingCatalog(ExportedContentCatalog.Load());
        private readonly Dictionary<string,CraftRecipe> recipes=new(StringComparer.Ordinal);
        private readonly Dictionary<string,List<CraftRecipe>> ingredients=new(StringComparer.Ordinal);
        private readonly HashSet<string> installed=new(StringComparer.Ordinal);
        public bool IsIngredient(string id)=>ingredients.ContainsKey(id);
        public IReadOnlyList<CraftRecipe> Uses(string id)=>ingredients.TryGetValue(id,out var uses)?uses:Array.Empty<CraftRecipe>();
        public bool IsInstalledOutput(string id)=>installed.Contains(id);
        public static string ModuleKey(string id)
        {
            if(string.IsNullOrEmpty(id))return null;
            if(id.StartsWith("mod_",StringComparison.Ordinal))id="item:"+id;
            return id.StartsWith("item:mod_",StringComparison.Ordinal) && Load().IsInstalledOutput(id)?id:null;
        }
        public IEnumerable<CraftRecipe> Recipes=>recipes.Values;
        public CraftRecipe Find(string scheme)=>scheme!=null && recipes.TryGetValue(scheme,out var recipe)?recipe:null;
        private CraftingCatalog(ExportedContentCatalog source)
        {
            foreach(var entry in source.items)
            {
                if(!entry.key.StartsWith("item:s_",StringComparison.Ordinal)) continue;
                var xml=XElement.Parse(entry.rawXml);
                if((string)xml.Attribute("tip")!="scheme") continue;
                string id=entry.key.Substring(7);
                string work=(string)xml.Attribute("work");
                string station=work switch {"lab"=>"himlab","expl"=>"work",_=>work};
                if(station is not ("himlab" or "stove" or "work") || id.StartsWith("owl",StringComparison.Ordinal)) continue;
                string output="item:"+id;
                bool unique=false,implant=false;
                if(work=="expl")
                {
                    // Одноимённые записи item и weapon не взаимозаменяемы.
                    if(WeaponCatalog.IsMine(id))
                    {
                        source.Require("weapon:"+id);
                        output=OriginalWeaponIds.Runtime(id,0);
                    }
                    else if(!WeaponCatalog.IsGrenade(output)) continue;
                    else source.Require(output);
                }
                else if((string)xml.Attribute("cat")=="weapon")
                {
                    output=OriginalWeaponIds.Runtime(id,0);
                    if(!ExportedWeaponItems.Working(output)) continue;
                    source.Require("weapon:"+id);
                    unique=true;
                }
                else if((string)xml.Attribute("cat")=="armor")
                {
                    output="armor."+id;
                    if(!CosmeticCatalog.Current.TryGet(output,out _) || !ArmorProtectionCatalog.Current.TryGet(output,out _))
                        throw new InvalidOperationException("Не подключена броня для схемы "+entry.key);
                    unique=true;
                }
                else
                {
                    var target=XElement.Parse(source.Require(output).rawXml);
                    // Проклятия и сюжетный сценарий в хабе пока не подключены.
                    if(work=="lab" && id is "potion_purif" or "rollup") continue;
                    implant=(string)target.Attribute("tip")=="impl";
                    unique=(int?)target.Attribute("one")>0;
                }
                var needs=new Dictionary<string,int>(StringComparer.Ordinal);
                foreach(var part in xml.Elements("craft"))
                {
                    var key="item:"+(string)part.Attribute("id");
                    source.Require(key);
                    int quantity=(int)part.Attribute("kol");
                    if(quantity<=0) throw new InvalidOperationException("Некорректный расход "+entry.key+" "+key);
                    needs.TryGetValue(key,out int previous);
                    needs[key]=checked(previous+quantity);
                }
                var recipe=new CraftRecipe {scheme=entry.key,output=output,station=station,needs=needs,
                    portableStation=work switch {"lab"=>"mworklab","expl"=>"mworkexpl",_=>null},
                    skill=(string)xml.Attribute("skill"),rank=(int?)xml.Attribute("lvl")??0,
                    amount=(int?)xml.Attribute("kol")??1,alchemy=(string)xml.Attribute("perk")=="potmaster",
                    implant=implant,unique=unique};
                if(needs.Count==0 || recipe.amount<=0 || recipe.rank>0 && !ProgressionCatalog.Original.SkillIds.Contains(recipe.skill))
                    throw new InvalidOperationException("Некорректный рецепт "+entry.key);
                recipes.Add(entry.key,recipe);
                foreach(string part in needs.Keys)
                {
                    if(!ingredients.TryGetValue(part,out var uses))ingredients.Add(part,uses=new List<CraftRecipe>());
                    uses.Add(recipe);
                }
                if(implant)installed.Add(output);
            }
        }
    }
}
