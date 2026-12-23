using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Remains.Content;
using Remains.Presentation;
using Remains.Domain;
using Remains.Gameplay;
using Key=UnityEngine.InputSystem.Key;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;
using UnityEngine.Localization.Metadata;

namespace Remains.Editor
{
    // Use real StringTables, never the runtime Russian fallback or the deduplicated lookup index.
    public static class LocalizationContext
    {
        internal const string Output="Library/LocalizationReview";
        internal const string Snapshot=Output+"/context.json";
        internal static string Note(SharedTableData.SharedTableEntry entry,string id)
        {
            var comments=entry.Metadata.GetMetadatas<Comment>();
            if(comments.Count>1)throw new InvalidDataException("Несколько общих комментариев к ключу "+id);
            string note=comments.Count==1?comments[0].CommentText?.Trim():null;
            return string.IsNullOrEmpty(note) || note=="Comment Text"?null:note;
        }

        [MenuItem("Remains/Локализация/Проверить справочник противников")]
        public static void CheckOpponents()=>NamedOpponentChecks.CheckJournal();

        // Exercise the same entry points as the conversation window, including composite notes.
        public static void CheckDialogue()
        {
            GameLocalization.Initialize();
            var catalog=CampaignCatalog.Load();
            var original=GameLocalization.CurrentLanguage;
            var apply=typeof(GameLocalization).GetMethod("Apply",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)
                ??throw new MissingMethodException(nameof(GameLocalization),"Apply");
            const string hero="Player_104";
            int pages=0;
            var keys=KeyboardBindings.Defaults;
            foreach(var (action,key) in new[]{(PlayerBinding.Inventory,Key.F2),(PlayerBinding.PipItems,Key.F3),
                (PlayerBinding.NextItem,Key.F4),(PlayerBinding.PreviousItem,Key.F6),(PlayerBinding.Heal,Key.F7),(PlayerBinding.UseItem,Key.F8)})
            {
                if(!keys.TryAssign(action,key,out var updated,out var reason))throw new InvalidDataException(reason);
                keys=updated;
            }
            try
            {
                foreach(var language in GameLocalization.Languages)
                {
                    apply.Invoke(null,new object[]{language.code});
                    foreach(var id in catalog.conversations.Keys)
                    {
                        if(string.IsNullOrWhiteSpace(CampaignText.Title(id)))throw new InvalidDataException("Нет заголовка "+id);
                        for(int i=0;i<catalog.Length(id);i++)
                        {
                            var source=CampaignCatalog.Source(id,i);
                            string role=catalog.conversations[source.id].speakers[source.line];
                            string who=CampaignText.Speaker(id,role,hero,CampaignText.Read);
                            if(role=="main")
                            {
                                string expected=id switch
                                {
                                    "storyDial2" or "velvetDial1"=>"unit:mainframe[0]/n[0]",
                                    "storyDial3"=>"unit:mainframe2[0]/n[0]",
                                    "dialMinst3"=>"unit:comm[0]/n[0]",
                                    "mainframeOff"=>"obj:term[0]/n[0]",
                                    _=>throw new InvalidDataException("Нет проверки терминала "+id)
                                };
                                if(who!=CampaignText.Read(expected))
                                    throw new InvalidDataException($"Неверная подпись терминала {language.code} / {id} / {i} / {who}");
                            }
                            string text=CampaignText.Line(source.id,source.line,hero,keys);
                            // The archived helpControl reference is not connected to the Unity journal.
                            if(string.IsNullOrWhiteSpace(text) || text.Contains('|') || text.Contains("@lp") ||
                                id!="helpControl" && System.Text.RegularExpressions.Regex.IsMatch(text,@"@\d+|\{\d+\}") ||
                                role.Length!=0 && string.IsNullOrWhiteSpace(who) || role.StartsWith("lp",StringComparison.Ordinal) && who!=hero)
                                throw new InvalidDataException($"Проверьте диалог {language.code} / {id} / {i} / {role} / {text}");
                            if(id=="begDialInvent" && i==0 && (!text.Contains("F2") || !text.Contains("F3")) ||
                                id=="begDialInvent" && i==2 && (!text.Contains("F4") || !text.Contains("F6") || !text.Contains("F7") ||
                                    text.Split("F8").Length!=3))
                                throw new InvalidDataException($"Клавиши инвентаря {language.code} / {i} / {text}");
                            if(id==PhoenixFriendship.WhistleLesson && i==3 &&
                                (!text.Contains(GameLocalization.Original("item:whistle[0]/n[0]")) || !text.Contains(PhoenixCompanion.CallDelay.ToString())))
                                throw new InvalidDataException($"Инструкция к свистку {language.code} / {text}");
                            pages++;
                        }
                    }
                    for(int i=0;i<3;i++)
                    {
                        string transcript=CampaignText.Line("dialMinst3",20+i,hero,keys);
                        if(CampaignText.Line("dialRanger1",3+i,hero,keys)!=transcript ||
                            catalog.conversations["dialRanger1"].speakers[3+i]!="pip" ||
                            catalog.conversations["dialMinst3"].speakers[20+i]!="main")
                            throw new InvalidDataException($"Запись для СтилХувза {language.code} / {i}");
                    }
                    foreach(string id in new[]{"item:sl_note1","item:sl_note2","item:merc_note1","item:lp_item"})
                    {
                        string note=InventoryNotes.Read(id);
                        if(string.IsNullOrWhiteSpace(note) || note.Contains('|'))
                            throw new InvalidDataException($"Варианты в записке {language.code} / {id}");
                    }
                }
            }
            finally {apply.Invoke(null,new object[]{original});}
            Debug.Log($"DIALOGUE_PASS {catalog.conversations.Count} сцен, {GameLocalization.Languages.Count} языков, {pages} страниц.");
        }

