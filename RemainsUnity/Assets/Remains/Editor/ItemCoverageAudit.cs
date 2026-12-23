using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Gameplay;
using Remains.Presentation;
using Remains.Serialization;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using Key=UnityEngine.InputSystem.Key;
using UnityEngine.Localization.Tables;

namespace Remains.Editor
{
    // Export observed routes, not a claim that holding an object implements its special effect.
    public static class ItemCoverageAudit
    {
        public static void RunBatch()
        {
            try
            {
                if(Environment.GetCommandLineArgs().Contains("-applyItemLabels"))
                {
                    WorldCatalogUiAuthoring.RegisterStrings();
                    LocalizationOwnAuthoring.Apply("magic.shot.price");
                    LocalizationOwnAuthoring.Apply("items.detoxin");
                    LocalizationOwnAuthoring.Apply("unity/items/ammo_variant");
                    LocalizationOwnAuthoring.Apply("unity/items/remote");
                    LocalizationOwnAuthoring.Apply("unity/items/paint");
                    LocalizationOwnAuthoring.Apply("items.paint.action");
                    LocalizationOwnAuthoring.Apply("items.paint.full");
                    LocalizationOwnAuthoring.Apply("trade.stock");
                    LocalizationOwnAuthoring.Apply("trade.xp");
                    LocalizationOwnAuthoring.Apply("trade.deliver");
                    LocalizationOwnAuthoring.Apply("unity/items/trade_money");
                    LocalizationOwnAuthoring.Apply("unity/items/trade_sell");
                    LocalizationOwnAuthoring.Apply("unity/items/trade_order");
                    LocalizationOwnAuthoring.Apply("unity/items/trade_binoc");
                    LocalizationOwnAuthoring.Apply("items.needtool");
                    LocalizationOwnAuthoring.Apply("unity/items/tool");
                    LocalizationOwnAuthoring.Apply("unity/items/gel");
                    LocalizationOwnAuthoring.Apply("items.autodoc");
                    LocalizationOwnAuthoring.Apply("items.treat");
                    LocalizationOwnAuthoring.Apply("items.ammo.mismatch");
                    LocalizationOwnAuthoring.Apply("items.ammo.select");
                    LocalizationOwnAuthoring.Apply("unity/items/mana_pending");
                    LocalizationOwnAuthoring.Apply("unity/items/model_pending");
                    LocalizationOwnAuthoring.Apply("unity/items/scheme_pending");
                    LocalizationOwnAuthoring.Apply("unity/items/key_pending");
                    LocalizationOwnAuthoring.Apply("unity/items/paint_pending");
                    LocalizationOwnAuthoring.Apply("unity/items/spell_pending");
                    LocalizationOwnAuthoring.Apply("unity/items/trade_pending");
                    LocalizationOwnAuthoring.Apply("unity/items/ammo_material");
                    LocalizationOwnAuthoring.Apply("unity/items/return");
                    LocalizationOwnAuthoring.Apply("items.return.confirm");
                    LocalizationOwnAuthoring.Apply("items.read.note");
                    LocalizationOwnAuthoring.Apply("unity/items/shadow");
                    LocalizationOwnAuthoring.Apply("unity/items/flight");
                    LocalizationOwnAuthoring.Apply("unity/items/infra");
                    LocalizationOwnAuthoring.Apply("items.armor.radiation");
                    LocalizationOwnAuthoring.Apply("items.armor.oxygen");
                    LocalizationOwnAuthoring.Apply("unity/items/ammo_pending");
                    LocalizationOwnAuthoring.Apply("unity/items/stealth");
                    LocalizationOwnAuthoring.Apply("unity/items/runa");
                    LocalizationOwnAuthoring.Apply("unity/items/reboot");
                    LocalizationOwnAuthoring.Apply("items.unlock.target");
                    LocalizationOwnAuthoring.Apply("items.unlock.rejected");
                    LocalizationOwnAuthoring.Apply("unity/items/stat_aj");
                    LocalizationOwnAuthoring.Apply("unity/items/stat_fl");
                    LocalizationOwnAuthoring.Apply("unity/items/stat_pp");
                    LocalizationOwnAuthoring.Apply("unity/items/stat_rd");
                    LocalizationOwnAuthoring.Apply("unity/items/stat_rr");
                    LocalizationOwnAuthoring.Apply("unity/items/stat_tw");
                    LocalizationOwnAuthoring.Apply("unity/items/blackbook");
                    LocalizationOwnAuthoring.Apply("unity/items/impl_regen");
                    LocalizationOwnAuthoring.Apply("items.ingredient");
                    LocalizationOwnAuthoring.Apply("items.module.install");
                    LocalizationOwnAuthoring.Apply("items.module.installed");
                    AssetDatabase.SaveAssets();
                    LocalizationOwnAuthoring.ValidateCoverage();
                }
                Run();DebugItemsChecks.Run();CraftingChecks.CheckRecipes();StimulantChecks.RunBatch();EditorApplication.Exit(0);
            }
            catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
        }

        // Exercise the runtime text routes including aliases and substitutions, without saving a language preference.
        private static void CheckEffectText(KeyboardBindings bindings,string language,ItemTextCatalog texts)
        {
            void Check(string id,string actual,params string[] expected)
            {
                if(string.IsNullOrWhiteSpace(actual) || System.Text.RegularExpressions.Regex.IsMatch(actual,@"[#@]\d+|\[br\]") ||
                    expected.Any(fragment=>!actual.Contains(fragment)))
                    throw new InvalidDataException($"Описание эффекта {language} / {id} / {actual}");
            }
            string Perk(string id)=>ProgressionCatalog.Original.FormatDescription(id,1,
                GameLocalization.Original($"eff:{id}[0]/info[0]"),bindings);
            Check("grenader",Perk("grenader"),"[F6]");
            Check("selflevit",Perk("selflevit"),"[F8]","[F2][F12][F3][F1]");
            Check("spell_port",Perk("spell_port"),"[F9]","[F10]");
            Check("telethrow",Perk("telethrow"),"[F11]");
            Check("magic",Perk("magic").Replace("[br]","\n"),"5%","10%");
            Check("sapper",Perk("sapper"),"100%");
            Check("radchild",Perk("radchild"),"80%");
            string Status(string id,int rank,bool addiction=false)=>
                new StatusEffects.Row(id,rank,0,addiction).Description(bindings);
            Check(RatForm.Item,Status(RatForm.Effect,1),"[F4]");
            Check("post_dash",Status("post_dash",1),"10%");
            Check("post_dash_ad",Status("post_dash",3,true),"25%","30");
            Check("post_medx",Status("post_medx",2),"20%");
            Check("drunk",Status("drunk",1),"+10%");
            Check("drunk",Status("drunk",2),"+20%");
            Check("drunk",Status("drunk",3),"+50%");
            string poisoning=Status("drunk",4);
            Check("drunk",poisoning,"-50%","+200%");
            Check("item:spirt",texts.Description("item:spirt",nameof(CheckEffectText),new CharacterProgression(),bindings),poisoning);
        }

