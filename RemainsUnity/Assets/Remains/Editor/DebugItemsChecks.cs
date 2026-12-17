using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Networking;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine.Localization.Tables;
using UnityEngine;

namespace Remains.Editor
{
    // The hidden item menu: the list holds each kind once, a weapon comes loaded, a stack as asked, an unlisted item is
    // refused; the word opens only spelled in order; the prefab's references hold; a new character's kit has no outfits.
    public static class DebugItemsChecks
    {
        public static void CheckProgressionBatch()
        {
            try
            {
                WeaponCatalog.Load();
                CosmeticCatalog.Load();
                CheckProgression();
                var original=LocalizationEditorSettings.GetStringTableCollection(GameLocalization.OriginalTable);
                var items=LocalizationEditorSettings.GetStringTableCollection(GameLocalization.ItemsTable);
                foreach(StringTable table in items.StringTables)
                {
                    var source=(StringTable)original.GetTable(table.LocaleIdentifier);
                    var info=source.GetEntry("item:sphera[0]/info[0]")?.LocalizedValue;
                    Require(!string.IsNullOrWhiteSpace(info) && table.GetEntry("item:sphera/description")?.LocalizedValue==info &&
                        table.GetEntry("sphera/description")?.LocalizedValue==info,"описание шара памяти "+table.LocaleIdentifier);
                    foreach(var key in new[]{"info:skillPoint[0]/n[0]","pip:skillpoint[0]/n[0]","pip:perkpoint[0]/n[0]"})
                        Require(!string.IsNullOrWhiteSpace(source.GetEntry(key)?.LocalizedValue),key+" "+table.LocaleIdentifier);
                }
                LocalizationOwnAuthoring.ValidateCoverage();
                Debug.Log("Memory sphere and debug points PASS");
                EditorApplication.Exit(0);
            }
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }

        private static void CheckProgression()
        {
            var world=new WorldState();
            var actor=new ActorState {id="reader",player=true,connected=true};
            world.actors.Add(actor);
            var sphere=DebugItems.Grant(actor,"item:sphera",2);
            Require(sphere!=null && new StandardItemActions().Action(sphere)==StandardItemActions.ReadSkillBook,"действие шара");
            bool Use()=>ProgressionItemUse.TryCommit(world,actor,sphere,"skill-book:sphere",null);
            actor.inventoryReservations[sphere.id]=2;
            Require(!Use() && sphere.count==2,"расход зарезервированного шара");
            actor.inventoryReservations.Clear();
            Require(Use() && !Use() && sphere.count==1 && actor.progression.skillPoints==1 &&
                actor.progression.perkPoints==0 && actor.inventory.Count==1,"один шар даёт одно очко навыков без возврата книги");
            Require(!DebugItems.TryGrantPoints(actor,DebugItems.PerkPoints,-1) &&
                !DebugItems.TryGrantPoints(actor,"item:sphera",1),"недопустимая выдача");
            var catalog=ProgressionCatalog.Original;
            Require(DebugItems.TryGrantPoints(actor,DebugItems.SkillPoints,DebugItems.ShiftCount) &&
                DebugItems.TryGrantPoints(actor,DebugItems.PerkPoints,1) && DebugItems.TryGrantPoints(actor,DebugItems.PerkPoints,1) &&
                DebugItems.TryGrantPoints(actor,DebugItems.PerkPoints,1) &&
                !catalog.BuyPerk(actor.progression,ProgressionCatalog.PerfectMemory) &&
                catalog.BuyPerk(actor.progression,ProgressionCatalog.VagueMemory) &&
                catalog.BuyPerk(actor.progression,ProgressionCatalog.GoodMemory) &&
                catalog.BuyPerk(actor.progression,ProgressionCatalog.PerfectMemory),"покупка трёх ступеней памяти");
            var restored=Remains.Serialization.StateJson.Copy(actor.progression);
            Require(ProgressionCatalog.MemoryTier(restored)==3 && restored.perkPoints==0 && restored.skillPoints==11,
                "сохранение памяти и независимые остатки очков");
        }

        public static void Run()
        {
            WeaponCatalog.Load();CosmeticCatalog.Load();
            CheckProgression();
            var items=DebugItems.Build();
            Require(items.Select(i=>i.id).Distinct().Count()==items.Count,"в списке нет повторов");
            foreach(string category in DebugItems.Categories.Where(c=>c!=DebugItems.Other))
                Require(items.Exists(i=>i.category==category),"пустая категория "+category);
            Require(items.Exists(i=>i.id=="item:molotov" && i.category==DebugItems.Grenades) && items.Exists(i=>i.id=="grenade" && i.category==DebugItems.Grenades) &&
                !items.Exists(i=>i.id=="weapon:molotov:grade:0"),"метательное — одним предметом, как в добыче");
            Require(!items.Exists(i=>i.id=="punch" || i.id=="kick"),"удар телом — не предмет");
            Require(items.Exists(i=>i.id=="item:mine" && i.category==DebugItems.Other) &&
                !items.Exists(i=>i.id=="weapon:mine:grade:0"),"дублирование вариантов инвентарного предмета");
            Require(items.Exists(i=>i.id=="item:s_chitin" && i.category==DebugItems.Other) &&
                items.Exists(i=>i.id=="item:s_owl" && i.category==DebugItems.Formal) &&
                items.Exists(i=>i.id=="item:chitin_comp" && i.category==DebugItems.Other),"схемы и материалы");

            var actor=new ActorState {id="p",player=true,connected=true,weaponInventoryVersion=1};
            var weapon=items.First(i=>i.category==DebugItems.Weapons && WeaponCatalog.Get(i.id).magazineSize>0);
            var given=DebugItems.Grant(actor,weapon.id,10);
            Require(given!=null && given.count==1 && given.weaponState.rounds==WeaponCatalog.Get(weapon.id).magazineSize,"оружие — одно, с полным магазином");
            Require(WeaponInventory.IsEquippable(given),"выданное оружие можно взять");
            DebugItems.Grant(actor,"item:hgren",3);DebugItems.Grant(actor,"item:hgren",2);
            Require(InventoryJournal.Count(actor,"item:hgren")==5 && WeaponCatalog.IsGrenade("item:hgren"),"гранаты складываются в стопку");
            Require(DebugItems.Grant(actor,"нет-такого",1)==null && DebugItems.Grant(actor,"item:hgren",DebugItems.MaxCount+1)==null,"чужой предмет и лишнее количество отклоняются");

            var word=new SecretWord("DEBUG");
            Require("DEBU".Select(word.Feed).ToArray().All(done=>!done) && word.Feed('G'),"слово целиком срабатывает");
            Require("DEBXG".Select(word.Feed).ToArray().All(done=>!done),"ошибка сбрасывает слово");word.Reset();
            Require("DDEBU".Select(word.Feed).ToArray().All(done=>!done) && word.Feed('G'),"повторная первая буква считается началом");

            var prefab=GameAssets.Load<DebugItemsView>("Presentation/DebugItems");
            Require(prefab!=null,"нет префаба");prefab.Validate();
            var fresh=new ActorState {character="c"};PlayerStarterInventory.Give(fresh);
            Require(!fresh.inventory.Exists(i=>CosmeticCatalog.Current.TryGet(i.definition,out _)),"новому персонажу не выдаётся одежда");
            Debug.Log($"Меню выдачи: PASS — {items.Count} предметов, оружие заряжено, стопки, отказ, секретное слово, префаб, стартовый набор {fresh.inventory.Count} стопок.");
        }
        private static void Require(bool value,string message) {if(!value) throw new InvalidOperationException("Меню выдачи: "+message);}
    }
}
