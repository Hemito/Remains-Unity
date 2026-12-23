using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;
using UnityEngine.UI;
namespace Remains.Presentation
{
    public sealed class CombatHud
    {
        private readonly GameObject vitals,loadout;
        private readonly Text name,healthText,manaText,grenades;
        private readonly float manaLineHeight;
        private readonly SelectedItemHudPresentation selectedItem;
        public void RefreshLanguage()=>selectedItem.RefreshLanguage();
        private readonly RawImage bossFrame,bossFill;
        private readonly Image grenadeIcon;
        private readonly Sprite emptyGrenadeIcon;
        private readonly Image health,pendingHealing,mana;
        private readonly HealthBarWarning healthWarning;
        private readonly Button[] weapons;
        private readonly Text[] shortcutLabels;
        private KeyboardBindings keys=KeyboardBindings.Defaults;
        private readonly string[] ids;
        private readonly HashSet<string> missing=new();
        private readonly StatusEffects statusEffects=new();
        private ActorState displayedActor;
        private readonly InventoryArtwork artwork=new();
        private readonly Image[] shortcutIcons;
        // Explicit presentation bounds; consumers must not reserve the stretched
        // CombatHud root or search the scene for its visible children every frame.
        public IReadOnlyList<RectTransform> LayoutReservations {get;}
        public CombatHud(Transform parent,Action<string> equip,Action<string> equipItem=null,Action<string> activateShortcut=null)
        {
            var prefab=GameAssets.Load<CombatHudView>("Presentation/CombatHud");
            if(prefab==null) throw new InvalidOperationException("Нет префаба HUD Presentation/CombatHud.");
            prefab.Validate();var view=UnityEngine.Object.Instantiate(prefab,parent,false);
            vitals=view.Vitals;loadout=view.Loadout;name=view.CharacterName;healthText=view.HealthText;manaText=view.ManaText;
            manaLineHeight=manaText.rectTransform.rect.height;
            selectedItem=new SelectedItemHudPresentation(view.SelectedItem,artwork,ItemTextCatalog.Load());
            health=view.Health;pendingHealing=view.PendingHealing;mana=view.Mana;weapons=view.Weapons;ids=view.WeaponIds;
            if(health.type!=Image.Type.Simple || mana.type!=Image.Type.Simple ||
                health.rectTransform.anchorMin!=Vector2.zero || mana.rectTransform.anchorMin!=Vector2.zero ||
                health.rectTransform.sizeDelta!=Vector2.zero || mana.rectTransform.sizeDelta!=Vector2.zero)
                throw new InvalidOperationException("HUD: шкалы здоровья/маны должны иметь сохранённую растягиваемую заливку без обрезки градиента; проверьте CombatHud.prefab.");
            grenades=view.Grenades;grenadeIcon=view.GrenadeIcon;emptyGrenadeIcon=grenadeIcon.sprite;grenadeIcon.preserveAspect=true;
            LayoutReservations=Array.AsReadOnly(new[] {(RectTransform)vitals.transform,(RectTransform)loadout.transform,
                name.rectTransform,healthText.rectTransform,manaText.rectTransform});
            bossFrame=view.BossFrame;bossFill=view.BossFill;
            healthWarning=new HealthBarWarning(health.sprite,view.HealthWarningFrames);
            shortcutIcons=new Image[weapons.Length];
            shortcutLabels=new Text[weapons.Length];
            for(int i=0;i<weapons.Length;i++)
            {
                string id=i<ids.Length?ids[i]:null,slot=ItemShortcuts.Keys[i];
                shortcutIcons[i]=view.WeaponIcons[i];
                shortcutLabels[i]=weapons[i].GetComponentInChildren<Text>(true);
                weapons[i].onClick.AddListener(()=>
                {
                    if(displayedActor==null || displayedActor.weaponInventoryVersion!=0 && displayedActor.weaponInventoryVersion!=1) return;
                    if(displayedActor.weaponInventoryVersion==0) {if(id!=null) equip(id);return;}
                    var item=ItemShortcuts.Get(displayedActor,slot);
                    if(item==null) return;
                    if(activateShortcut!=null) {activateShortcut(slot);return;}
                    if(!WeaponInventory.IsEquippable(item))
                    {Debug.LogWarning($"HUD: не подключено действие предмета, slot={slot}, item={item.id}, definition={item.definition}.");return;}
                    if(equipItem==null) throw new InvalidOperationException("Не подключён быстрый выбор экземпляра оружия.");
                    equipItem(item.id);
                });
            }
        }
        public void SetBindings(KeyboardBindings value)
        {
            keys=value;selectedItem.SetBindings(value);
            for(int i=0;i<shortcutLabels.Length;i++)
                if(shortcutLabels[i]!=null) ShortcutIconBindings.SetKey(shortcutLabels[i],keys.KeyFor(KeyboardBindings.Shortcut(i)));
        }
        public void Refresh(ActorState actor,bool visible,float? reloadRemaining=null,SatsQueue plan=null,float bossFraction=0,PhoenixFriendship pet=null,WorldState world=null)
        {
            displayedActor=actor;
            bool showBoss=visible && actor!=null && bossFraction>0;
            bossFrame.enabled=bossFill.enabled=showBoss;
            if(showBoss)bossFill.rectTransform.localScale=new Vector3(Mathf.Clamp01(bossFraction),1,1);
            vitals.SetActive(visible);loadout.SetActive(visible);
            float healthLimit=PlayerRadiation.HealthLimit(actor,out float healthMaximum);
            float healthFraction=actor==null?0:Mathf.Clamp01(actor.health/healthMaximum);
            float predicted=actor is {down:false,pendingSelfHealing:>0f}
                ?Mathf.Min(actor.health+actor.pendingSelfHealing,healthLimit):0f;
            pendingHealing.enabled=visible && actor!=null && predicted>actor.health;
            if(pendingHealing.enabled)RefreshBar(pendingHealing,predicted/healthMaximum);
            healthWarning.Refresh(health,healthFraction,visible,Time.unscaledTime);
            selectedItem.Refresh(actor,visible,reloadRemaining);
            if(actor==null) return;
            if(actor.weaponInventoryVersion==0 && missing.Add("legacy:"+actor.id))
                Debug.LogWarning($"HUD показывает диагностические определения старого инвентаря: actor={actor.id}, inventoryVersion={actor.weaponInventoryVersion}. Для игры требуется миграция экземпляров.");
            var nextGrenade=GrenadeItems.Next(actor,out int grenadeCount);
            if(nextGrenade==null){grenadeIcon.sprite=emptyGrenadeIcon;grenadeIcon.enabled=true;}
            else artwork.Set(grenadeIcon,nextGrenade.definition);
            grenades.text=Remains.Content.GameLocalization.Format("source.CombatHud.b5ea2c71dd5c9ae3", $"{keys.Label(PlayerBinding.Grenade)} · Гранаты: {grenadeCount}", "RemainsUnity/Assets/Remains/Presentation/CombatHud.cs");
            var grenadeColor=grenadeCount>0 && !actor.down?new Color(.65f,1,.75f):new Color(.4f,.5f,.44f);
            grenades.color=grenadeColor;grenadeIcon.color=grenadeCount>0 && !actor.down?Color.white:new Color(.5f,.5f,.5f);
            name.text=actor.down?Remains.Content.GameLocalization.UiText("source.CombatHud.50b52b0dc904b3c0", "Без сознания · нужна помощь", "RemainsUnity/Assets/Remains/Presentation/CombatHud.cs"):actor.character;
            RefreshBar(health,healthFraction);RefreshBar(mana,actor.mana/100);
            // Radiation lowers the limit of the health (maxhp − rad): shown with the dose taken.
            var (current,limit)=HealthNumbers(actor.health,healthLimit);
            healthText.text=actor.radiation>=.5f?Remains.Content.GameLocalization.Format("source.CombatHud.f619a6052a394b87", $"{current}/{limit}  рад {Mathf.RoundToInt(actor.radiation)}", "RemainsUnity/Assets/Remains/Presentation/CombatHud.cs"):
                $"{current}/{limit}";
            RefreshManaAndStamina(actor,plan,pet,world);
            bool ordinaryHeld=HeldItemSelection.HasSelection(actor);
            var heldItem=HeldItemSelection.Selected(actor);
            string activeItem=ordinaryHeld?heldItem?.id:WeaponInventory.Selected(actor)?.id;
            for(int i=0;i<weapons.Length;i++)
            {
                var item=actor.weaponInventoryVersion==1?ItemShortcuts.Get(actor,ItemShortcuts.Keys[i]):null;
                bool instances=actor.weaponInventoryVersion==1;
                string legacy=actor.weaponInventoryVersion==0 && i<ids.Length?ids[i]:null;
                OriginalButtonStyle.SetSelected(weapons[i],instances?item!=null && item.id==activeItem:legacy!=null && legacy==actor.weapon);
                weapons[i].interactable=!actor.down && (instances?item!=null && InventoryAvailability.Count(actor,item)>0:legacy!=null);
                artwork.Set(shortcutIcons[i],instances?item?.definition:legacy);
            }
        }
        internal event System.Action<ActorState,string,string> Observed;
        private readonly OpponentJournal opponents=OpponentJournal.Original;
        private ActorState inspected;
        private string analysis,analysisLanguage;
        private float refreshAnalysisAt;