        public static void CheckLocalizedCards()
        {
            GameLocalization.Initialize();
            WeaponCatalog.Load();Anatomy.Load();ActorTypes.Load();CosmeticCatalog.Load();
            var texts=ItemTextCatalog.Load();
            var items=DebugItems.Build();
            var exported=ExportedContentCatalog.Load();
            var original=GameLocalization.CurrentLanguage;
            var apply=typeof(GameLocalization).GetMethod("Apply",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)
                ??throw new MissingMethodException(nameof(GameLocalization),"Apply");
            var marker=new System.Text.RegularExpressions.Regex(@"[#@]\d+|\[br\]|\{\d+\}");
            var bindings=KeyboardBindings.Defaults;
            foreach(var (action,key) in new[]{(PlayerBinding.Reload,Key.F7),(PlayerBinding.Jump,Key.F8),
                (PlayerBinding.Up,Key.F2),(PlayerBinding.Down,Key.F3),(PlayerBinding.Strike,Key.F4),
                (PlayerBinding.Sprint,Key.F6),(PlayerBinding.Teleport,Key.F9),(PlayerBinding.Telekinesis,Key.F10),
                (PlayerBinding.Interact,Key.F11),(PlayerBinding.Left,Key.F12),(PlayerBinding.Right,Key.F1)})
            {
                if(!bindings.TryAssign(action,key,out var updated,out var reason))throw new InvalidDataException(reason);
                bindings=updated;
            }
            int checkedCards=0;
            try
            {
                foreach(var language in GameLocalization.Languages)
                {
                    apply.Invoke(null,new object[]{language.code});
                    var progress=new CharacterProgression();
                    const string context=nameof(CheckLocalizedCards);
                    CheckEffectText(bindings,language.code,texts);
                    foreach(string id in new[]{"item:amul_al","item:impl_intel","item:impl_skin","item:kogit",
                        "item:mod_hacker","item:mod_holo","item:tal_ether","item:tal_moon","item:tal_star","item:tal_sun","item:titansd"})
                    {
                        string template=GameLocalization.Original(id+"[0]/info[0]");
                        string expected=id switch
                        {
                            "item:mod_hacker"=>template.Replace("#1",LockSkillRules.HackerModuleBonus.ToString()),
                            "item:mod_holo"=>template.Replace("#1",ProgressionCatalog.HologramPercent+"%"),
                            _=>ItemUseDetails.FormatCarried(id,template)
                        };
                        if(expected==template || marker.IsMatch(expected) ||
                            !texts.Description(id,context,progress,bindings).Contains(expected))
                            throw new InvalidDataException($"Бонус в карточке {language.code} / {id} / {expected}");
                    }
                    foreach(string id in new[]{"item:s_rollup","s_rollup"})
                        if(texts.Name(id,context)!=GameLocalization.Original("pip:recipe[0]/n[0]")+" «"+texts.Name("item:rollup",context)+"»")
                            throw new InvalidDataException($"Не совпадает рецепт самокрутки {language.code} / {id}");
                    foreach(string model in new[]{"bfg","arson"})
                    {
                        string expected=GameLocalization.Original("weapon:"+model+"[0]/n[0]").Split('|').Last();
                        foreach(string id in new[]{model,"weapon:"+model,"weapon:"+model+":grade:0"})
                            if(texts.Name(id,context)!=expected)
                                throw new InvalidDataException($"Неверный вариант названия {language.code} / {id}");
                        if(model=="arson" && texts.Name("weapon:arson:grade:1",context)!=expected+OriginalItemTextAuthoring.GradeSuffix)
                            throw new InvalidDataException($"Неверное название второй модели {language.code} / {model}");
                    }
                    if(texts.Name("grenade",context).EndsWith("!",StringComparison.Ordinal) ||
                        texts.Name("grenade",context).EndsWith("！",StringComparison.Ordinal))
                        throw new InvalidDataException($"Вместо названия гранаты показана реплика / {language.code}");
                    foreach(var item in items)
                    {
                        string id=item.id,name=texts.Name(id,context),description=texts.Description(id,context,progress,bindings);
                        if(string.IsNullOrWhiteSpace(name) || name=="["+id+"]" || string.IsNullOrWhiteSpace(description) || description=="["+id+"]" ||
                            name.Contains('|') || marker.IsMatch(name) || marker.IsMatch(description))
                            throw new InvalidDataException($"Неполная карточка {language.code} / {id} / {name} / {description}");
                        if(id is "p10" or "batt" or "item:x37" || AmmoVariants.Find(id)!=null)
                            CheckKey(PlayerBinding.Reload);
                        if(id==RatForm.Item)CheckKey(PlayerBinding.Strike);
                        if(id=="item:potion_fly")
                        {
                            CheckKey(PlayerBinding.Jump);CheckKey(PlayerBinding.Up);CheckKey(PlayerBinding.Down);
                        }
                        void CheckKey(PlayerBinding action)
                        {
                            var label=bindings.Label(action);
                            if(description.IndexOf(label,StringComparison.Ordinal)<0 ||
                                description.IndexOf(label,StringComparison.Ordinal)!=description.LastIndexOf(label,StringComparison.Ordinal))
                                throw new InvalidDataException($"Привязка {action} / {label} в карточке {language.code} / {id} / {description}");
                        }
                        if(exported.TryItem(id,out var entry) && entry.key==id &&
                            (entry.ItemType=="spec" || id is CampaignPatient.Vaccine or HubTrade.PulseBomb or "item:secret_doc" or "item:rollup" or "item:key_raiders"))
                        {
                            var key=HubTradeCatalog.InfoKey(id)??(id=="item:rollup"?"unity/items/smoke_order":id+"[0]/info[0]");
                            var expected=GameLocalization.Text(key,null,context).Replace("[br]","\n");
                            if(item.category==DebugItems.Formal || string.IsNullOrWhiteSpace(expected) || !description.StartsWith(expected,StringComparison.Ordinal)
                                || texts.Description(entry.sourceId,context,progress,bindings)!=description || texts.Name(entry.sourceId,context)!=name)
                                throw new InvalidDataException($"Карточка задания {language.code} / {id} / {entry.sourceId} / {key} / {description}");
                        }
                        checkedCards++;
                    }
                    if(texts.Name("energy",context)==texts.Name("item:energy",context))
                        throw new InvalidDataException($"Совпали названия пистолета и книги {language.code} / energy");
                }
            }
            finally {apply.Invoke(null,new object[]{original});}
            Debug.Log($"ITEM_CARDS_PASS {items.Count} × {GameLocalization.Languages.Count} = {checkedCards}");
        }