        // Probe the same descriptions, concealed deliveries and check marks as the PipBuck.
        public static void CheckJournal()
        {
            GameLocalization.Initialize();
            var catalog=CampaignCatalog.Load();
            var original=GameLocalization.CurrentLanguage;
            var apply=typeof(GameLocalization).GetMethod("Apply",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)
                ??throw new MissingMethodException(nameof(GameLocalization),"Apply");
            var visitor=new ActorState{progression=new CharacterProgression()};
            int checkedQuests=0;
            try
            {
                foreach(var language in GameLocalization.Languages)
                {
                    apply.Invoke(null,new object[]{language.code});
                    var hint=GameLocalization.Ui("unity/campaign/inspectCamp","F3",37);
                    if(!hint.Contains("F3") || !hint.Contains("37"))throw new InvalidDataException("Осмотр лагеря "+language.code);
                    foreach(var (id,task) in catalog.quests)
                    {
                        var state=new CampaignState{tutorialGears=0};
                        state.objectives.Add(id,new());
                        string title=GameLocalization.Original(CampaignText.QuestKey(id));
                        string Show()
                        {
                            string body=CampaignText.Quest(id,state,visitor);
                            if(string.IsNullOrWhiteSpace(body) || string.IsNullOrWhiteSpace(title) ||
                                body.Contains('|') || title.Contains('|') || body.Contains("@lp"))
                                throw new InvalidDataException($"Текст поручения {id} / {language.code}");
                            return body;
                        }
                        void Expect(string body,int number,bool visible,bool done=false)
                        {
                            string line=GameLocalization.Original(CampaignText.QuestKey(id,number));
                            if(string.IsNullOrWhiteSpace(line) || body.Contains((done?"[+] ":"[ ] ")+line)!=visible)
                                throw new InvalidDataException($"Этап {id}/{number} / {language.code}, видимость {visible}, зачёт {done}");
                        }
                        var start=Show();
                        if(id==GearHunt.Id)
                        {
                            if(!start.Contains("0/"+GearHunt.Required))throw new InvalidDataException("Счётчик шестерёнок "+language.code);
                        }
                        else
                        {
                            foreach(var step in task.steps)Expect(start,step.number,!step.hidden && !step.concealed);
                            if(id==CampaignSearch.Quest)
                            {
                                state.conversations.Add(CampaignSearch.CampArrival);
                                Expect(Show(),2,true);
                                Expect(Show(),3,false);
                            }
                            if(id==CampaignStorm.Quest)
                            {
                                state.objectives[id].AddRange(new[]{1,2});
                                Expect(Show(),3,true);
                                Expect(Show(),4,true);
                                Expect(Show(),5,false);
                            }
                            if(id=="storyMeet")
                            {
                                state.conversations.Add("meetDial1");
                                Expect(Show(),2,false);
                                Expect(Show(),3,true);
                                state.conversations.Clear();
                            }
                            state.objectives[id]=task.steps.Select(s=>s.number).ToList();
                            var full=Show();
                            foreach(var step in task.steps)Expect(full,step.number,true,true);
                        }
                        checkedQuests++;
                    }
                }
            }
            finally {apply.Invoke(null,new object[]{original});}
            Debug.Log($"JOURNAL_PASS заданий и языков {checkedQuests}.");
        }

