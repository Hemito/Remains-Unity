using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using UnityEngine;
using UnityEngine.UI;
using static Remains.Presentation.PipInformation;

namespace Remains.Presentation
{
    public sealed partial class PersonalInventoryPanel
    {
        public PipInformation Information {get;private set;}
        private readonly Dictionary<string,int> totals=new(StringComparer.Ordinal);
        private readonly Dictionary<string,string> hotkeys=new(StringComparer.Ordinal);
        private PipDeviceView Device=>view.Device;
        private void BindDevice(Action sound)
        {
            Information=new PipInformation(Device,session,sound);
            Device.Roller.Turn+=MoveSelection;
            LocalizedUiText.Bind(Device.Information.GetComponentInChildren<Text>(true),()=>Pip("main3","Информация"));
            Device.Information.onClick.AddListener(()=>
            {
                if(station!=null || Information.Active)return;
                OpenPage(Remains.Gameplay.PipShortcut.Map);sound?.Invoke();
            });
            string[] names={"Здоровье","Голова","Корпус","Ноги","Кровь","Магическая сила","Оружие","Броня","Крышки"};
            string[] codes={"hp","head","tors","legs","blood","mana","inv1","inv2","caps"};
            for(int i=0;i<names.Length;i++)
            {
                int index=i;
                LocalizedUiText.Bind(Device.Meters[i],()=>Pip(codes[index],names[index]));
            }
            for(int i=0;i<Device.Headers.Length;i++)
            {
                int index=i;
                LocalizedUiText.Bind(Device.Headers[i],()=>ColumnHeader(index));
            }
            LocalizedUiText.Bind(Device.Section,SectionName);
            foreach(var list in new[]{Device.Values,Device.Keys,Device.Condition,Device.Ammo})
                foreach(var label in list)LocalizedUiText.Bind(label,()=>label.text);
        }
        private string ColumnHeader(int index)=>index switch
        {
            0=>shopColumns?GameLocalization.Original("pip:iv4[0]/n[0]"):GameLocalization.Original("pip:ii1[0]/n[0]"),
            1=>shopColumns?GameLocalization.Original("pip:iv1[0]/n[0]"):GameLocalization.Original("pip:ii2[0]/n[0]"),
            2=>shopColumns?GameLocalization.Original("pip:iv2[0]/n[0]"):GameLocalization.Original("pip:ii3[0]/n[0]"),
            3=>shopColumns?GameLocalization.Original("pip:iv3[0]/n[0]"):GameLocalization.Original("pip:ii4[0]/n[0]"),
            _=>throw new ArgumentOutOfRangeException(nameof(index))
        };
        private bool shopColumns;
        private string SectionName()=>station!=null?(station.CampaignShop?station.Title:""):
            status.Active?GameLocalization.Original("pip:main1[0]/n[0]"):
            Information.Active?GameLocalization.Original("pip:main3[0]/n[0]"):GameLocalization.Original("pip:main2[0]/n[0]");

        private void MoveSelection(int delta)
        {
            if(status.Active){status.Move(delta);return;}
            if(Information.Active){Information.Move(delta);return;}
            bool recipe=station!=null;
            int current=recipe?recipeIds.IndexOf(selectedRecipe):visible.FindIndex(item=>item.id==selected);
            int nextIndex=PipRoller.Move(recipe?recipeIds.Count:visible.Count,current,delta,rows.Length,ref firstVisibleRow);
            if(nextIndex<0)return;
            if(recipe)selectedRecipe=recipeIds[nextIndex];else selected=visible[nextIndex].id;
            Refresh(container);
        }

        private static string Wear(ItemStack item)
        {
            if(item==null)return "";
            if(item.weaponState!=null)return Math.Round(100*ModelParts.Condition(item))+"%";
            if((item.armorDurability.HasValue || CosmeticEquipment.IsWearable(item)) &&
                ArmorProtectionCatalog.Current.TryGet(ArmorProtectionCatalog.Key(item.definition,item.armorGrade),out var profile) &&
                profile.MaximumDurability>0)
                return Mathf.RoundToInt(100f*Mathf.Clamp01((float)(item.armorDurability??profile.MaximumDurability)/profile.MaximumDurability))+"%";
            return "";
        }