        public static void Run()
        {
            WeaponCatalog.Load();
            Anatomy.Load();ActorTypes.Load();
            CosmeticCatalog.Load();
            var source=ExportedContentCatalog.Load();
            var recipes=CraftingCatalog.Load();
            var outputs=recipes.Recipes.ToLookup(r=>r.output,r=>r.scheme,StringComparer.Ordinal);
            var entries=DebugItems.Build();
            var actions=WeaponCatalog.Rules.ItemActions;
            var filter=new InventoryItemFilter(WeaponCatalog.All,actions);
            var categories=Enum.GetValues(typeof(InventoryCategory)).Cast<InventoryCategory>()
                .Where(c=>c!=InventoryCategory.All).ToArray();
            var tables=LocalizationEditorSettings.GetStringTableCollection(GameLocalization.ItemsTable)
                .StringTables.Cast<StringTable>().ToArray();
            var ru=tables.Single(table=>table.LocaleIdentifier.Code=="ru");
            var old=LocalizationEditorSettings.GetStringTableCollection(GameLocalization.OriginalTable)
                .StringTables.Cast<StringTable>().ToArray();
            var ui=LocalizationEditorSettings.GetStringTableCollection(GameLocalization.UiTable)
                .StringTables.Cast<StringTable>().ToArray();
            if(ui.Length!=9)throw new InvalidOperationException("Неполный набор языков интерфейса.");
            var original=source.items.Where(e=>e.category=="item").ToDictionary(e=>e.key,StringComparer.Ordinal);
            CheckLocalizedCards();
            CheckTransfer();
            CheckLockTools();
            CheckLastChance();
            CheckReturn();
            CheckLab();
            CheckDrinks();
            ManaHealthChecks.Run();
            HubTradeChecks.Run();
            WallPaintChecks.Run();
            ItemIntegrationChecks.Run();
            HornMagicChecks.Run();
            GameplayAudio.ValidateCatalog(GameAssets.Load<TextAsset>("Presentation/combat-audio").text);
            var ammoAliases=entries.Where(x=>x.category==DebugItems.Ammo)
                .ToDictionary(x=>WeaponAmmunition.CompatibleAmmo(x.id),x=>x.id,StringComparer.Ordinal);
            var extra=new Dictionary<string,string>();
            var sample=FactorySample(new HashSet<string>(entries.Select(e=>e.id).Concat(ammoAliases.Keys),StringComparer.Ordinal),extra);
            foreach(string alias in ammoAliases.Keys)
                if(!filter.Includes(new ItemStack{definition=alias,count=1},InventoryCategory.Ammunition))
                    throw new InvalidOperationException("ПипБак не распознал боезапас "+alias);
            if(old.Length!=9 || tables.Length!=9)throw new InvalidOperationException("Неполный набор языков предметов.");
            foreach(var table in old)
                foreach(string key in new[]{"info:noMedic[0]/n[0]","pip:hp[0]/n[0]","pip:mana[0]/n[0]","pip:rad[0]/n[0]","pip:poison[0]/n[0]","pip:retr[0]/n[0]","info:noUseCombat[0]/n[0]"})
                    if(string.IsNullOrWhiteSpace(table.GetEntry(key)?.LocalizedValue))
                        throw new InvalidOperationException($"Нет подписи {key} на языке {table.LocaleIdentifier}.");
            var rows=new List<object>();
            var covered=new HashSet<string>(StringComparer.Ordinal);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            var mealWorld=new WorldState();
            var diner=new ActorState{id="diner",player=true,connected=true,progression=new CharacterProgression()};
            mealWorld.actors.Add(diner);
            var actor=new ActorState{id="audit",player=true,connected=true,weaponInventoryVersion=1};
            foreach(var entry in entries.OrderBy(v=>v.id,StringComparer.Ordinal))
            {
                string id=entry.id;
                if(!seen.Add(id))throw new InvalidOperationException("Повтор в меню выдачи "+id);
                var item=DebugItems.Create(id,1);
                actor.inventory.Clear();
                actor.inventory.Add(item);
                if(!ItemShortcuts.Assign(actor,"1",item.id,out string reason) || ItemShortcuts.Get(actor,"1")!=item)
                    throw new InvalidOperationException($"Быстрая клавиша для {id}: {reason}");
                string action=actions.Action(item);
                if(id.StartsWith("item:",StringComparison.Ordinal) &&
                    action is StandardItemActions.Consume or StandardItemActions.ReadSkillBook or StandardItemActions.ReadNote or
                        StandardItemActions.OpenKit or StandardItemActions.InstallModule or StandardItemActions.Return)
                {
                    string legacy=id.Substring(5);
                    string oldAction=actions.Action(DebugItems.Create(legacy,1));
                    if(legacy=="energy" ? oldAction!=StandardItemActions.Equip :
                       oldAction!=action || ProgressionItemUse.RequiresPeace(id)!=ProgressionItemUse.RequiresPeace(legacy))
                        throw new InvalidOperationException($"Различаются действия {id}/{legacy}: {action}/{oldAction}.");
                }
                if(LockTools.Kind(id)!=0 && (action!=StandardItemActions.Unlock ||
                    actions.Action(new ItemStack{definition=id.Substring(5),count=1})!=action ||
                    entry.category==DebugItems.Formal))
                    throw new InvalidOperationException("Не подключён инструмент "+id);
                var copy=StateJson.Copy(item);
                if(copy.definition!=id || copy.count!=1 || actions.Action(copy)!=action)
                    throw new InvalidOperationException("При сериализации изменилось действие "+id);
                string key=id.StartsWith("item:",StringComparison.Ordinal)?id:"item:"+id;
                if(!original.TryGetValue(key,out var definition) || (id!=key && id!="grenade" && entry.category!=DebugItems.Ammo))
                    key=null;
                if(key!=null)covered.Add(key);
                var recipe=recipes.Find(id);
                var info=ItemUseDetails.InfoKey(id)??GameLocalization.OriginalItemDescriptionKey(id);
                var originalName=GameLocalization.OriginalItemNameKey(id);
                if(info!=null && info.EndsWith("_pending",StringComparison.Ordinal) && entry.category!=DebugItems.Formal && !recipes.IsIngredient(id))
                    throw new InvalidOperationException($"Работающий предмет помечен недоступным: {id}, {info}.");
                var descriptions=info==null?tables:info.StartsWith("unity/",StringComparison.Ordinal)?ui:old;
                var missing=descriptions.Where(t=>string.IsNullOrWhiteSpace(t.GetEntry(info??id+"/description")?.LocalizedValue))
                    .Select(t=>t.LocaleIdentifier.Code).ToArray();
                if(missing.Length!=0)throw new InvalidOperationException($"Нет описания {id}, ключ {info??id}, языки {string.Join(", ",missing)}.");
                if(ItemUseDetails.IsCarried(id))
                {
                    if(entry.category==DebugItems.Formal || !ItemUseDetails.IsCarried(id.Substring(5)))
                        throw new InvalidOperationException("Не распознан пассивный предмет "+id);
                    foreach(var table in descriptions)
                    {
                        string text=ItemUseDetails.FormatCarried(id,table.GetEntry(info).LocalizedValue);
                        if(System.Text.RegularExpressions.Regex.IsMatch(text,@"#\d"))
                            throw new InvalidOperationException($"Нет значения бонуса {id} {table.LocaleIdentifier}: {text}");
                    }
                }
                var pip=categories.Where(c=>filter.Includes(item,c)).Select(c=>c.ToString()).ToArray();
                if(pip.Length!=1)throw new InvalidOperationException($"Для {id} категорий в ПипБаке: {pip.Length}.");
                var mine=MineRules.PlacedWeapon(id);
                var dose=Restorative.Find(id);
                if(id is "item:potm1" or "item:potm2" or "item:potm3" or "item:sparklecola" or "item:radcola")
                {
                    if(ManaHealth.Dose(id)<=0 || action==StandardItemActions.Hold)
                        throw new InvalidOperationException("Нет действия восстановления здоровья маны "+id);
                }
                if(ReturnRune.IsRune(id) && action!=StandardItemActions.Return)
                    throw new InvalidOperationException("Нет команды возврата "+id);
                if(InventoryNotes.Key(id) is {} note)
                {
                    if(action!=(note==ProgressionCatalog.Diary?StandardItemActions.ReadSkillBook:StandardItemActions.ReadNote))
                        throw new InvalidOperationException("Неверное действие записи "+note);
                    foreach(var page in InventoryNotes.Pages(note))
                        foreach(var table in old)
                            if(string.IsNullOrWhiteSpace(table.GetEntry(page)?.LocalizedValue))
                                throw new InvalidOperationException($"Нет текста {page}, язык {table.LocaleIdentifier}.");
                }
                if(dose!=null) CheckDose(id,dose,action);
                if(recipes.IsInstalledOutput(id)) CheckModule(id,action);
                if(CraftingStation.PortableKind(id)!=null)CheckKit(id,action,recipes);
                if(StimulantCatalog.Original.Find(id,out var timed) && timed.TimedOnly)
                {
                    if(action!=StandardItemActions.Consume) throw new InvalidOperationException("Не назначен приём "+id);
                    if(id==RatForm.Item)TransformationChecks.CheckDose();
                    else CheckMeal(mealWorld,diner,id,timed);
                    foreach(var table in old)
                    {
                        string name=(timed.food?id:"eff:"+timed.id)+"[0]/n[0]";
                        var descriptionTable=timed.InfoKey.StartsWith("unity/",StringComparison.Ordinal)
                            ?ui.Single(t=>t.LocaleIdentifier==table.LocaleIdentifier):table;
                        string text=timed.FormatDescription(1,descriptionTable.GetEntry(timed.InfoKey)?.LocalizedValue??"",KeyboardBindings.Defaults);
                        if(string.IsNullOrWhiteSpace(table.GetEntry(name)?.LocalizedValue) ||
                           string.IsNullOrWhiteSpace(text) ||
                           System.Text.RegularExpressions.Regex.IsMatch(text,@"#\d"))
                            throw new InvalidOperationException($"Некорректный перевод {id} {table.LocaleIdentifier}: {text}");
                    }
                }
                if(mine!=null && (MineRules.PlacedWeapon(OriginalWeaponIds.Runtime(mine,0))!=mine ||
                    MineRules.PlacedWeapon("item:"+mine)!=mine || entry.category==DebugItems.Formal))
                    throw new InvalidOperationException("Несовместимые варианты предмета "+id);
                rows.Add(new {
                    id,source=key,kind=key==null?null:definition.ItemType,
                    model=entry.category==DebugItems.Weapons || id.StartsWith(ExportedWeaponItems.Prefix,StringComparison.Ordinal)?OriginalWeaponIds.SourceId(id):null,
                    entry.category,action,pip,mine,info,restorative=dose!=null,passive=ItemUseDetails.IsCarried(id),
                    station=recipe?.station,output=recipe?.output,uses=recipes.Uses(id).Count,repair=ArmorProtectionCatalog.Current.IsRepairPart(id),
                    madeBy=outputs[id].ToArray(),sample=sample[id].Concat(entry.category==DebugItems.Ammo?
                        sample[WeaponAmmunition.CompatibleAmmo(id)]:Array.Empty<string>()).Distinct().OrderBy(x=>x,StringComparer.Ordinal).ToArray(),
                    name=originalName==null?ru.GetEntry(id+"/name")?.LocalizedValue:
                        old.Single(t=>t.LocaleIdentifier.Code=="ru").GetEntry(originalName)?.LocalizedValue,
                    description=descriptions.Single(t=>t.LocaleIdentifier.Code=="ru").GetEntry(info??id+"/description")?.LocalizedValue,
                    missing
                });
            }
            var absent=original.Keys.Except(covered).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
            var outside=sample.Select(g=>g.Key).Except(seen).Except(ammoAliases.Keys).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            Debug.Log($"Завод 104: разных ID {sample.Count}, вне меню {outside.Length}. {string.Join(", ",outside)}");
            var saved=StateJson.Copy(diner.progression);
            saved.stimulants.Validate();
            if(saved.stimulants.effects.Count!=12 || !Mathf.Approximately(ProgressionCatalog.Original.RadiationDoseMultiplier(saved),.75f) ||
               !Stimulants.Use(saved,"item:detoxin",new System.Random(5)) || saved.stimulants.effects.Count!=3 ||
               !saved.stimulants.effects.Any(e=>e.foodItem!=null) || !saved.stimulants.effects.Any(e=>e.id=="stealth") ||
               Stimulants.Use(saved,"item:detoxin",new System.Random(6)))
                throw new InvalidOperationException("Ошибка совместимости еды, препаратов и детоксина.");
            saved.stimulants.Advance(901);
            if(saved.stimulants.effects.Count!=0) throw new InvalidOperationException("Эффект еды не завершился.");
            var path=Path.Combine(Application.dataPath,"../Logs/item-coverage.json");
            File.WriteAllText(path,JsonConvert.SerializeObject(new {rows,absent,outside,extra,ammoAliases},Formatting.Indented));
            if(absent.Length!=0)throw new InvalidOperationException("Предметы вне меню: "+string.Join(", ",absent));
            Debug.Log($"Маршруты предметов: {entries.Count} записей, исходных предметов {covered.Count}/{original.Count}, вне меню {absent.Length}, таблиц {tables.Length}. Отчёт {path}");
        }

