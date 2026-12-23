using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    public sealed class StimulantCatalog
    {
        public sealed class Effect
        {
            public string id,post,group;
            public int seconds,min,max;
            public bool food,chemical;
            public bool Alcohol=>id=="drunk";
            internal int[] thresholds;
            public int RankAt(double remaining)=>!Alcohol?1:
                remaining>thresholds[2]?4:remaining>thresholds[1]?3:remaining>thresholds[0]?2:1;
            public bool PermanentCurse=>id=="curse";
            public bool Purifiable=>PermanentCurse || Mental || Curse;
            public bool Mental=>id is "disorient" or "horror" or "vote";
            public bool Curse=>id is "stupor" or "weak" or "pinkcloud" or "relat" or "fetter" or "sacrifice" or "antil";
            public bool TimedOnly=>post==null && (Curse || food || Mental || chemical || id is "stealth" or "post_chance" or "antidote");
            public bool Detoxable=>!Purifiable && !food && id is not ("potion_rat" or "stealth" or "post_chance" or "antidote");
            // Защитные заклинания ещё не подключены. Для борща показываем только действующее сопротивление.
            public string InfoKey=>id=="potion_shadow"?"unity/items/shadow":$"eff:{(id=="f_borsch"?"f_vulner":id)}[0]/info[0]";
            public string[] cancels;
            internal string[][] descriptions;
            // At stage four melee damage falls instead of rising. The original introduction only fits stages 1–3.
            public string DescriptionKey(int rank)=>Alcohol && rank==4?"unity/items/drunk4":InfoKey;
            public string FormatDescription(int rank,string description,Remains.Gameplay.KeyboardBindings keys)
                =>DescriptionVariables.Format(descriptions,rank,DescriptionVariables.Controls(id,description,keys));
            public readonly Dictionary<string,float[]> modifiers=new();
        }

        private static StimulantCatalog original;
        public static StimulantCatalog Original=>original??=new StimulantCatalog();
        public readonly int detox,poisonCure;
        public readonly int hydraHealing,pinkDamage;
        public readonly float maximumThrowScale;
        private readonly Dictionary<string,int> drinks=new(StringComparer.Ordinal);
        public int AlcoholSeconds(string id)=>drinks.GetValueOrDefault(Canonical(id));
        public readonly int alcoholDamage;
        private readonly Dictionary<string,Effect> effects=new(),items=new();
        public Effect Get(string id)=>effects.TryGetValue(id,out var effect)?effect:
            throw new InvalidOperationException($"Отсутствует эффект стимулятора {id}.");
        public static string Canonical(string item)=>ProgressionCatalog.ItemKey(item);
        public bool Find(string item,out Effect effect)=>items.TryGetValue(Canonical(item),out effect);

        private StimulantCatalog()
        {
            var source=GameAssets.Load<TextAsset>("Content/stimulants");
            if(!source) throw new InvalidOperationException("Отсутствует каталог Content/stimulants.");
            var exported=ExportedContentCatalog.Load();
            var detoxin=XElement.Parse(exported.Require("item:detoxin").rawXml);
            detox=(int)detoxin.Attribute("detox");
            poisonCure=(int)detoxin.Attribute("hpoison");
            foreach(var node in XElement.Parse(source.text).Elements("eff"))
            {
                var effect=new Effect {id=(string)node.Attribute("id"),post=(string)node.Attribute("postbad"),
                    seconds=(int?)node.Attribute("t")??0,descriptions=DescriptionVariables.Read(node),
                    food=(string)node.Attribute("tip")=="3",chemical=(string)node.Attribute("him")=="1",
                    cancels=node.Elements("del").Select(n=>(string)n.Attribute("id")).ToArray()};
                if(effect.PermanentCurse?node.Attribute("t")!=null:effect.seconds<=0) throw new InvalidOperationException($"Неверная длительность {effect.id}.");
                if(!effect.PermanentCurse && ((string)node.Attribute("tip")=="4")!=effect.Purifiable)
                    throw new InvalidOperationException("Не совпадает тип очищаемого эффекта "+effect.id);
                if(effect.Alcohol)
                {
                    effect.seconds=1000; // Unit.addEffect caps additive effects at 30000 ticks.
                    alcoholDamage=(int)node.Attribute("val");
                    effect.thresholds=Enumerable.Range(1,3).Select(i=>(int)node.Attribute("lvl"+i)).ToArray();
                    if(alcoholDamage<=0 || effect.descriptions.Length!=4 || effect.thresholds[0]<=0 ||
                       effect.thresholds[0]>=effect.thresholds[1] || effect.thresholds[1]>=effect.thresholds[2] ||
                       effect.thresholds[2]>=effect.seconds) throw new InvalidOperationException("Некорректные ступени опьянения.");
                    // У исходных textvar порядок 4, 1, 2, 3. Сопоставляем с фактическими v1…v4.
                    effect.descriptions=effect.descriptions.Skip(1).Append(effect.descriptions[0]).ToArray();
                }
                if(effect.id=="pinkcloud")
                {
                    pinkDamage=(int)node.Attribute("val");
                    if(pinkDamage<=0) throw new InvalidOperationException("Неверный урон проклятия Розового Облака.");
                }
                if(effect.id=="hydra")
                {
                    hydraHealing=(int)node.Attribute("val");
                    if(hydraHealing<=0) throw new InvalidOperationException("Неверная доза лечения Гидры.");
                }
                effects.Add(effect.id,effect);
                foreach(var sk in node.Elements("sk"))
                {
                    string key=(string)sk.Attribute("id");
                    if((string)sk.Attribute("tip")=="res") key="res:"+DamageTypes.FromOriginal((int)sk.Attribute("id"));
                    if(key=="healMult" && (string)sk.Attribute("ref")=="add") key="healBonus";
                    if(key=="metaMult" && (string)sk.Attribute("ref")=="mult") key="healingRateScale";
                    if(key=="dexter" && (string)sk.Attribute("ref")=="mult") key="dexterityScale";
                    if(key=="visiMult" && (string)sk.Attribute("ref")=="add") key="visibilityBonus";
                    if(key=="spellsDamMult" && (string)sk.Attribute("ref")=="mult") key="spellDamageScale";
                    if(key=="meleeDamMult" && (string)sk.Attribute("ref")=="mult") key="meleeDamageScale";
                    float[] values=new float[effect.Alcohol?4:effect.post==null?3:2];
                    for(int i=1;i<=values.Length;i++)
                    {
                        float value=(float?)sk.Attribute("v"+i)??(sk.Attribute("vd")!=null?
                            i*(float)sk.Attribute("vd"):(float)sk.Attribute("v1"));
                        if(!float.IsFinite(value)) throw new InvalidOperationException($"Неверный коэффициент {effect.id}/{key}.");
                        values[i-1]=value;
                    }
                    effect.modifiers.Add(key,values);
                }
                if(effect.post==null) continue;
                string item="item:"+effect.id;
                var xml=XElement.Parse(exported.Require(item).rawXml);
                effect.group=(string)xml.Attribute("ad");
                if(effect.group!=null)
                {
                    effect.min=(int)xml.Attribute("admin");
                    effect.max=(int)xml.Attribute("admax");
                }
                if((string)xml.Attribute("effect")!=effect.id || effect.group!=null && effect.group!=effect.post ||
                    effect.min<0 || effect.max<effect.min) throw new InvalidOperationException($"Неверная связь {item} и {effect.id}.");
                items.Add(item,effect);
            }
            foreach(var effect in items.Values)
            {
                Get(effect.post);
                foreach(string id in effect.cancels) Get(id);
            }
            foreach(var entry in exported.items)
            {
                if(entry.category!="item" || entry.ItemType!="food" &&
                   entry.sourceId is not ("radx" or "potion_mage" or "potion_pink" or "potion_swim" or "potion_chance" or "stealth"
                       or "potion_infra" or "potion_fly" or "potion_shadow" or "potion_rat" or "antidote")) continue;
                var item=XElement.Parse(entry.rawXml);
                string effectId=entry.sourceId=="stealth"?"stealth":(string)item.Attribute("effect");
                if(item.Attribute("alc")!=null)
                {
                    int duration=checked(10*(int)item.Attribute("alc"));
                    if(duration<=0 || effectId!=null)throw new InvalidOperationException("Некорректный напиток "+entry.key);
                    drinks.Add(entry.key,duration);
                    effectId="drunk";
                }
                if(effectId==null) continue;
                var effect=Get(effectId);
                if(!effect.TimedOnly) throw new InvalidOperationException($"Некорректный временный эффект {entry.key}/{effectId}.");
                items.Add(entry.key,effect);
            }
            maximumThrowScale=effects.Values.Where(e=>e.modifiers.ContainsKey("throwForce"))
                .SelectMany(e=>e.modifiers["throwForce"]).Append(1f).Max();
        }
    }
}
