using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed partial class PersonalInventoryPanel
    {
        private TradePage tradePage;
        private bool showingTrade;
        private readonly Dictionary<string,HubTrade.Quote> quotes=new();

        // The middle four authored buttons are laid out in this order on the device.
        private static TradePage StationPage(InventoryCategory slot)=>slot switch
        {
            InventoryCategory.Weapons=>TradePage.Workshop,
            InventoryCategory.Armor=>TradePage.Buy,
            InventoryCategory.Items=>TradePage.Sell,
            InventoryCategory.Other=>TradePage.Orders,
            _=>0
        };

        private string StationLabel(TradePage page)=>page switch
        {
            TradePage.Workshop=>station.Title,
            TradePage.Buy=>GameLocalization.Original("pip:vend1[0]/n[0]"),
            TradePage.Sell=>GameLocalization.Original("pip:vend2[0]/n[0]"),
            TradePage.Orders=>GameLocalization.Original("pip:vend4[0]/n[0]"),
            _=>throw new System.ArgumentOutOfRangeException(nameof(page))
        };

        private void RefreshCategories(bool crafting)
        {
            bool trading=HubTrade.Available(station);
            for(int i=0;i<categories.Length;i++)
            {
                var page=StationPage((InventoryCategory)i);
                var button=categories[i];
                button.gameObject.SetActive(!crafting || trading && page!=0 && station.OffersPage(page));
                if(page==0)continue;
                if(showingTrade!=trading)button.GetComponentInChildren<Text>(true).SetVerticesDirty();
                if(trading)OriginalButtonStyle.SetSelected(button,tradePage==page);
            }
            showingTrade=trading;
        }

        private static string ShopCondition(HubTrade.Quote offer)
        {
            if(offer.weaponCondition is double fraction)return System.Math.Round(100d*fraction)+"%";
            if(offer.armorDurability is int hp && ArmorProtectionCatalog.Current.Get(offer.id) is {Indestructible:false} profile)
                return System.Math.Round(100d*hp/profile.MaximumDurability)+"%";
            return "";
        }

        private void RefreshTrade(ActorState actor)
        {
            var previous=selectedRecipe==null?null:quotes.GetValueOrDefault(selectedRecipe);
            string previousId=previous?.quest??previous?.id;
            quotes.Clear();
            recipeIds.Clear();
            bool showWear=false;
            foreach(var offer in HubTrade.Offers(actor,tradePage,session.World,station))
            {
                showWear|=offer.weaponCondition.HasValue || offer.armorDurability.HasValue &&
                    !ArmorProtectionCatalog.Current.Get(offer.id).Indestructible;
                quotes.Add(offer.key,offer);
                recipeIds.Add(offer.key);
                if(previousId==(offer.quest??offer.id))selectedRecipe=offer.key;
            }
            if(selectedRecipe==null && recipeIds.Count!=0)selectedRecipe=recipeIds[0];
            int count=PrepareCraftingList();
            bool orders=tradePage==TradePage.Orders;
            bool buying=tradePage==TradePage.Buy;
            if(buying)Device.Headers[2].gameObject.SetActive(showWear);
            for(int i=0;i<rows.Length;i++)
            {
                int index=firstVisibleRow+i;
                string key=ids[i]=index<count?recipeIds[index]:null;
                rows[i].gameObject.SetActive(key!=null);
                if(key==null)continue;
                var row=quotes[key];
                artwork.Set(icons[i],row.id);
                rows[i].interactable=true;
                OriginalButtonStyle.SetSelected(rows[i],key==selectedRecipe);
                if(orders && row.id==CampaignOrders.PaintKey)
                {
                    SetRowLabel(i,"",CampaignText.Title(CampaignOrders.PaintPickup),"",row.id);
                    continue;
                }
                if(buying)
                {
                    if(!showWear)
                    {
                        var nameRect=rowLabels[i].rectTransform;
                        nameRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                            Device.Ammo[i].rectTransform.anchoredPosition.x-nameRect.anchoredPosition.x-1);
                    }
                    Device.Keys[i].text=row.stock.ToString();
                    Device.Condition[i].text=ShopCondition(row);
                    Device.Ammo[i].text=row.caps.ToString();
                }
                string suffix=orders?$" · {row.delivered}/{row.required}":
                    buying?"":$" × {row.amount} → {row.caps}";
                SetRowLabel(i,"",row.quest!=null?CampaignText.Read($"txt:{row.quest}[0]/n[0]"):row.id==LostPistol.Pistol?CampaignText.Read("txt:retPistol[0]/n[0]"):itemName(row.id),suffix,row.id);
            }
            string caps=GameLocalization.Original("pip:caps[0]/n[0]");
            actionStatus.text=caps+" · "+HubTrade.Caps(actor);
            var choice=selectedRecipe==null?null:quotes.GetValueOrDefault(selectedRecipe);
            use.gameObject.SetActive(choice!=null);
            if(choice==null)
            {
                // A sold-out row must not redirect a second click to a different item.
                string empty=count>0?"":buying?GameLocalization.Original("pip:emptybuy[0]/n[0]"):
                    orders?GameLocalization.Original("pip:emptytasks[0]/n[0]"):GameLocalization.Original("pip:emptysell[0]/n[0]");
                description.SetText(empty,actor.id,selectedRecipe,true);
                return;
            }

            string detail=itemName(choice.id)+"\n"+GameLocalization.Original("pip:iv6[0]/n[0]")+" · "+choice.held;
            if(orders)detail+="\n"+StationLabel(tradePage)+$" · {choice.delivered}/{choice.required}";
            if(buying)
            {
                var condition=ShopCondition(choice);
                if(condition.Length>0)
                {
                    detail+="\n"+GameLocalization.Original("pip:iv2[0]/n[0]")+" · "+condition;
                    if(choice.armorDurability is int hp)
                        detail+=" · "+hp+" / "+ArmorProtectionCatalog.Current.Get(choice.id).MaximumDurability;
                }
                detail+="\n"+StationLabel(tradePage)+" × 1 · "+choice.caps+" "+caps;
                detail+="\n"+GameLocalization.Ui("trade.stock")+" · "+choice.stock;
                if(choice.weaponCondition.HasValue)
                    detail+="\n"+WeaponDescription(actor,choice.id,null);
                else
                {
                    detail+="\n"+itemText.Description(choice.id,nameof(PersonalInventoryPanel),actor.progression,keys);
                    if(choice.armorDurability.HasValue)detail+=ArmorProtectionDescription.For(choice.id,0);
                }
            }
            else if(choice.allowed)
            {
                if(choice.caps>0)detail+="\n× "+choice.amount+" → "+choice.caps+" "+caps;
                if(choice.reward!=null)detail+="\n+ "+itemName(choice.reward)+" × "+choice.rewardAmount;
                if(choice.experience>0)detail+="\n"+GameLocalization.Ui("trade.xp")+
                    " +"+choice.experience+"\n"+GameLocalization.Original("pip:skillpoint[0]/n[0]")+" +"+choice.points;
            }
            bool accepting=orders && (choice.quest!=null || choice.id==LostPistol.Pistol) && choice.amount==0;
            if(choice.quest!=null)
            {
                var task=CampaignCatalog.Load().quests[choice.quest];
                bool stages=task.hunt!=null || task.visit!=null || choice.quest is AutoDocRepair.Id or CryoTrial.Id;
                detail=stages?CampaignText.Quest(choice.quest,session.World.campaign,actor):
                    CampaignText.Read($"txt:{choice.quest}[0]/info[0]");
                if(!stages)
                foreach(var step in task.steps)
                {
                    if(step.collect==null)continue;
                    int given=CampaignOrders.Given(session.World.campaign,choice.quest,step);
                    int ready=CampaignOrders.Available(actor,step,null,given);
                    if(step.concealed && ready+given==0)continue;
                    detail+="\n"+itemName(CampaignOrders.Definition(step));
                    detail+=task.delivery?$" · {given}/{step.count} (+{ready})":$" · {ready}/{step.count}";
                }
                if(task.delivery && !accepting && choice.caps>0)detail+="\n"+caps+" +"+choice.caps;
                foreach(var reward in task.rewards)
                    detail+="\n+ "+itemName(reward.Definition)+" × "+reward.count;
            }
            else if(orders && choice.id==CampaignOrders.PaintKey)
            {
                accepting=true;
                detail=CampaignText.Title(CampaignOrders.PaintPickup)+"\n"+CampaignText.Line(CampaignOrders.PaintPickup,0,actor.character);
            }
            else if(accepting)detail=CampaignText.Read("txt:retPistol[0]/info[0]");
            description.SetText(detail,actor.id,choice.key,true);
            use.interactable=choice.allowed && !actor.down && actor.health>0;
            var caption=use.GetComponentInChildren<Text>();
            caption.text=accepting?GameLocalization.Original("pip:accept[0]/n[0]"):orders?GameLocalization.Ui("trade.deliver"):StationLabel(tradePage);
            caption.color=use.interactable?new Color(.65f,1,.75f):new Color(.3f,.4f,.34f);
        }
    }
}