        private static void CheckDrinks()
        {
            var actor=new ActorState{id="drinks",player=true,connected=true,progression=new CharacterProgression()};
            var p=actor.progression;
            var catalog=ProgressionCatalog.Original;
            var random=new System.Random(5);
            void Drink(string id)
            {
                if(!Stimulants.Use(p,"item:"+id,random))throw new InvalidOperationException("Не принят напиток "+id);
            }
            void Check(int rank,double seconds)
            {
                var state=StateJson.Copy(p.stimulants);
                state.Validate();
                var effect=state.effects.Single();
                if(effect.rank!=rank || effect.seconds!=seconds || effect.id!="drunk")
                    throw new InvalidOperationException($"Ступень опьянения {effect.rank} на {effect.seconds} секунд вместо {rank} на {seconds}.");
            }
            Drink("beer");Drink("braga");Check(1,150);
            Drink("cordial");Check(2,350);
            Drink("schnapps");Check(3,750);
            Drink("hooch");Check(4,1000);
            Drink("spirt");Check(4,1000);
            if(!Mathf.Approximately(catalog.PlayerDexterity(p),.2f) || catalog.HeadTraumaManaMultiplier(p)!=3 ||
                !PlayerPoison.Advance(actor,1,new DamageReceiver(new PrototypeDamageRule())) || actor.health>=100)
                throw new InvalidOperationException("Нет последствий сильного опьянения.");
            p.stimulants.Advance(200);Check(3,800);
            p.stimulants.Advance(450);Check(2,350);
            p.stimulants.Advance(200);Check(1,150);
            p.stimulants.Advance(150);
            if(p.stimulants.effects.Count!=0 || catalog.PlayerDexterity(p)!=1)
                throw new InvalidOperationException("Опьянение не прошло.");
        }