        // Resolve the actual HUD and terminal bindings, including shared goals and unused AIR advice.
        private static SortedDictionary<string,object> TrialBindings(HashSet<string> keys)
        {
            var result=new SortedDictionary<string,object>(StringComparer.Ordinal);
            foreach(var trial in RoomTrialCatalog.Load().Trials)
            {
                string Key(string local)
                {
                    if(local==null)return null;
                    string table=local.StartsWith("trial.goal.",StringComparison.Ordinal)
                        ? GameLocalization.UiTable : GameLocalization.OriginalTable;
                    string key=table+"/"+local;
                    if(!keys.Contains(key))throw new InvalidDataException($"Нет строки испытания {trial.id}, {key}");
                    return key;
                }
                string land=trial.land=="rbl"?"rbl":WorldFactories.LandEntry(trial.land);
                result.Add(trial.id,new {
                    title=Key($"map:{trial.id}[0]/n[0]"),region=Key($"map:{land}[0]/n[0]"),
                    goal=Key(TrialInstructions.GoalKey(trial)),hint=Key(TrialInstructions.HintKey(trial.id)),
                    clue=Key(TrialInstructions.ClueKey(trial.id)),waves=trial.waves.Length,
                    count=trial.targets.Length+trial.waves.Sum(w=>w.units.Length)
                });
            }
            return result;
        }

