using Remains.Content;
using Remains.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed partial class PersonalInventoryPanel
    {
        private CraftingStation station;
        // Выбор в списке привязан к экземпляру. Команду для хоста определяет нажатая кнопка.
        private readonly System.Collections.Generic.Dictionary<string,(ItemStack item,WorkbenchRepair repair,
            ArmorProtectionProfile upgrade,int? salvage)> equipmentRows=new();
        private string confirmSalvage;
        private int confirmedYield;

        private void SubmitCraft(bool secondary=false)
        {
            var button=secondary?deposit:use;
            if(selectedRecipe==null || !button.gameObject.activeSelf || !button.interactable) return;
            string command=selectedRecipe;
            if(equipmentRows.TryGetValue(selectedRecipe,out var row))
            {
                if(!secondary)
                {
                    if(row.repair==null)return;
                    command=WorkbenchRepair.Prefix+row.repair.item;
                }
                else if(row.upgrade!=null)
                    command=WorkbenchRepair.Upgrade+row.item.armorGrade+":"+row.item.id;
                else if(row.salvage>0)
                {
                    if(confirmSalvage!=selectedRecipe)
                    {
                        confirmSalvage=selectedRecipe;
                        confirmedYield=row.salvage.Value;
                        return;
                    }
                    command=ModelParts.Salvage+row.item.id;
                }
                else return;
            }
            else if(secondary)return;
            confirmSalvage=null;
            session.RequestCraft(station,command);
        }

        private static void ShowCraftAction(Button button,string title,bool enabled)
        {
            button.gameObject.SetActive(true);
            button.interactable=enabled;
            var caption=button.GetComponentInChildren<Text>(true);
            caption.text=title;
            caption.color=enabled?new Color(.65f,1,.75f):new Color(.3f,.4f,.34f);
        }

        private static string EquipmentCondition(ItemStack item,WorkbenchRepair repair)
            =>repair!=null?$"{repair.before:P1}":Wear(item);

        private void ShowEquipment(ActorState actor,ItemStack item,WorkbenchRepair repair,ArmorProtectionProfile upgrade,int? salvage)
        {
            bool ready=!actor.down && actor.health>0;
            string repairLabel=GameLocalization.Text("pip:work3[0]/n[0]","Ремонт",nameof(PersonalInventoryPanel));
            string detail=itemName(item.definition)+" · "+EquipmentCondition(item,repair);
            bool canRepair=false;
            if(repair!=null)
            {
                int have=InventoryJournal.Count(actor,repair.part);
                detail+="\n"+repairLabel+$" → {repair.after:P1}\n"+itemName(repair.part)+$" · {have}/1";
                canRepair=have>0;
            }
            ShowCraftAction(use,repairLabel,ready && canRepair);
            if(upgrade!=null)
            {
                string improve=GameLocalization.Text("pip:work2[0]/n[0]","Улучшить",nameof(PersonalInventoryPanel));
                int have=InventoryJournal.Count(actor,upgrade.RepairPart);
                detail+="\n\n"+improve+$" · {item.armorGrade} → {item.armorGrade+1}\n"+
                    itemName(upgrade.RepairPart)+$" · {have}/{upgrade.UpgradeCost}"+
                    ArmorProtectionDescription.For(item.definition,item.armorGrade+1);
                ShowCraftAction(deposit,improve,ready && have>=upgrade.UpgradeCost);
            }
            else if(salvage.HasValue)
            {
                string dismantle=GameLocalization.UiText("workbench.salvage","Разобрать",nameof(PersonalInventoryPanel));
                if(salvage>0)
                    detail+="\n\n"+dismantle+" → "+itemName(ModelParts.Part(ModelParts.BaseModel(item.definition)))+" × "+salvage.Value+
                        "\n"+GameLocalization.UiText("workbench.learn","Разборка открывает сборку базовой модели.",nameof(PersonalInventoryPanel));
                ShowCraftAction(deposit,confirmSalvage!=null?
                    GameLocalization.UiText("workbench.confirm","Подтвердить разборку",nameof(PersonalInventoryPanel)):dismantle,
                    ready && salvage>0);
            }
            description.SetText(detail,actor.id,selectedRecipe,true);
            actionStatus.text=station.Title;
        }

        public void OpenCrafting(CraftingStation point)
        {
            confirmSalvage=null;station=point;
            tradePage=point.CampaignShop?TradePage.Buy:TradePage.Workshop;
            CloseStatus();
            selectedRecipe=selected=null;
            firstVisibleRow=0;
            Refresh(null);
        }
        public void EndCrafting()
        {
            if(station==null) return;
            station=null;
            confirmSalvage=null;
            equipmentRows.Clear();
            firstVisibleRow=0;
            selectedRecipe=null;
        }
        private void RefreshCrafting(ActorState actor)
        {
            equipmentRows.Clear();
            if(HubTrade.Available(station) && tradePage!=TradePage.Workshop)
            {
                RefreshTrade(actor);
                return;
            }
            var recipes=CraftingCatalog.Load();
            recipeIds.Clear();
            bool clinic=AutoDoc.Available(station,session.World?.campaign);
            if(clinic)
            {
                if(AutoDocRepair.Broken(session.World?.campaign))recipeIds.Add(AutoDoc.Prefix+AutoDocRepair.Service);
                else foreach(string service in AutoDoc.Services)recipeIds.Add(AutoDoc.Prefix+service);
            }
            string doc=clinic?GameLocalization.UiText("items.autodoc","АвтоДок",nameof(PersonalInventoryPanel)):null;
            string Service(string key)=>GameLocalization.Text("pip:"+key+"[0]/n[0]",key switch
            {
                "hp"=>"Здоровье","head"=>"Голова","tors"=>"Туловище","legs"=>"Ноги","blood"=>"Кровь","mana"=>"Мана",
                "rad"=>"Радиация","poison"=>"Отравление",_=>throw new System.ArgumentException(key)
            },nameof(PersonalInventoryPanel));
            string restore=GameLocalization.UiText("workbench.restore","Собрать",nameof(PersonalInventoryPanel));
            bool exchange=station.kind=="work" && actor.progression!=null && actor.weaponInventoryVersion==1;
            if(station.CanRepair)
                foreach(var item in actor.inventory)
                {
                    var repair=WorkbenchRepair.Preview(actor,item);
                    var upgrade=station.kind=="work"?WorkbenchRepair.Next(actor,item):null;
                    int? salvage=exchange && item.weaponState!=null?ModelParts.Yield(actor,item):null;
                    if(repair==null && upgrade==null && salvage.GetValueOrDefault()==0)continue;
                    string key="work-item:"+item.id;
                    equipmentRows.Add(key,(item,repair,upgrade,salvage));
                    recipeIds.Add(key);
                }
            foreach(var recipe in recipes.Recipes)
                if(recipe.Known(actor,station.kind)) recipeIds.Add(recipe.scheme);
            if(exchange)
                foreach(string model in actor.progression.learnedModels)
                    if(ModelParts.BaseModel(model)==model)recipeIds.Add(ModelParts.Restore+model);
            if(selectedRecipe==null || !recipeIds.Contains(selectedRecipe))
                selectedRecipe=recipeIds.Count==0?null:recipeIds[0];
            if(confirmSalvage!=null && (selectedRecipe!=confirmSalvage || actor.down || actor.health<=0 ||
                !equipmentRows.TryGetValue(confirmSalvage,out var pending) || pending.salvage!=confirmedYield))
                confirmSalvage=null;
            int count=PrepareCraftingList();
            for(int i=0;i<rows.Length;i++)
            {
                int index=firstVisibleRow+i;
                string scheme=ids[i]=index<count?recipeIds[index]:null;
                rows[i].gameObject.SetActive(scheme!=null);
                if(scheme==null) continue;
                rows[i].interactable=true;
                OriginalButtonStyle.SetSelected(rows[i],scheme==selectedRecipe);
                if(scheme.StartsWith(AutoDoc.Prefix,System.StringComparison.Ordinal))
                {
                    string service=scheme.Substring(AutoDoc.Prefix.Length);
                    var quote=AutoDoc.Quote(actor,service);
                    artwork.Set(icons[i],AutoDoc.Gel);
                    if(service==AutoDocRepair.Service)
                        SetRowLabel(i,"",CampaignText.Read("txt:repairAutoDoc1[0]/n[0]"),"",AutoDoc.Gel);
                    else SetRowLabel(i,doc+" · ",Service(service),quote.cost>0?" × "+quote.cost:"",AutoDoc.Gel);
                    continue;
                }
                if(equipmentRows.TryGetValue(scheme,out var row))
                {
                    var item=row.item;
                    artwork.Set(icons[i],item.definition);
                    string condition=EquipmentCondition(item,row.repair);
                    SetRowLabel(i,"",itemName(item.definition),(item.armorGrade>0?$" +{item.armorGrade}":"")+" "+condition,item.definition);
                    continue;
                }
                if(scheme.StartsWith(ModelParts.Restore,System.StringComparison.Ordinal))
                {
                    string model=scheme.Substring(ModelParts.Restore.Length);
                    artwork.Set(icons[i],model);
                    SetRowLabel(i,restore+" · ",itemName(model),"",model);
                    continue;
                }
                var recipe=recipes.Find(scheme);
                artwork.Set(icons[i],recipe.scheme);
                SetRowLabel(i,"",itemName(recipe.output)," × "+recipe.Yield(actor),scheme);
            }
            if(selectedRecipe?.StartsWith(AutoDoc.Prefix,System.StringComparison.Ordinal)==true)
            {
                string service=selectedRecipe.Substring(AutoDoc.Prefix.Length);
                if(service==AutoDocRepair.Service)
                {
                    var campaign=session.World.campaign;
                    string text=CampaignText.Read("txt:repairAutoDoc[0]/info[0]");
                    if(campaign.conversations.Contains(AutoDocRepair.Inspect))
                    {
                        text=CampaignText.Read("txt:repairAutoDoc1[0]/n[0]");
                        foreach(var part in CampaignCatalog.Load().quests[AutoDocRepair.Id].parts)
                            text+="\n"+itemName(CampaignOrders.Definition(part))+$" · {CampaignOrders.Available(actor,part)}/{part.count}";
                    }
                    description.SetText(text,actor.id,selectedRecipe,true);
                    actionStatus.text=doc;
                    ShowCraftAction(use,GameLocalization.Text("pip:work3[0]/n[0]","Ремонт",nameof(PersonalInventoryPanel)),
                        !campaign.pending.ContainsKey("hub"));
                    return;
                }
                var quote=AutoDoc.Quote(actor,service);
                string sign=service is "rad" or "poison"?"−":"+";
                description.SetText(doc+" · "+Service(service)+" "+sign+quote.amount.ToString("0.##")+"\n"+
                    itemName(AutoDoc.Gel)+" · "+AutoDoc.Stock(actor)+" − "+quote.cost,actor.id,selectedRecipe,true);
                actionStatus.text=doc;
                ShowCraftAction(use,GameLocalization.UiText("items.treat","Лечить",nameof(PersonalInventoryPanel)),quote.cost>0);
                return;
            }
            if(equipmentRows.TryGetValue(selectedRecipe??"",out var target))
            {
                ShowEquipment(actor,target.item,target.repair,target.upgrade,target.salvage);
                return;
            }
            if(selectedRecipe?.StartsWith(ModelParts.Restore,System.StringComparison.Ordinal)==true)
            {
                string model=selectedRecipe.Substring(ModelParts.Restore.Length);
                string part=ModelParts.Part(model);
                int have=InventoryJournal.Count(actor,part);
                description.SetText(itemName(part)+$" · {have}/{ModelParts.Price}\n→ "+itemName(model)+" · 100%",actor.id,selectedRecipe,true);
                actionStatus.text=station.Title;
                ShowCraftAction(use,restore,!actor.down && actor.health>0 && have>=ModelParts.Price);
                return;
            }
            var choice=recipes.Find(selectedRecipe);
            string detail;
            if(choice==null)
                detail=GameLocalization.Text("pip:emptycreate[0]/n[0]","Нет доступных схем или рецептов",nameof(PersonalInventoryPanel));
            else
            {
                detail=itemName(choice.output)+" × "+choice.Yield(actor)+"\n";
                if(choice.rank>0) detail+="\n"+ProgressionSkillName(choice.skill)+" · "+
                    ProgressionCatalog.Original.SkillRank(actor.progression,choice.skill)+"/"+choice.rank;
                foreach(var pair in choice.needs)
                    detail+="\n"+itemName(pair.Key)+" · "+InventoryJournal.Count(actor,pair.Key)+"/"+pair.Value;
            }
            description.SetText(detail,actor.id,selectedRecipe,true);
            actionStatus.text=station.Title;
            ShowCraftAction(use,GameLocalization.Text("pip:work1[0]/n[0]","Создать",nameof(PersonalInventoryPanel)),
                !actor.down && actor.health>0 && choice!=null && choice.Ready(actor));
        }
    }
}