        private static void CheckReturn()
        {
            const string trial="factory:0:trial:maze";
            var world=new WorldState{trials=new(){[trial]=new TrialProgress{id="maze",prizes=new(){"safe"}}}};
            var actor=new ActorState{id="traveller",level=trial,player=true,connected=true,anatomy="pony"};
            var peer=new ActorState{id="peer",level=trial,player=true,connected=true};
            world.actors.Add(actor);
            world.actors.Add(peer);
            var hub=RoomLayout.Load("hub",world);
            var content=RoomContentBatch.Read(RoomAuthoring.Load("hub",world),"hub");
            var landing=TravelPoint.LandingRejection(TravelLanding.Preview(world,"hub",hub,content),Anatomy.Movement(actor),null);
            if(landing!=null)throw new InvalidOperationException("Руна не может доставить в хаб. "+landing);
            var item=InventoryStacks.Add(actor,SharedInventory.Create("item:retr",2));
            string Reject(string destination="hub",bool paused=false)=>TravelRules.Rejection(actor,actor.level,destination,
                actor.generation,actor.lifecycleSequence,paused,world:world,rune:item.id);
            actor.inventoryReservations[item.id]=2;
            if(Reject()==null || ReturnRune.TryReturn(world,actor,item.id,"reserved",hub))
                throw new InvalidOperationException("Расход зарезервированной руны.");
            actor.inventoryReservations.Clear();
            var enemy=new ActorState{id="enemy",target=actor.id,level=trial,player=false};
            world.actors.Add(enemy);
            if(Reject()!=TravelNotice.Combat || ReturnRune.TryReturn(world,actor,item.id,"combat",hub))
                throw new InvalidOperationException("Руна сработала в бою.");
            enemy.target=null;
            foreach(string level in new[]{"factory:0","factory:0:back:0,1",WorldFactories.Sewer,WorldFactories.Stable,trial})
            {
                actor.level=level;
                if(Reject()!=null || Reject("factory:1")==null || Reject(paused:true)!=TravelNotice.Paused)
                    throw new InvalidOperationException("Неверные условия возврата из "+level);
            }
            if(!ReturnRune.TryReturn(world,actor,item.id,"accepted",hub) || actor.level!="hub" || Reject()==null ||
                item.count!=1 || peer.level!=trial || world.trials[trial].completed || world.trials[trial].prizes.Single()!="safe")
                throw new InvalidOperationException($"Ошибка выхода по руне. layout={hub.id}, actor={actor.level}, peer={peer.level}, count={item.count}, trial={world.trials[trial].completed}.");
            var door=new DoorState{id="exit",level=trial,open=true};
            world.doors.Add(door);
            var controls=new TrialControls(world,d=>d==door);
            controls.Leave(trial,new[]{actor,peer});
            if(!door.open || world.trials[trial].completed || world.trials[trial].prizes.Single()!="safe")
                throw new InvalidOperationException("Выход при оставшемся напарнике завершил испытание.");
            var saved=StateJson.Copy(world);
            var traveller=saved.actors.Single(x=>x.id==actor.id);
            traveller.level=trial;
            if(ReturnRune.TryReturn(saved,traveller,item.id,"accepted",hub) || InventoryStacks.Find(traveller,item.id)?.count!=1)
                throw new InvalidOperationException("Повторный расход руны после загрузки.");
            var old=InventoryStacks.Add(traveller,SharedInventory.Create("retr",1));
            if(!ReturnRune.TryReturn(saved,traveller,old.id,"legacy",hub) || InventoryStacks.Find(traveller,old.id)!=null)
                throw new InvalidOperationException("Не сработала последняя руна со старым ID.");
        }