        private void RefreshDevice(ActorState actor,bool crafting)
        {
            int active=crafting?-1:status.Active?0:Information.Active?2:1;
            Device.Section.gameObject.SetActive(!status.Active);
            Device.Section.text=SectionName();
            for(int i=0;i<3;i++)Device.Lamps[i].enabled=active==i;
            view.OpenStatus.gameObject.SetActive(!crafting);
            view.Status.Inventory.gameObject.SetActive(!crafting);
            Device.Information.gameObject.SetActive(!crafting);
            view.OpenStatus.interactable=!crafting && active!=0;
            view.Status.Inventory.interactable=!crafting && active!=1;
            Device.Information.interactable=!crafting && active!=2;
            totals.Clear();hotkeys.Clear();
            if(actor==null)
            {
                foreach(var label in Device.Values)label.text="";
                return;
            }
            foreach(var item in actor.inventory)
            {
                totals.TryGetValue(item.definition,out int n);
                totals[item.definition]=n+item.count;
            }
            var values=Device.Values;
            var health=CombatHud.HealthNumbers(actor.health,PlayerRadiation.HealthLimit(actor));
            values[0].text=$"{health.current} / {health.limit}";
            var organs=actor.organs??OrganHealth.FromRanks(actor.progression??new CharacterProgression());
            string Organ(float value)=>$"{value:0} / {OrganHealth.Full:0}";
            values[1].text=Organ(organs.head);values[2].text=Organ(organs.torso);
            values[3].text=Organ(organs.legs);values[4].text=Organ(organs.blood);
            values[5].text=$"{ManaHealth.Current(actor.progression):0} / {ManaHealth.Maximum(actor.progression):0}";
            values[6].text=Wear(WeaponInventory.Selected(actor));
            var slot=actor.cosmeticEquipment?.entries?.Find(e=>e.slot==EquippedArmorProtection.Slot);
            values[7].text=slot?.item==null?"":Wear(InventoryStacks.Find(actor,slot.item));
            values[8].text=HubTrade.Caps(actor).ToString();
            for(int i=6;i<=7;i++)
                if(values[i].text.Length==0)values[i].text="—";
        }

        private void SetColumns(bool crafting)
        {
            bool buying=crafting && HubTrade.Available(station) && tradePage==TradePage.Buy;
            bool changed=buying!=shopColumns;
            shopColumns=buying;
            if(changed)Device.Headers[1].alignment=buying?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
            foreach(var h in Device.Headers)
            {
                if(!buying || h!=Device.Headers[2])h.gameObject.SetActive(!crafting || buying);
                if(changed)h.SetVerticesDirty();
            }
            for(int i=0;i<rows.Length;i++)
            {
                var rect=rowLabels[i].rectTransform;
                rect.sizeDelta=new Vector2(crafting && !buying?368:199,rect.sizeDelta.y);
                if(crafting)
                    Device.Keys[i].text=Device.Condition[i].text=Device.Ammo[i].text="";
            }
        }
        private void FillColumns(int i,ItemStack item)
        {
            if(item==null)return;
            Device.Keys[i].text=hotkeys.TryGetValue(item.id,out string key)?key:"";
            Device.Condition[i].text=Wear(item);
            string ammo="";
            if(item.weaponState!=null)
            {
                var def=WeaponCatalog.Get(item.definition);
                if(!string.IsNullOrEmpty(def.ammo))
                {
                    string selectedAmmo=item.weaponState.SelectedVariant??def.ammo;
                    totals.TryGetValue(selectedAmmo,out int reserve);
                    totals.TryGetValue(WeaponAmmunition.CompatibleAmmo(selectedAmmo),out int compatible);
                    ammo=$"{reserve+compatible}  {itemName(selectedAmmo)}";
                }
            }
            Device.Ammo[i].text=ammo;
        }
    }
}
