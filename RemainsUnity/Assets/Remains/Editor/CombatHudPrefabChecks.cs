using System;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;
namespace Remains.Editor
{
    public static class CombatHudPrefabChecks
    {
        public static void RunBatch() {WeaponCatalog.Load();Run();}

        public static void Run()
        {
            var root=new GameObject("Проверка HUD",typeof(RectTransform));
            try
            {
                string selected=null;int calls=0;
                var hud=new CombatHud(root.transform,id=>{selected=id;calls++;},null,slot=>{selected=slot;calls++;});
                var view=root.GetComponentInChildren<CombatHudView>();
                var normal=view.Health.sprite;
                CheckBoss(hud,view);
                CheckGrenadeSelection(hud,view);
                CheckHealing(hud,view);
                var actor=new ActorState {id="hud-check",character="Проверка",weapon="pistol",health=19,mana=36};WeaponAmmunition.Initialize(actor,true);
                hud.Refresh(actor,true);
                Require(!view.PendingHealing.enabled,"Виден прогноз без лечения");
                actor.player=true;actor.pendingSelfHealing=21;hud.Refresh(actor,true);
                Require(view.PendingHealing.enabled && Mathf.Approximately(view.PendingHealing.rectTransform.anchorMax.x,.4f) &&
                    Mathf.Approximately(view.Health.fillAmount,.19f),"Прогноз лечения не равен 19+21 или заменил текущие HP");
                actor.radiation=70;hud.Refresh(actor,true);
                Require(Mathf.Approximately(view.PendingHealing.fillAmount,.3f),"Прогноз превысил радиационный предел");
                actor.down=true;hud.Refresh(actor,true);
                Require(!view.PendingHealing.enabled,"Прогноз остался при нокдауне");
                actor.down=false;actor.radiation=0;actor.pendingSelfHealing=0;hud.Refresh(actor,true);
                Require(!view.PendingHealing.enabled,"Прогноз остался после лечения");
                float manaHeight=view.ManaText.rectTransform.rect.height;
                actor.player=true;actor.stamina=.49f;hud.Refresh(actor,true);
                Require(view.ManaText.text.Contains("\nЗапас сил 49%") &&
                    view.ManaText.rectTransform.rect.height>=2*manaHeight,"HUD не вместил отдельную строку запаса сил");
                actor.stamina=-.02f;actor.staminaExhausted=true;hud.Refresh(actor,true);
                Require(view.ManaText.text.Contains("<color=#ffc28c>Запас сил 0%</color>"),
                    "HUD показал отрицательный запас сил или пропустил блокировку бега");
                actor.stamina=.5f;actor.staminaExhausted=false;hud.Refresh(actor,true);
                Require(!view.ManaText.text.Contains("\n") && Mathf.Approximately(view.ManaText.rectTransform.rect.height,manaHeight),
                    "Строка не скрылась при восстановлении запаса сил");
                Require(view.Grenades.text=="G · Гранаты: 0","Пустой запас гранат не показан");
                actor.inventory.Add(SharedInventory.Create("grenade",3));hud.Refresh(actor,true);
                Require(view.Grenades.text=="G · Гранаты: 3","HUD не прочитал запас гранат из инвентаря");
                InventoryJournal.Consume(actor,"grenade",1);hud.Refresh(actor,true);
                Require(view.Grenades.text=="G · Гранаты: 2","Подтверждённый расход не обновил HUD");
                actor.inventoryReservations[actor.inventory.Find(item=>item.definition=="grenade").id]=1;hud.Refresh(actor,true);
                Require(view.Grenades.text=="G · Гранаты: 1","Зарезервированная граната ошибочно показана доступной");
                actor.inventoryReservations.Clear();
                Require(Mathf.Approximately(view.Health.fillAmount,.19f) && Mathf.Approximately(view.Mana.fillAmount,.36f),"Неверное заполнение шкал");
                Require(Mathf.Approximately(view.Health.rectTransform.rect.width/((RectTransform)view.Health.transform.parent).rect.width,.19f) &&
                    Mathf.Approximately(view.Mana.rectTransform.rect.width/((RectTransform)view.Mana.transform.parent).rect.width,.36f),
                    "Фактическая длина шкал не соответствует здоровью/мане");
                Require(view.Health.sprite!=normal,"Не включилось предупреждение здоровья");
                for(int i=0;i<view.WeaponIds.Length;i++)
                {view.Weapons[i].onClick.Invoke();Require(selected==view.WeaponIds[i] && calls==i+1,"Кнопка выбирает неверное оружие или дублирует действие");}
                actor.health=20;hud.Refresh(actor,true);Require(view.Health.sprite==normal,"Лечение не вернуло обычную шкалу");
                actor.health=.4f;hud.Refresh(actor,true);
                Require(view.HealthText.text=="1/100" && Mathf.Approximately(view.Health.fillAmount,.004f) &&
                    actor.health==.4f && !actor.down,"Положительное дробное здоровье показано нулём либо округлено в симуляции");
                actor.health=19.1f;hud.Refresh(actor,true);
                Require(view.HealthText.text=="20/100" && view.Health.sprite!=normal,
                    "Округлённая подпись отключила предупреждение при фактическом здоровье ниже 20%");
                actor.health=0;hud.Refresh(actor,true);
                Require(view.HealthText.text=="0/100" && view.Health.fillAmount==0,"Нулевое здоровье показано положительным");
                var frame=view.Health.transform.parent.Find("Рамка здоровья") as RectTransform;
                Require(frame!=null && frame.rect.width>=((RectTransform)view.Health.transform.parent).rect.width && view.Health.rectTransform.rect.width==0,
                    "Рамка максимального здоровья исчезла или сжалась вместе с пустой заливкой");
                actor.down=true;hud.Refresh(actor,true);
                foreach(var button in view.Weapons) Require(!button.interactable,"Оружие доступно без сознания");
                actor.down=false;actor.weaponInventoryVersion=1;actor.weapon=null;
                var ammo=InventoryStacks.Add(actor,SharedInventory.Create("p10",20));
                foreach(var key in ItemShortcuts.Keys) Require(ItemShortcuts.Assign(actor,key,ammo.id,out _),"Нельзя назначить предмет на "+key);
                hud.Refresh(actor,true);int before=calls;
                for(int i=0;i<view.Weapons.Length;i++)
                {
                    Require(view.Weapons[i].interactable,"Нет доступного предмета на ["+ItemShortcuts.Keys[i]+"]");
                    view.Weapons[i].onClick.Invoke();Require(selected==ItemShortcuts.Keys[i] && calls==before+i+1,"HUD подменяет или дублирует универсальное действие");
                }
                hud.Refresh(actor,false);Require(!view.Vitals.activeSelf && !view.Loadout.activeSelf,"HUD не скрылся");
                Require(GameAssets.Load<CombatHudView>("Presentation/CombatHud").Health.fillAmount==1,"Обновление изменило исходный префаб");
                Debug.Log("Префаб HUD: PASS — показатели, предупреждение/лечение, кнопки, бессознательное состояние, видимость.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }
        private static void CheckBoss(CombatHud hud,CombatHudView view)
        {
            var meter=new CampaignBossMeter();
            var index=new ActorFrameIndex();
            var viewer=new ActorState{id="pilot",player=true,connected=true,level="thunder"};
            var ship=new ActorState{id=CampaignFinal.ShipId,actorType="thunderhead",health=50000,level=viewer.level};
            var room=new RoomLayout{openSky=true};
            var world=new WorldState {actors={ship}};
            index.Reconcile(world);
            meter.Observe(ship);
            float Fraction()=>meter.Fraction(index,viewer,room);
            Require(Fraction()==.25f,"Здоровье корабля");
            hud.Refresh(viewer,true,bossFraction:Fraction());
            Require(view.BossFrame.enabled && view.BossFill.enabled && view.BossFill.rectTransform.localScale.x==.25f,
                "Заполнение шкалы корабля");
            room.openSky=false;
            Require(Fraction()==0,"Видимость за пределами воздушной арены");
            room.openSky=true;
            var next=ship.Copy();
            next.health=0;next.down=true;world.actors[0]=next;
            index.Reconcile(world);
            Require(Fraction()==0,"Уничтоженный корабль");
            hud.Refresh(viewer,true,bossFraction:Fraction());
            Require(!view.BossFrame.enabled && !view.BossFill.enabled,"Рамка уничтоженного корабля");
            var chief=new ActorState{id=CampaignKeys.Chief,actorType=ChiefCombat.Flamer,level="nio:back:1",
                health=1200,factoryEnemy=new FactoryEnemyScaleState{maxHealth=2400}};
            room.templateBounds=_=>new Rect(-2,-2,4,4);
            world.actors.Add(chief);
            meter.Observe(chief);index.Reconcile(world);
            Require(Fraction()==0,"Чужой уровень");
            viewer.level=chief.level;
            Require(Fraction()==.5f,"Здоровье главаря с учётом уровня");
            chief.x=6;
            Require(Fraction()==0,"Соседняя комната");
            Debug.Log("Boss meter PASS, Тандерхед, смена снимка, главарь и границы арены.");
        }
        private static void CheckHealing(CombatHud hud,CombatHudView view)
        {
            var actor=new ActorState {id="healing",health=10,player=true,connected=true,weaponInventoryVersion=1};
            actor.inventory.Add(SharedInventory.Create("heal",2));
            Require(HealingRules.Apply(actor,actor,true) && HealingRules.Apply(actor,actor,true),"Две аптечки не применились");
            hud.Refresh(actor,true);
            Require(view.PendingHealing.enabled && Mathf.Approximately(view.Health.fillAmount,.38f) &&
                Mathf.Approximately(view.PendingHealing.fillAmount,.8f),"Прогноз не суммирует обе аптечки");
            HealingRules.AdvanceSelfHealing(actor,.1f);
            hud.Refresh(actor,true);
            Require(view.Health.fillAmount>.38f && Mathf.Approximately(view.PendingHealing.fillAmount,.8f),
                "Прогноз изменился при переходе запаса лечения в здоровье");
            var other=new ActorState {id="other",health=30.5f,radiation=69.5f,player=true,connected=true,weaponInventoryVersion=1};
            hud.Refresh(other,true);
            Require(!view.PendingHealing.enabled && view.HealthText.text.StartsWith("31/31") &&
                Mathf.Approximately(view.Health.fillAmount,.305f),"Дробный предел или прогноз другого игрока: "+view.HealthText.text);
            other.health=.25f;other.radiation=99.75f;hud.Refresh(other,true);
            Require(view.HealthText.text.StartsWith("1/1"),"Положительный предел показан нулём: "+view.HealthText.text);
            actor=Remains.Serialization.StateJson.Copy(actor);
            hud.Refresh(actor,true);
            Require(view.PendingHealing.enabled && Mathf.Approximately(view.PendingHealing.fillAmount,.8f),
                "После загрузки потерян прогноз остатка");
            HealingRules.AdvanceSelfHealing(actor,1000);
            hud.Refresh(actor,true);
            Require(!view.PendingHealing.enabled && Mathf.Approximately(view.Health.fillAmount,.8f),"Лечение не дошло до прогноза");
        }

        private static void CheckGrenadeSelection(CombatHud hud,CombatHudView view)
        {
            var empty=view.GrenadeIcon.sprite;
            var actor=new ActorState {id="hud-selection",character="Проверка",player=true,connected=true,weaponInventoryVersion=1};
            var first=InventoryStacks.Add(actor,SharedInventory.Create("grenade",2));
            var other=InventoryStacks.Add(actor,SharedInventory.Create("item:plagr",1));
            var artwork=new InventoryArtwork();
            void Verify(ItemStack expected,int total)
            {
                hud.Refresh(actor,true);
                Require(GrenadeItems.Next(actor)==expected && view.GrenadeIcon.enabled &&
                    view.GrenadeIcon.sprite==(expected==null?empty:artwork.Require(expected.definition)) &&
                    view.Grenades.text.EndsWith(": "+total,StringComparison.Ordinal),"Неверный значок или остаток G: "+expected?.definition);
            }
            Verify(first,3);
            var original=view.GrenadeIcon.sprite;
            Require(WeaponInventory.Select(actor,other.id,out var reason),reason);
            Verify(other,3);
            Require(view.GrenadeIcon.sprite!=original,"При смене типа G значок остался прежним.");
            actor.inventoryReservations[other.id]=1;Verify(first,2);
            actor.inventoryReservations[first.id]=2;Verify(null,0);
            actor.inventoryReservations.Clear();Verify(other,3);
        }

        public static void RenderAndCheck() {WeaponCatalog.Load();Run();CombatHudRender.Render();HealthWarningRender.Render();}
        private static void Require(bool value,string message) {if(!value) throw new InvalidOperationException(message);}
    }
}