        private static void CheckLab()
        {
            var room=new RoomLayout{id="lab",left=-8,right=8,bottom=-8,top=8,
                platforms=new[]{new RoomSurface{x=-8,y=-1,width=16,height=1}},ladders=Array.Empty<RoomLadder>()};
            var actor=new ActorState{id="lab",level="lab",player=true,connected=true,anatomy="pony",y=2,progression=new CharacterProgression()};
            var p=actor.progression;
            var rolls=new System.Random(5);
            var catalog=ProgressionCatalog.Original;
            float radius=catalog.TrapVisibilityMultiplier(p);
            if(!Stimulants.Use(p,"potion_infra",rolls) || Stimulants.Add(p,"infravis")!=1 ||
                catalog.TrapVisibilityMultiplier(p)!=10*radius || !Stimulants.Use(p,"potion_fly",rolls))
                throw new InvalidOperationException("Не включилось инфразрение или зелье полёта.");
            p.stimulants.Advance(60);
            if(catalog.TrapVisibilityMultiplier(p)!=radius || Stimulants.Add(p,"infravis")!=0)
                throw new InvalidOperationException("Не завершилось инфразрение.");
            var motion=new MovementController(room);
            motion.Step(actor,Vector2.up,true,.05f);
            float high=actor.y;
            motion.Step(actor,Vector2.zero,false,.05f);
            if(high<=2 || actor.y!=high || actor.vy!=0) throw new InvalidOperationException("Не включился полёт.");
            room.levitationDisabled=true;
            motion.Step(actor,Vector2.up,false,.05f);
            if(actor.y>=high) throw new InvalidOperationException("Полёт в зоне запрета.");
            room.levitationDisabled=false;
            motion.Step(actor,Vector2.up,true,.05f);
            if(actor.vy<=0)throw new InvalidOperationException("Повторный взлёт.");
            p.stimulants.Advance(300);
            motion.Step(actor,Vector2.up,false,.05f);
            if(Stimulants.Add(p,"ableFly")!=0 || actor.vy>=MovementSettings.Load().walkSpeed*1.3f)
                throw new InvalidOperationException("Не завершился полёт.");

            float mass=catalog.TelekinesisMassScale(p);
            if(!Stimulants.Use(p,"stealth",rolls) || !Stimulants.Use(p,"potion_shadow",rolls) ||
                !Stimulants.AttackBlocked(actor) || catalog.TrapActivation(actor)!=0 ||
                !Mathf.Approximately(catalog.TelekinesisMassScale(p),.01f*mass) ||
                !Mathf.Approximately(catalog.DamageProtection(p).multiplier,.1f) ||
                catalog.SneakObservationScale(p,"raider")!=0 || catalog.FootstepNoiseRadius(p,10)!=0 ||
                p.stimulants.effects.Any(a=>a.id=="stealth"))
                throw new InvalidOperationException("Неверные ограничения теневой формы.");
            if(!Stimulants.Use(p,"stealth",rolls) || Stimulants.AttackBlocked(actor))
                throw new InvalidOperationException("Устройство не отменило теневую форму.");
            Stimulants.Use(p,"potion_shadow",rolls);
            p.stimulants.Advance(60);
            if(Stimulants.AttackBlocked(actor) || catalog.TrapActivation(actor)==0)
                throw new InvalidOperationException("Остались ограничения тени.");
            var damage=new DamageReceiver(new PrototypeDamageRule());
            PlayerPoison.Treat(actor,-10);
            if(PlayerPoison.Advance(actor,.5,damage))throw new InvalidOperationException("Ранний тик отравления.");
            actor=actor.Copy();
            if(!PlayerPoison.Advance(actor,.5,damage) || actor.health>=100 || actor.poison!=9.8f)
                throw new InvalidOperationException("Не применён урон от яда.");
            var world=new WorldState();world.actors.Add(actor);
            bool Drink(string id)=>ProgressionItemUse.TryCommit(world,actor,InventoryStacks.Add(actor,
                ExportedContentCatalog.Load().CreateFormalItem("item:"+id,0,1)),"skill-book:"+id,rolls);
            if(!Drink("antidote") || actor.poison!=0 || catalog.PerkDamageMultiplier(actor.progression,DamageTypes.Poison)!=.5f)
                throw new InvalidOperationException("Нет защиты от яда.");
            actor.progression.stimulants.Advance(60);
            if(!Drink("potion_stim") || actor.poison!=10 || actor.health!=100 || !Drink("detoxin") || actor.poison!=0)
                throw new InvalidOperationException("Неверное взаимодействие стимулятора и детоксина.");
        }

        private static void CheckLastChance()
        {
            var actor=new ActorState{id="chance",player=true,connected=true,progression=new CharacterProgression()};
            var catalog=ProgressionCatalog.Original;
            var random=new System.Random(3);
            actor.progression.installedModules.Add("item:mod_reanim");
            if(!Stimulants.Use(actor.progression,"stealth",random) ||
                !Mathf.Approximately(catalog.SneakObservationScale(actor.progression,"raider"),.2f))
                throw new InvalidOperationException("Стелс не изменил заметность.");
            actor.progression.stimulants.Advance(60);
            if(!Stimulants.Use(actor.progression,"potion_chance",random) ||
                catalog.SneakObservationScale(actor.progression,"raider")!=1)
                throw new InvalidOperationException("Осталась маскировка или не выпито зелье.");
            actor=actor.Copy();
            actor.organs=new OrganHealth{head=0};
            actor.down=true;actor.health=0;
            if(!Reanimation.TryRecover(actor) || actor.health!=31 || actor.pendingSelfHealing!=270 ||
                actor.organs.head!=1 || !Reanimation.Ready(actor) || Reanimation.TryRecover(actor))
                throw new InvalidOperationException("Неверное срабатывание последнего шанса.");
            actor=actor.Copy();
            var rule=new TypeHitProtectionRule();
            float Hit(string type)=>rule.ResolveContact(actor,type,50,"audit");
            if(Hit(DamageTypes.Physical)!=0 || Hit(DamageTypes.Poison)<=0 || Hit(DamageTypes.Bleed)<=0)
                throw new InvalidOperationException("Неверные исключения защиты последнего шанса.");
            float fast=catalog.SelfHealingPerSecond(actor.progression);
            actor.progression.stimulants.Advance(5);
            if(Hit(DamageTypes.Physical)<=0 || !Mathf.Approximately(fast,10*catalog.SelfHealingPerSecond(actor.progression)))
                throw new InvalidOperationException("Не завершилась защита последнего шанса.");
            actor.down=true;actor.health=0;
            if(!Reanimation.TryRecover(actor) || Reanimation.Ready(actor))
                throw new InvalidOperationException("Не израсходован модуль при повторном нокдауне.");
        }

        private static void CheckLockTools()
        {
            var world=new WorldState();
            var actor=new ActorState{id="tools",level="factory:0",player=true,connected=true,health=100,
                progression=new CharacterProgression()};
            world.actors.Add(actor);
            var rune=InventoryStacks.Add(actor,SharedInventory.Create("runa",2));
            var reboot=InventoryStacks.Add(actor,SharedInventory.Create("item:reboot",1));
            var access=new NearbyDoorAccess();
            var door=new DoorState{level=actor.level,id="door",width=1,height=2,revision=1,
                skillLock=new DoorSkillLock{kind=LockSkillRules.Mechanical,difficulty=4,lockHealth=0}};
            world.doors.Add(door);
            bool Use(string item,long revision)=>LockTools.TryDoor(world,actor,door,access,revision,item,"rune");
            if(Use(reboot.id,1) || Use(rune.id,0))throw new InvalidOperationException("Принята неверная попытка.");
            door.trialSealed=true;
            if(Use(rune.id,1))throw new InvalidOperationException("Руна открыла запечатанную дверь.");
            door.trialSealed=false;
            if(!Use(rune.id,1) || door.Locked || door.open || Use(rune.id,2) || rune.count!=1)
                throw new InvalidOperationException("Руна не сняла заклинивший замок ровно один раз.");
            var box=new ContainerState{level=actor.level,x=actor.x,y=actor.y,lockLevel=5,hackAttemptsRemaining=0,
                extensions=new Dictionary<string,Newtonsoft.Json.Linq.JToken>{{"sourceLockType",LockSkillRules.Electronic}}};
            bool Reset(string operation)=>LockTools.TryContainer(world,actor,box,null,0,reboot.id,operation);
            if(Reset("rune") || !Reset("reset") || box.lockLevel!=0 || Reset("reset") ||
                actor.Copy().inventory.Count!=1 || !world.completedTransactions.Contains("reset"))
                throw new InvalidOperationException("Сбой списания электронной отмычки.");
            var panel=new FactoryPanel("test",actor.level,default,PanelKind.Data);
            var state=new PanelState{remaining=0};
            if(panel.Attempt(state,actor,null)!=FactoryPanel.Result.Locked ||
                panel.Attempt(state,actor,null,true)!=FactoryPanel.Result.Success || !state.resolved)
                throw new InvalidOperationException("Не снята блокировка терминала.");
        }