        [MenuItem("Remains/Локализация/Выгрузить контекст переводов")]
        public static void Export()
        {
            var index=JsonConvert.DeserializeObject<LocalizationSourceIndex>(
                File.ReadAllText("Assets/Remains/Resources/Content/localization-index.json"));
            var codes=index.languages.Select(l=>l.code).ToArray();
            var contexts=new SortedDictionary<string,string>(StringComparer.Ordinal);
            var rows=new SortedDictionary<string,Dictionary<string,string>>(StringComparer.Ordinal);
            foreach(string name in new[]{GameLocalization.UiTable,GameLocalization.ItemsTable,GameLocalization.OriginalTable})
            {
                var collection=LocalizationEditorSettings.GetStringTableCollection(name);
                if(collection==null || !new HashSet<string>(codes).SetEquals(collection.StringTables.Select(t=>t.LocaleIdentifier.Code)))
                    throw new InvalidDataException("Состав языков не совпадает с индексом игры для "+name);
                var tables=codes.ToDictionary(code=>code,code=>(StringTable)collection.GetTable(code));
                foreach(var entry in tables["ru"].Values)
                {
                    if(name==GameLocalization.OriginalTable && entry.Key.StartsWith("lang:",StringComparison.Ordinal))continue;
                    var row=new Dictionary<string,string>();
                    foreach(var code in codes)row.Add(code,tables[code].GetEntry(entry.Key)?.LocalizedValue);
                    string id=name+"/"+entry.Key;
                    rows.Add(id,row);
                    string note=Note(collection.SharedData.GetEntry(entry.Key),id);
                    if(note!=null)contexts.Add(id,note);
                }
            }
            void CheckSource(string table,string key,string text)
            {
                if(table==GameLocalization.OriginalTable && key.StartsWith("lang:",StringComparison.Ordinal))return;
                if(!rows.TryGetValue(table+"/"+key,out var row) || row["ru"]!=text)
                    throw new InvalidDataException("Нет русского ключа или изменился исходник "+table+"/"+key);
            }
            foreach(var entry in index.entries)CheckSource(entry.table,entry.key,entry.russian);
            var own=new HashSet<string>();
            foreach(string path in Directory.GetFiles("Assets/Remains/Editor","LocalizationOwn*.json"))
                foreach(var entry in JObject.Parse(File.ReadAllText(path))["entries"])
                {
                    string table=(string)entry["table"],key=(string)entry["key"];
                    if(!own.Add(table+"/"+key))throw new InvalidDataException("Повтор перевода "+table+"/"+key);
                    CheckSource(table,key,(string)entry["russian"]);
                    if((bool?)entry["replaceExisting"]==true)
                        foreach(var translation in ((JObject)entry["translations"]).Properties())
                            if(!rows[table+"/"+key].TryGetValue(translation.Name,out string actual) || actual!=(string)translation.Value)
                                throw new InvalidDataException($"В таблицу не перенесена правка {table}/{key} ({translation.Name}) из {path}");
                }
            var catalog=JsonConvert.DeserializeObject<CampaignCatalog>(File.ReadAllText("Assets/Remains/Resources/Content/campaign.json"));
            var scenes=new SortedDictionary<string,object>(StringComparer.Ordinal);
            foreach(var pair in catalog.conversations)
            {
                string id=pair.Key;
                string Key(string key)
                {
                    string full=(key.StartsWith("unity/",StringComparison.Ordinal)?GameLocalization.UiTable:GameLocalization.OriginalTable)+"/"+key;
                    if(!rows.ContainsKey(full))throw new InvalidDataException($"Нет русской строки сцены {id}, {full}");
                    return full;
                }
                string title=pair.Value.title?Key($"txt:{id}[0]/n[0]/t[0]"):null;
                var lines=new List<object>();
                for(int i=0;i<catalog.Length(id);i++)
                {
                    var source=CampaignCatalog.Source(id,i);
                    string role=catalog.conversations[source.id].speakers[source.line];
                    string key=Key(CampaignText.LineKey(source.id,source.line));
                    string speakerKey=null;
                    var speaker=codes.ToDictionary(code=>code,code=>CampaignText.Speaker(id,role,"@lp",k=>
                    {
                        speakerKey=Key(k);
                        return rows[speakerKey][code];
                    }));
                    lines.Add(new {key,role,speaker,speakerKey});
                }
                scenes.Add(id,new {title,lines});
            }
            var quests=new SortedDictionary<string,object>(StringComparer.Ordinal);
            foreach(var (id,task) in catalog.quests)
            {
                string Key(string local)
                {
                    string full=GameLocalization.OriginalTable+"/"+local;
                    if(!rows.ContainsKey(full))throw new InvalidDataException($"Нет строки задания {id}, {full}");
                    return full;
                }
                var lines=new List<object>();
                if(id!=GearHunt.Id)lines.Add(new {key=Key(CampaignText.QuestInfoKey(id)),role="Описание",description=true});
                foreach(var step in task.steps)
                    lines.Add(new {key=Key(CampaignText.QuestKey(id,step.number)),role="Цель "+step.number,
                        step.hidden,step.concealed,step.optional,step.collect,step.count});
                quests.Add(id,new {title=Key(CampaignText.QuestKey(id)),lines});
            }
            Directory.CreateDirectory(Output);
            var textures=TextureLocalizationContext.Export(codes,Output);
            var keys=new HashSet<string>(rows.Keys,StringComparer.Ordinal);
            var afterEffects=XElement.Parse(GameAssets.Load<TextAsset>("Content/stimulants").text)
                .Elements("eff").Where(e=>e.Attribute("postbad")!=null)
                .ToDictionary(e=>(string)e.Attribute("id"),e=>(string)e.Attribute("postbad"));
            File.WriteAllText(Snapshot,JsonConvert.SerializeObject(new {schema=2,contexts,codes,rows,scenes,quests,textures,afterEffects,trials=TrialBindings(keys),
                weapons=WeaponLocalizationContext.Export(keys),itemTitles=ItemLocalizationContext.Export(keys)}));
            File.WriteAllLines(Output+"/without-context.txt",rows.Keys.Where(k=>!contexts.ContainsKey(k)));
            Debug.Log($"Контекст локализации выгружен в {Snapshot}. С контекстом {contexts.Count} из {rows.Count}, сцен {scenes.Count}, языков {codes.Length}.");
        }
    }
}