        private string Analysis(ActorState target,WorldState world)
        {
            if(target==null) {inspected=null;return string.Empty;}
            if(inspected==target && analysisLanguage==GameLocalization.CurrentLanguage && Time.unscaledTime<refreshAnalysisAt)
                return analysis;
            inspected=target;
            analysisLanguage=GameLocalization.CurrentLanguage;
            refreshAnalysisAt=Time.unscaledTime+.1f;
            int? level=target.player?target.progression?.Level:target.factoryEnemy?.enemyLevel+1;
            float limit=target.player?PlayerRadiation.HealthLimit(target):HealingRules.NpcHealthLimit(target);
            float skin=TypeHitProtectionRule.BaseProtection(target);
            if(target.player && target.progression!=null)
                skin+=ProgressionCatalog.Original.DamageProtection(target.progression).skin;
            var armor=EquippedArmorProtection.ReadEquippedPiece(target,out float scale);
            string result=level.HasValue?"\n"+GameLocalization.Text("pip:level[0]/n[0]","Уровень",nameof(CombatHud))+" "+level:"";
            var health=HealthNumbers(target.health,limit);
            result+="\n"+GameLocalization.Text("pip:hp[0]/n[0]","Здоровье",nameof(CombatHud))+" "+health.current;
            if(limit>0) result+="/"+health.limit;
            if(skin>0) result+="\n"+GameLocalization.Text("pip:skin[0]/n[0]","Порог урона",nameof(CombatHud))+" "+Mathf.CeilToInt(skin);
            if(armor!=null && armor.Quality*scale>0)
            {
                string coverage=$" ({Mathf.RoundToInt(100*armor.Quality*scale)}%)";
                if(armor.Physical>0) result+="\n"+GameLocalization.Text("pip:armor[0]/n[0]","Броня",nameof(CombatHud))+" "+Mathf.CeilToInt(skin+armor.Physical*scale)+coverage;
                if(armor.Energy>0) result+="\n"+GameLocalization.Text("pip:marmor[0]/n[0]","Магическая броня",nameof(CombatHud))+" "+Mathf.CeilToInt(skin+armor.Energy*scale)+coverage;
            }
            string title=NamedOpponent.Name(world,target);
            if(title==null && !target.player && opponents.TitleKey(target.actorType) is {} key)
                title=GameLocalization.Text(key,null,nameof(CombatHud));
            Observed?.Invoke(target,title??target.character,result);
            return analysis=title==null?result:"\n"+title+result;
        }

