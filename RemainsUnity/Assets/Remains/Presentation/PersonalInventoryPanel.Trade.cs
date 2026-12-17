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
            TradePage.Buy=>Pip("vend1","Купить"),
            TradePage.Sell=>Pip("vend2","Продать"),
            TradePage.Orders=>Pip("vend4","Задания"),
            _=>throw new System.ArgumentOutOfRangeException(nameof(page))
        };

        private void RefreshCategories(bool crafting)
        {
            bool trading=HubTrade.Available(station);
            for(int i=0;i<categories.Length;i++)
            {
                var page=StationPage((InventoryCategory)i);
                var button=categories[i];
                button.gameObject.SetActive(!crafting || trading && page!=0);
                if(page==0)continue;
                if(showingTrade!=trading)button.GetComponentInChildren<Text>(true).SetVerticesDirty();
                if(trading)OriginalButtonStyle.SetSelected(button,tradePage==page);
            }
            showingTrade=trading;
        }

        private void RefreshTrade(ActorState actor)
        {
            string previousId=selectedRecipe==null?null:quotes.GetValueOrDefault(selectedRecipe)?.id;
            quotes.Clear();
            recipeIds.Clear();
            foreach(var offer in HubTrade.Offers(actor,tradePage))
            {
                quotes.Add(offer.key,offer);
                recipeIds.Add(offer.key);
                if(previousId==offer.id)selectedRecipe=offer.key;
            }
            if(selectedRecipe==null && recipeIds.Count!=0)selectedRecipe=recipeIds[0];
            int count=PrepareCraftingList();
            bool orders=tradePage==TradePage.Orders;
            bool buying=tradePage==TradePage.Buy;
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
                string suffix=orders?$" · {row.delivered}/{row.required}":
                    buying?$" · {row.caps}":$" × {row.amount} → {row.caps}";
                SetRowLabel(i,"",itemName(row.id),suffix,row.id);
            }
            string caps=Pip("caps","Крышки");
            actionStatus.text=caps+" · "+HubTrade.Caps(actor);
            var choice=selectedRecipe==null?null:quotes.GetValueOrDefault(selectedRecipe);
            use.gameObject.SetActive(choice!=null);
            if(choice==null)
            {
                // A sold-out row must not redirect a second click to a different item.
                string empty=count>0?"":buying?Pip("emptybuy","Нет ничего на продажу"):
                    orders?Pip("emptytasks","Пока никаких заданий нет"):Pip("emptysell","У вас нет ценных вещей на продажу");
                description.SetText(empty,actor.id,selectedRecipe,true);
                return;
            }

            string detail=itemName(choice.id)+"\n"+Pip("iv4","в наличии")+" · "+choice.held;
            if(orders)detail+="\n"+StationLabel(tradePage)+$" · {choice.delivered}/{choice.required}";
            if(buying)
            {
                detail+="\n"+StationLabel(tradePage)+" × 1 · "+choice.caps+" "+caps;
                detail+="\n"+GameLocalization.UiText("trade.stock","Остаток у торговца",nameof(PersonalInventoryPanel))+" · "+choice.stock;
            }
            else if(choice.allowed)
            {
                if(choice.caps>0)detail+="\n× "+choice.amount+" → "+choice.caps+" "+caps;
                if(choice.reward!=null)detail+="\n+ "+itemName(choice.reward)+" × "+choice.rewardAmount;
                if(choice.experience>0)detail+="\n"+GameLocalization.UiText("trade.xp","Опыт",nameof(PersonalInventoryPanel))+
                    " +"+choice.experience+"\n"+Pip("skillpoint","Свободных очков навыков")+" +"+choice.points;
            }
            description.SetText(detail,actor.id,choice.key,true);
            use.interactable=choice.allowed && !actor.down && actor.health>0;
            var caption=use.GetComponentInChildren<Text>();
            caption.text=orders?GameLocalization.UiText("trade.deliver","Сдать",nameof(PersonalInventoryPanel)):StationLabel(tradePage);
            caption.color=use.interactable?new Color(.65f,1,.75f):new Color(.3f,.4f,.34f);
        }
    }
}