        private static void CheckTransfer()
        {
            var first=new ActorState{id="giver",player=true,connected=true,progression=new CharacterProgression()};
            var second=new ActorState{id="recipient",player=true,connected=true,progression=new CharacterProgression()};
            var catalog=ProgressionCatalog.Original;
            float initial=PlayerRadiation.FullHealth(first);
            var stack=InventoryStacks.Add(first,SharedInventory.Create("item:stat_aj",2));
            InventoryStacks.Add(first,SharedInventory.Create("stat_aj",1));
            if(PlayerRadiation.FullHealth(first)!=initial+25 || !InventoryJournal.Debit(first,"part",stack.id,2))
                throw new InvalidOperationException("Повторная фигурка изменила здоровье.");
            first=first.Copy();
            var last=first.inventory.Single();
            var split=Remains.Persistence.ActorText.Pieces.Of(first);
            first=Remains.Persistence.ActorText.Read(split.Template,split.Cold,_=>true,null);
            if(PlayerRadiation.FullHealth(first)!=initial+25)
                throw new InvalidOperationException("Потерян бонус при восстановлении инвентаря из частей.");
            var world=new WorldState();world.actors.Add(first);world.actors.Add(second);
            var grant=new PendingGrant{recipient=second.id,transaction="give",item=last.Copy()};
            world.pendingGrants.Add(grant);
            if(PlayerRadiation.FullHealth(first)!=initial+25 || !InventoryJournal.Debit(first,"remove",last.id,1))
                throw new InvalidOperationException("Потерян бонус старого ID после загрузки.");
            var shared=new SharedInventory(world);
            shared.CommitGrant(grant);shared.CommitGrant(grant);
            if(PlayerRadiation.FullHealth(first)!=initial || PlayerRadiation.FullHealth(second)!=initial+25 ||
                second.inventory.Single().count!=1 || PlayerRadiation.FullHealth(second.Copy())!=initial+25)
                throw new InvalidOperationException("Бонус после передачи или повтора транзакции.");
            InventoryStacks.Add(first,SharedInventory.Create("item:kogit",1));
            InventoryStacks.Add(first,SharedInventory.Create("item:stat_tw",1));
            if(catalog.ActionLimit(first.progression)!=100 || LockSkillRules.SuccessChance(LockSkillRules.Electronic,1,0,first.progression)!=.55)
                throw new InvalidOperationException("Бонусы к ОД и шансу взлома.");
            float before=catalog.WeaponAttackMultiplier(first.progression,"spear");
            InventoryStacks.Add(first,SharedInventory.Create("item:strickle",1));
            if(!Mathf.Approximately(catalog.WeaponAttackMultiplier(first.progression,"spear"),before*1.1f))
                throw new InvalidOperationException("Не учитывается точильный брусок.");
        }

        // Probe only entries not already covered by the menu, on an isolated copy of the source.
        private static string ProbeClaim(InventorySource source,ItemStack item)
        {
            var world=new WorldState();
            var actor=new ActorState{id="audit-loot",level=source.level,player=true,connected=true,weaponInventoryVersion=1,
                x=source.Position.x,y=source.Position.y,progression=new CharacterProgression()};
            world.actors.Add(actor);
            if(source.Body!=null)
            {
                var body=StateJson.Copy(source.Body);
                body.down=true;body.health=0;
                world.actors.Add(body);
            }
            else world.containers.Add(StateJson.Copy((ContainerState)source.Part));
            var host=new SharedInventory(world,WeaponCatalog.Rules.Loot);
            if(!host.PrepareClaim("audit-loot",source.id,item.id,actor,out var reason))return "отказ хоста — "+reason;
            host.CommitGrant(world.pendingGrants.Single());
            var received=actor.inventory.Single();
            if(received.definition!=item.definition)throw new InvalidOperationException("Подмена ID при получении "+item.definition);
            return "хост передал предмет, действие "+WeaponCatalog.Rules.ItemActions.Action(received);
        }