        private void RefreshManaAndStamina(ActorState actor,SatsQueue plan,PhoenixFriendship pet,WorldState world)
        {
            string text=GameLocalization.Format("source.CombatHud.dedf58aba43f0366", $"Мана  {actor.mana:0} / 100",
                "RemainsUnity/Assets/Remains/Presentation/CombatHud.cs");
            bool showStamina=actor.player && !actor.down && actor.stamina<.5f;
            if(showStamina)
            {
                string label=GameLocalization.Text("gui:stam[0]/n[0]","Запас сил",nameof(CombatHud));
                int percent=Mathf.RoundToInt(Mathf.Clamp01(actor.stamina)*100);
                string remaining=$"{label} {percent}%";
                if(!PlayerStamina.CanRun(actor)) remaining=$"<color=#ffc28c>{remaining}</color>";
                text+="\n"+remaining;
            }
            bool showAir=actor.player && !actor.down && actor.oxygenSpent>0;
            if(showAir)
            {
                int air=PlayerBreathing.Remaining(actor);
                string label=air>0?GameLocalization.Text("gui:h2o[0]/n[0]","Дыхание",nameof(CombatHud))+" "+air+"%":
                    GameLocalization.Text("gui:h2over[0]/n[0]","Нечем дышать!",nameof(CombatHud));
                text+="\n"+(air<=20?"<color=#ffc28c>"+label+"</color>":label);
            }
            bool showPlan=plan?.Active==true;
            if(showPlan)
            {
                string label=GameLocalization.Text("pip:od[0]/n[0]","Очки действия",nameof(CombatHud));
                float free=Mathf.Max(0,SatsPoints.Available(actor)-plan.Reserved);
                text+=$"\n{label} {free:0.#}/{SatsPoints.Limit(actor):0} · {(plan.Planning?"＋":"▶")} {plan.Count}";
            }
            bool showPhoenix=pet is {recalled:false,health:not null} && pet.friend==actor.id;
            if(showPhoenix)
            {
                string label=GameLocalization.Text("unit:phoenix[0]/n[0]","Жар-феникс",nameof(CombatHud));
                float maximum=PhoenixHealth.Maximum(actor);
                string value=pet.health.remaining>0
                    ?Math.Ceiling(pet.health.remaining)+" "+GameLocalization.Text("gui:sec[0]/n[0]","с",nameof(CombatHud))
                    :$"{Mathf.CeilToInt(maximum*pet.health.fraction)}/{Mathf.RoundToInt(maximum)}";
                text+="\n"+label+" "+value;
            }
            text+=Analysis(plan?.Inspected,world);
            string effects=statusEffects.Summary(actor.progression?.stimulants);
            text+=effects;
            if(text==manaText.text) return;
            manaText.text=text;
            float height=showPhoenix || showAir || showStamina || showPlan || effects.Length>0?Mathf.Max(2*manaLineHeight,manaText.preferredHeight+4):manaLineHeight;
            manaText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
        }
        internal static (int current,int limit) HealthNumbers(float health,float limit)=>
            (Mathf.CeilToInt(health),Mathf.CeilToInt(limit));

        private static void RefreshBar(Image image,float fraction)
        {
            image.fillAmount=Mathf.Clamp01(fraction);
            image.rectTransform.anchorMax=new Vector2(image.fillAmount,1);
        }
    }
}

