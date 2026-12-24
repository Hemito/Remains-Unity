using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // Metadata only. Lines, names and goals are resolved in the local language at display time.
    public sealed class CampaignCatalog
    {
        public sealed class Dialogue
        {
            public bool title;
            public string[] speakers;
        }
        // GameData 1.04 reuses the portrait "main" for these distinct speakers.
        private static readonly (string npc,string dialogue)[] Terminals =
        {
            ("mainframe","storyDial2"), ("mainframe2","storyDial3"), ("comm","dialMinst3")
        };

        internal static string TerminalDialogue(string npc)
        {
            foreach(var terminal in Terminals)
                if(terminal.npc==npc)return terminal.dialogue;
            throw new InvalidDataException("Нет начальной сцены терминала "+npc);
        }

        internal static string TerminalNameKey(string id)
        {
            // Both types of mainframe can issue the same offline notice.
            if(id=="mainframeOff")return "obj:term[0]/n[0]";
            if(id=="velvetDial1")id="storyDial2";
            foreach(var terminal in Terminals)
                if(terminal.dialogue==id)return $"unit:{terminal.npc}[0]/n[0]";
            throw new InvalidDataException("Для реплики компьютера не задан источник в сцене "+id);
        }

        // The two slaver notes alternate the document and Littlepip’s reactions.
        private static readonly (string id,int line)[] firstNote={("surfDialNote",0),("slNote1",0),("surfDialNote",1)};
        private static readonly (string id,int line)[] lastNote=
        {
            ("stableDialNote2",0),("stableDialNote2",1),("slNote2",0),("slNote2",1),("stableDialNote2",2),
            ("slNote2",2),("slNote2",3),("stableDialNote2",3),("slNote2",4),("slNote2",5),("stableDialNote2",4)
        };
        public int Length(string id)=>id switch
        {
            "slNote1"=>firstNote.Length,"slNote2"=>lastNote.Length,_=>conversations[id].speakers.Length
        };
        public static (string id,int line) Source(string id,int index)=>id switch
        {
            "slNote1"=>firstNote[index],"slNote2"=>lastNote[index],_=>(id,index)
        };
        public sealed class Quest
        {
            public int xp,reputation,bonusPoints;
            public bool side,collection,delivery;
            public string land,skill,requiredQuest;
            public int landLevel,skillPoints;
            public string report,begin,end;
            public string hunt,victim,visit;
            public int targetCount;
            public Reward[] deposits,rewards;
            public Step[] steps,parts;
        }
        public sealed class Reward
        {
            public string key;
            public int count,grade;
            public bool worn;
            public string Definition=>grade==0?OriginalWeaponIds.HandMadeItem(key)??key:key+":grade:"+grade;
        }
        public IEnumerable<string> MainQuests
        {
            get { foreach(var pair in quests)if(!pair.Value.side)yield return pair.Key; }
        }
        public sealed class Step
        {
            public int number;
            public string collect;
            public int count,pay;
            public bool consume,weapon,concealed;
            public bool optional,hidden,result;
        }
        public int version;
        public Dictionary<string,float> suit;
        public Dictionary<string,string> cast;
        public HashSet<string> phoenixPerches;
        public Dictionary<string,Quest> quests;
        internal readonly Dictionary<string,string> huntsByTrial=new(StringComparer.Ordinal);
        public Dictionary<string,Dialogue> conversations;
        internal float shieldMagic,shieldMana,shieldDelay;
        private static CampaignCatalog loaded;
        public static CampaignCatalog Load()
        {
            if(loaded!=null)return loaded;
            var asset=GameAssets.Load<TextAsset>("Content/campaign");
            if(asset==null)throw new InvalidDataException("Нет каталога Content/campaign.");
            var data=JsonConvert.DeserializeObject<CampaignCatalog>(asset.text);
            if(data?.version!=2 || data.suit==null || data.cast==null || data.quests==null || data.conversations==null)
                throw new InvalidDataException("Проверьте версию и структуру Content/campaign.");
            var shield=System.Xml.Linq.XElement.Parse(ExportedContentCatalog.Load().Require("item:sp_mshit").rawXml);
            data.shieldMagic=(float)shield.Attribute("magic");
            data.shieldMana=(float)shield.Attribute("mana");
            data.shieldDelay=(float)shield.Attribute("culd");
            if(!(data.shieldMagic>0 && data.shieldMana>0 && data.shieldDelay>0) || (string)shield.Attribute("snd")!="mshit")
                throw new InvalidDataException("Проверьте параметры щита sp_mshit.");
            foreach(string key in new[]{"shitArmor","maxhp","healMult","allSpeedMult","allDamMult","allPrecMult","meleeR","allDManaMult","ableFly","knocked","recManaMin"})
                if(!data.suit.TryGetValue(key,out float value) || !float.IsFinite(value) || value<=0)
                    throw new InvalidDataException("Проверьте характеристику Брони Аликорна "+key);
            foreach(var pair in data.conversations)
                if(pair.Value?.speakers==null || pair.Value.speakers.Length==0)
                    throw new InvalidDataException("Пустой диалог "+pair.Key);
            foreach(var pair in data.quests)
            {
                var ids=new HashSet<int>();
                if(pair.Value?.steps==null || pair.Value.steps.Length==0 || pair.Value.xp<0)
                    throw new InvalidDataException("Некорректное задание "+pair.Key);
                if(pair.Key==GearHunt.Id)GearHunt.Validate(pair.Value);
                else if(pair.Key==PhoenixFriendship.Id)PhoenixFriendship.Validate(data,pair.Value);
                else if(pair.Key==CampaignCaptives.Id)CampaignCaptives.Validate(pair.Value);
                else if(pair.Value.side)
                {
                    if(pair.Key==CryoTrial.Id)CryoTrial.Validate(pair.Value);
                    if(pair.Key==AutoDocRepair.Id)AutoDocRepair.Validate(pair.Value);
                    if(pair.Value.requiredQuest is {} prerequisite &&
                        (prerequisite==pair.Key || !data.quests.TryGetValue(prerequisite,out var parent) || !parent.collection))
                        throw new InvalidDataException($"Неверная зависимость {pair.Key} от {prerequisite}.");
                    if(pair.Value.collection)CampaignOrders.Validate(pair.Key,pair.Value);
                    if(pair.Value.hunt!=null)CampaignHunts.Validate(data,pair.Key,pair.Value);
                    if(pair.Value.deposits!=null)
                        foreach(var d in pair.Value.deposits)
                        {
                            if(d.count<=0)throw new InvalidDataException("Неверный аванс "+pair.Key);
                            ExportedContentCatalog.Load().Require(d.key);
                        }
                    if(pair.Value.begin!=null && !data.conversations.ContainsKey(pair.Value.begin) ||
                        (pair.Value.end!=null ? !data.conversations.ContainsKey(pair.Value.end) : !pair.Value.collection && pair.Value.hunt==null) ||
                        !data.cast.ContainsKey(pair.Value.report) ||
                        pair.Value.rewards==null || pair.Value.reputation<0)
                        throw new InvalidDataException("Нет данных для сдачи задания "+pair.Key);
                    foreach(var reward in pair.Value.rewards)
                    {
                        if(reward.count<=0)throw new InvalidDataException("Неверная награда "+pair.Key);
                        if(reward.key.StartsWith("armor.",StringComparison.Ordinal))CosmeticCatalog.Load().Get(reward.key);
                        else ExportedContentCatalog.Load().Require(reward.key);
                    }
                }
                foreach(var step in pair.Value.steps)
                    if(step.number<1 || !ids.Add(step.number))throw new InvalidDataException("Повтор или неверный этап "+pair.Key);
            }
            if(!data.quests.TryGetValue(PowerArmorOrder.Id,out var armor) || !armor.side ||
                armor.end!=PowerArmorOrder.Report || armor.report!="vendor_armor" || armor.steps.Length!=2 ||
                armor.steps[0] is not {number:1,count:>0,consume:true} || "item:"+armor.steps[0].collect!=PowerArmorLoot.Part ||
                armor.steps[1].number!=2 || armor.rewards.Length!=0 || armor.xp!=0)
                throw new InvalidDataException("Проверьте этапы задания "+PowerArmorOrder.Id);
            LostPistol.Validate(data);
            return loaded=data;
        }
    }
}