        private static ILookup<string,string> FactorySample(HashSet<string> known,Dictionary<string,string> extra)
        {
            var world=new WorldState {seed=104,worldId="crafting-audit-104",mechanismVersion=1};
            const string level="factory:0";
            try
            {
                FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
                FactoryContentSources.Prepare(world,level);
                var room=FactoryContentSources.Require(world,level);
                if(!RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,level)) || world.containers.Count==0 || world.actors.Count==0)
                    throw new InvalidOperationException("Пустой завод при ревизии выдачи, seed 104.");
                var found=new List<(string id,string origin)>();
                void Record(IEnumerable<ItemStack> stacks,string origin,InventorySource source=null)
                {
                    foreach(var item in stacks)
                    {
                        found.Add((item.definition,item.requiredLootItem!=null || item.requiredLootPerk!=null?origin+"*":origin));
                        if(!known.Contains(item.definition) && !extra.ContainsKey(item.definition))
                            extra[item.definition]=source==null?"расчёт добычи существа":
                                (source.Body?.actorType??source.Definition)+" — "+ProbeClaim(source,item);
                    }
                }
                foreach(var box in world.containers) Record(box.items,"контейнер",box);
                var creatures=CreatureCatalog.Load().Creatures.ToLookup(c=>c.actorType);
                foreach(var actor in world.actors)
                {
                    var creature=creatures[actor.actorType].FirstOrDefault();
                    if(creature!=null && NpcCreatureBehaviours.DropsLootOnDeath(creature.family))
                        Record(creature.deathLoot.Read().Generate(world.worldId,CreatureDeathLoot.Receipt(actor)),"существо");
                    else if(InventorySource.FromBody(actor) is {} source) Record(actor.inventory,"NPC",source);
                }
                return found.ToLookup(f=>f.id,f=>f.origin,StringComparer.Ordinal);
            }
            finally {FactoryContentSources.Clear();}
        }

        private static void CheckKit(string id,string action,CraftingCatalog recipes)
        {
            var world=new WorldState();
            var actor=new ActorState{id="kit",level="factory:0",player=true,connected=true,progression=new CharacterProgression()};
            world.actors.Add(actor);
            var room=new RoomLayout{id=actor.level};
            var item=InventoryStacks.Add(actor,SharedInventory.Create(id,1));
            var station=CraftingStation.ForKit(id,actor.level);
            CraftingStation Resolve()=>CraftingStation.Resolve(world,actor,room,station.id);
            if(action!=StandardItemActions.OpenKit || Resolve()?.Accessible(actor,room)!=true || station.CanRepair!=(id=="item:mworkbench"))
                throw new InvalidOperationException("Ошибка доступа к походной станции "+id);
            var other=new ActorState{id="enemy",target=actor.id,level=actor.level};
            world.actors.Add(other);
            if(Resolve()!=null)throw new InvalidOperationException("Походная станция доступна в бою "+id);
            other.down=true;
            actor.inventoryReservations[item.id]=1;
            if(Resolve()!=null)throw new InvalidOperationException("Использован зарезервированный набор "+id);
            actor.inventoryReservations.Clear();
            var recipe=recipes.Recipes.First(r=>r.portableStation=="mworklab");
            InventoryStacks.Add(actor,SharedInventory.Create(recipe.scheme,1));
            if(recipe.Known(actor,station.kind)!=(station.kind=="mworklab"))
                throw new InvalidOperationException("Неверная категория походной станции "+id);
            actor.inventory.Remove(item);
            if(Resolve()!=null || station.Accessible(actor,room))throw new InvalidOperationException("Набор передан, но доступ сохранился "+id);
        }

        private static void CheckModule(string id,string action)
        {
            if(action!=StandardItemActions.InstallModule)throw new InvalidOperationException("Нет команды установки "+id);
            foreach(var definition in new[]{id,id.Substring(5)})
            {
                var world=new WorldState();
                var actor=new ActorState{id="module",player=true,connected=true};
                world.actors.Add(actor);
                var item=InventoryStacks.Add(actor,SharedInventory.Create(definition,2));
                bool Use(string key)=>ProgressionItemUse.TryCommit(world,actor,item,"skill-book:"+key,null);
                actor.inventoryReservations[item.id]=2;
                if(Use("reserved"))throw new InvalidOperationException("Установлен зарезервированный модуль "+definition);
                actor.inventoryReservations.Clear();
                if(!Use("first") || Use("first") || Use("second") || item.count!=1 ||
                   !StateJson.Copy(actor).progression.installedModules.SetEquals(new[]{id}))
                    throw new InvalidOperationException("Ошибка установки модуля "+definition);
            }
        }

        private static void CheckMeal(WorldState world,ActorState actor,string id,StimulantCatalog.Effect effect)
        {
            if(ProgressionItemUse.RequiresPeace(id)!=(effect.food || effect.Alcohol || id=="item:coffee"))
                throw new InvalidOperationException("Ограничение еды в бою "+id);
            double expected=effect.Alcohol?Math.Min(effect.seconds,StimulantCatalog.Original.AlcoholSeconds(id)+
                (actor.progression.stimulants?.effects.Find(e=>e.id==effect.id)?.seconds??0)):effect.seconds;
            if(id=="item:antidote") actor.poison=10;
            if(id=="item:potion_swim") actor.oxygenSpent=900;
            var item=InventoryStacks.Add(actor,ExportedContentCatalog.Load().CreateFormalItem(id,0,1));
            bool Use()=>ProgressionItemUse.TryCommit(world,actor,item,"skill-book:"+id,new System.Random(1));
            if(!Use() || Use() || actor.inventory.Count!=0) throw new InvalidOperationException("Расход "+id);
            var state=actor.progression.stimulants;
            state.Validate();
            var active=state.effects.Single(a=>a.id==effect.id);
            if(active.seconds!=expected || effect.food && active.foodItem!=id || state.dependence.Count!=0)
                throw new InvalidOperationException("Неверное состояние после приёма "+id);
            if(id=="item:beans" && !Mathf.Approximately(PlayerRadiation.FullHealth(actor),110))
                throw new InvalidOperationException("Не изменился предел здоровья от еды.");
            if(id=="item:potion_swim" && (PlayerBreathing.Step(actor,WaterDepth.Swimming,60)>0 || actor.oxygenSpent!=0))
                throw new InvalidOperationException("Зелье ныряльщика не восстановило воздух.");
        }

        private static void CheckDose(string id,Restorative dose,string action)
        {
            var world=new WorldState();
            var actor=new ActorState{id="dose",player=true,connected=true,health=100,mana=ActorState.MaxMana,progression=new CharacterProgression()};
            world.actors.Add(actor);
            var item=InventoryStacks.Add(actor,ExportedContentCatalog.Load().CreateFormalItem(id,0,2));
            const string tx="skill-book:restorative";
            bool Use()=>ProgressionItemUse.TryCommit(world,actor,item,tx,null);
            if(action!=StandardItemActions.Consume || Restorative.Find(id.Substring(5))!=dose || Use() || item.count!=2)
                throw new InvalidOperationException("Неверная применимость при полном запасе "+id);
            actor.health=20;actor.mana=0;actor.organs=new OrganHealth{head=100,blood=100};
            if(dose.poison>0) actor.poison=dose.poison;
            float before=dose.radiation>0?60:0;
            actor.radiation=before;
            actor.inventoryReservations[item.id]=2;
            if(Use() || actor.health!=20 || actor.mana!=0) throw new InvalidOperationException("Нарушен резерв "+id);
            actor.inventoryReservations.Clear();
            if(!Use() || Use() || item.count!=1) throw new InvalidOperationException("Ошибка списания "+id);
            var copy=StateJson.Copy(world);
            var saved=copy.actors.Single();
            float scale=ProgressionCatalog.Original.MedicineFactor(new CharacterProgression());
            if(saved.lifecycleSequence!=1 || saved.inventory.Single().count!=1 ||
               !Mathf.Approximately(saved.health,Math.Min(100,20+dose.instant*scale)) || saved.poison!=Math.Max(0,-dose.poison) ||
               !Mathf.Approximately(saved.pendingSelfHealing,dose.gradual*scale) ||
               !Mathf.Approximately(saved.radiation,Math.Max(0,before-dose.radiation*scale)) ||
               saved.mana!=0 ||
               id=="item:pot1" && (saved.organs.head!=115 || saved.organs.blood!=115) ||
               ProgressionItemUse.TryCommit(copy,saved,saved.inventory.Single(),tx,null))
                throw new InvalidOperationException("Ошибка восстановления или повторного применения "+id);
        }
    }
}
