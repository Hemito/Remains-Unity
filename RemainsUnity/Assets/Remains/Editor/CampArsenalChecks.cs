using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Presentation;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampArsenalChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Торговля оружием и магией. "+detail);
        }

        public static void Run()
        {
            DemolitionTradeChecks.Run();
            ItemTextChecks.Run();
            NpcPerceptionChecks.CheckStandingSneak();
            HornMagicChecks.Run();
            CheckSpellIcons();
            CheckPistolTrial();
            Debug.Log("CampArsenalChecks PASS");
        }

        static void CheckSpellIcons()
        {
            var art=new InventoryArtwork();
            var slot=new GameObject("Проверка значков магии",typeof(RectTransform)).AddComponent<UnityEngine.UI.Image>();
            try
            {
                int count=0;
                foreach(var asset in GameAssets.Load<WeaponAssetCatalog>("Content/WeaponCatalog").AllAssets())
                {
                    if(asset.SpellIconSource==null)continue;
                    var first=asset.SpellIconSource.LoadFrameNow(0);
                    var uv=FirearmAuthoring.SpellIconUv(first);
                    Check(uv.min==asset.SpellIconUv.min && uv.max==asset.SpellIconUv.max,"Границы первого кадра "+asset.Id);
                    art.Set(slot,asset.Id);
                    var frame=slot.sprite.rect;
                    var min=Rect.NormalizedToPoint(first.rect,uv.min);
                    var max=Rect.NormalizedToPoint(first.rect,uv.max);
                    Check(slot.sprite.texture==first.texture && art.Require(asset.Id)==first &&
                        frame.xMin<=min.x && frame.yMin<=min.y && frame.xMax>=max.x && frame.yMax>=max.y &&
                        frame.width<=max.x-min.x+4 && frame.height<=max.y-min.y+4,"Размер значка "+asset.Id);
                    count++;
                }
                Check(count==16,"Количество значков заклинаний "+count);
            }
            finally {UnityEngine.Object.DestroyImmediate(slot.gameObject);}
        }

        static void CheckPistolTrial()
        {
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            var trials=RoomTrialCatalog.Load();
            var land=trials.Require("slavers").land;
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            try
            {
                for(int stage=0;stage<12;stage++)
                {
                    var parent=WorldFactories.StageLevel(land,stage);
                    var layout=FactoryLayoutReader.Read(FactoryPreparation.CreateRegion(world,parent).layout,land);
                    trials.Prepare(layout);
                    foreach(var gate in layout.Cells.Where(c=>c.TrialId=="slavers"))
                    {
                        var level=RoomTrialCatalog.Level(parent,gate);
                        LevelTimeMigration.Prepare(world,new[]{level});
                        FactoryContentSources.Prepare(world,level);
                        var room=FactoryContentSources.Require(world,level);
                        RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,level));
                        RubanokChecks.Run(world,level,room.GetComponent<FactoryLevelRoot>().Prepared.Physics);
                        return;
                    }
                }
                throw new InvalidOperationException("Не найдено испытание slavers на зерне 104.");
            }
            finally{FactoryContentSources.Clear();}
        }

        internal static void Verify(WorldState world,RoomLayout room,ActorState player)
        {
            var guns=room.stations.Single(p=>p.kind==CampDialogue.Gunsmith);
            var magic=room.stations.Single(p=>p.kind==CampDialogue.Mage);
            var bench=room.stations.First(p=>p.kind=="work");
            player.weaponInventoryVersion=1;
            world.actors.Add(player);
            HubTrade.Quote[] Goods(CraftingStation shop)=>HubTrade.Offers(player,TradePage.Buy,world,shop).ToArray();
            const string gun="weapon:p10s:grade:0",ammo="item:p10_1",spell="weapon:mbul:grade:0";
            Check(Goods(guns).Length==31 && Goods(guns).Single(q=>q.id==gun) is {stock:1,weaponCondition:>=.6 and <=.85} &&
                Goods(magic).Length==7 && Goods(magic).Single(q=>q.id=="weapon:telebul:grade:0") is {stock:1,caps:100} && Goods(magic).Single(q=>q.id==spell) is {stock:1,caps:200},
                "Начальный ассортимент "+Goods(guns).Length+" / "+Goods(magic).Length);
            player.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(39);
            player.progression.skills["barter"]=20;
            player.progression.skills["science"]=20;
            InventoryStacks.Add(player,SharedInventory.Create("item:money",150000));
            var arms=Goods(guns);
            var spells=Goods(magic);
            Check(arms.Length==82 && arms.Count(q=>q.weaponCondition.HasValue)==45 &&
                arms.Single(q=>q.id==ammo).stock==83 && spells.Length==48 &&
                spells.Count(q=>q.weaponCondition.HasValue)==15 &&
                spells.Single(q=>q.id=="item:tal_ether").caps==100000,
                "Полный ассортимент "+arms.Length+" / "+spells.Length);
            var all=arms.Concat(spells).ToArray();
            var names=ItemTextCatalog.Load();
            var art=new InventoryArtwork();
            var missing=all.Where(q=>!names.Contains(q.id) || !art.TryGet(q.id,out var icon) || icon==null);
            Check(!missing.Any(),"Нет имён или значков "+string.Join(",",missing.Select(q=>q.id)));
            var unused=arms.Where(q=>!q.weaponCondition.HasValue && q.id!="armor.amul_sniper" && !WeaponCatalog.UsesAmmo(q.id));
            Check(!unused.Any(),"Не подходят патроны "+string.Join(",",unused.Select(q=>q.id)));
            Check(!Goods(bench).Any(q=>all.Any(item=>item.id==q.id)) &&
                HubTrade.Offers(player,TradePage.Buy).Any(q=>q.id=="item:potion_fly"),"Торговля у верстака");
            world.campaign.objectives["storyMane"]=new(){1};
            string[] Jobs(CraftingStation seller)=>HubTrade.Offers(player,TradePage.Orders,world,seller)
                .Select(q=>q.id==LostPistol.Pistol?LostPistol.Id:q.quest).ToArray();
            var gunJobs=Jobs(guns);
            var magicJobs=Jobs(magic);
            Check(gunJobs.ToHashSet().SetEquals(new[]{"killBloats","killLucerne","collectFcrystal","collectBlaster",LostPistol.Id}) &&
                magicJobs.ToHashSet().SetEquals(new[]{"collectBooks","collectGems","collectDust"}) &&
                !Jobs(bench).Intersect(gunJobs.Concat(magicJobs)).Any(),"Поручения "+string.Join(",",gunJobs.Concat(magicJobs)));
            var schemes=spells.Where(q=>q.id.StartsWith("item:s_",StringComparison.Ordinal)).ToArray();
            Check(schemes.Length==11 && schemes.All(q=>CraftingCatalog.Load().Find(q.id)!=null),"Схемы зельеварения");
            var replica=new WorldReplicaCheck(world);
            void Buy(CraftingStation seller,string item)
            {
                player.Position=new Vector2(seller.x,seller.y);
                var offer=Goods(seller).Single(q=>q.id==item);
                long before=HubTrade.Caps(player);
                Check(HubTrade.TryCommit(world,player,seller,room,offer.key,"buy-"+item) &&
                    !HubTrade.TryCommit(world,player,seller,room,offer.key,"stale-"+item) &&
                    HubTrade.Caps(player)==before-offer.caps,"Оплата "+item);
                replica.SendProgression(player,"Покупка "+item);
            }
            foreach(string id in new[]{gun,ammo,"armor.amul_sniper"})Buy(guns,id);
            foreach(string id in new[]{spell,"weapon:udar:grade:0","weapon:blades:grade:0","weapon:blades:grade:1",
                "weapon:fireball:grade:0","weapon:fireball:grade:1","armor.amul_spark","armor.amul_mage","item:tal_star","item:mworklab"})Buy(magic,id);
            world=replica.Restore();
            player=world.Find(player.id);
            string Instance(string id)=>player.inventory.Single(i=>i.definition==id).id;
            Check(!Goods(guns).Any(q=>q.id==gun) && !Goods(magic).Any(q=>q.id==spell || q.id=="weapon:udar:grade:0") &&
                WeaponInventory.Select(player,Instance("weapon:udar:grade:0"),out _) &&
                Goods(magic).Any(q=>q.id=="weapon:mbul:grade:1") &&
                Goods(guns).Single(q=>q.id==ammo) is {stock:82,held:1},"Восстановление личных покупок");
            Check(WeaponInventory.Select(player,Instance(gun),out _) &&
                AmmoVariants.Select(player,player.inventory.Single(i=>i.definition==ammo)) &&
                WeaponAmmunition.CompleteReload(player,WeaponCatalog.Get(gun)) &&
                WeaponAmmunition.Magazine(player,gun) is {rounds:1,SelectedVariant:ammo},"Зарядка пистолета");
            var rules=ProgressionCatalog.Original;
            float bullet=rules.ActorWeaponMultiplier(player,gun),magicPower=rules.ActorWeaponMultiplier(player,spell);
            void Equip(string item)=>Check(CosmeticEquipment.TryEquip(player,Instance(item),true,out _),"Амулет "+item);
            Equip("armor.amul_sniper");
            Check(Mathf.Approximately(rules.ActorWeaponMultiplier(player,gun),bullet*1.16f) &&
                Mathf.Approximately(rules.ActorWeaponMultiplier(player,spell),magicPower),"Амулет снайпера");
            Check(Mathf.Approximately(EquippedArmorProtection.Visibility(player),.8f),"Заметность с амулетом снайпера");
            Equip("armor.amul_spark");
            Check(Mathf.Approximately(EquippedArmorProtection.AmuletMultiplier(player,DamageTypes.Electric),.7f),"Амулет молний");
            Equip("armor.amul_mage");
            foreach(int type in new[]{3,5,6,9,11})
                Check(Mathf.Approximately(EquippedArmorProtection.AmuletMultiplier(player,DamageTypes.FromOriginal(type)),.85f),
                    "Амулет чародея "+type);
            player.mana=100;
            Check(WeaponInventory.Select(player,Instance(spell),out _) &&
                WeaponAmmunition.SpendHostShot(player,WeaponCatalog.Get(spell),out _) &&
                player.mana==95 && ManaHealth.Current(player.progression)==398,"Расход двух запасов при атаке с рога");
            Debug.Log("CampArsenal PASS 82 и 48 позиций, восемь поручений, восстановление, патрон, магия и три амулета.");
        }
    }
}
