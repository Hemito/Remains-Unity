using System;
using System.Collections.Generic;
using System.Globalization;
using Remains.Domain;
using Remains.Networking;
using Remains.Content;
using Remains.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed partial class PersonalInventoryPanel
    {
        private readonly CoopSession session;
        private KeyboardBindings keys=KeyboardBindings.Defaults;
        private readonly Func<ItemShortcutActions> itemActions;
        private readonly Func<string,string> itemName;
        private readonly Func<int> quantity;
        private readonly Button[] rows;
        private readonly Text[] rowLabels,shortcutLabels;
        private readonly int[] rowFontSizes;
        private readonly string[] rowText;
        private readonly Vector2[] rowLabelSizes;
        private readonly float[] rowPixelUnits;
        private readonly Font[] rowMeasuredFonts;
        private readonly HashSet<string> shortenedRows=new(StringComparer.Ordinal);
        private const int MinimumRowFontSize=16;
        private readonly string[] weapons;
        private readonly Button[] weaponButtons;
        internal readonly PipRadiationGauge Gauge;
        private readonly Image[] weaponIcons;
        private readonly Image[] icons;
        private readonly Image detailIcon;
        private readonly Image weaponPreview;
        private readonly Text weaponDetail;
        private readonly InventoryArtwork artwork;
        private readonly ItemTextCatalog itemText;
        private readonly InventoryPortrait portrait;
        private readonly string[] ids;
        private readonly Button previous,next,deposit,use;
        private readonly Scrollbar scrollbar;
        private readonly Text actionStatus;
        private readonly InventoryDescriptionView description;
        private InventorySource container;
        private string selected;
        private int firstVisibleRow;
        private InventoryCategory category;
        private readonly InventoryItemFilter filter;
        private readonly Button[] categories;
        private readonly List<ItemStack> visible=new();
        private readonly List<string> recipeIds=new();
        private string selectedRecipe;
        private readonly CharacterStatusPanel status;
        private readonly PersonalInventoryView view;
        private readonly Vector2 portraitPosition,portraitSize;
        private readonly HashSet<string> legacyActors=new();
        public RectTransform RowRect(int row)=>rows[row].GetComponent<RectTransform>();
        public int Page=>firstVisibleRow/rows.Length;
        public int FirstVisibleRow=>firstVisibleRow;
        public InventoryCategory Category=>category;
        public string SelectedItemId=>selected;
        public RectTransform CategoryRect(InventoryCategory value)=>categories[(int)value].GetComponent<RectTransform>();
        public int PageSize=>rows.Length;
        public RectTransform NextRect=>next.GetComponent<RectTransform>();
        public RectTransform PreviousRect=>previous.GetComponent<RectTransform>();
        public RectTransform DepositRect=>deposit.GetComponent<RectTransform>();
        public RectTransform UseRect=>use.GetComponent<RectTransform>();
        public RectTransform WeaponRect(int index)=>weaponButtons[index].GetComponent<RectTransform>();
        public void SetBindings(KeyboardBindings value)
        {
            keys=value;
            status.Bindings=value;
            for(int i=0;i<shortcutLabels.Length;i++)
                ShortcutIconBindings.SetKey(shortcutLabels[i],keys.KeyFor(KeyboardBindings.Shortcut(i)));
        }
        public PersonalInventoryPanel(PersonalInventoryView view,CoopSession session,Func<string,string> itemName,Func<int> quantity,Action<string> equip,InventoryArtwork artwork,Action<string> equipItem=null,Action pageSound=null,ItemTextCatalog itemText=null,Func<ItemShortcutActions> itemActions=null)
        {
            this.itemActions=itemActions;
            this.itemText=itemText??ItemTextCatalog.Load();
            this.session=session;this.itemName=itemName;this.quantity=quantity;this.artwork=artwork;
            if(view==null) throw new InvalidOperationException("Не назначено содержимое личной страницы инвентаря.");
            view.Validate();
            filter=new InventoryItemFilter(WeaponCatalog.All,session.Rules.ItemActions);categories=view.Categories;
            this.view=view;
            var portraitRect=(RectTransform)view.Portrait.transform;
            portraitPosition=portraitRect.anchoredPosition;portraitSize=portraitRect.sizeDelta;
            portrait=new InventoryPortrait(view.Portrait,view.PortraitParts);
            status=new CharacterStatusPanel(view.Status,session,pageSound,portrait);
            BindDevice(pageSound);
            Gauge=PipRadiationGauge.Attach((RectTransform)Device.Lamps[0].transform.parent);
            LocalizedUiText.Bind(view.OpenStatus.GetComponentInChildren<Text>(true),
                ()=>GameLocalization.Original("pip:main1[0]/n[0]"));
            view.OpenStatus.onClick.AddListener(()=>
            {
                if(station!=null || status.Active)return;
                OpenPage(PipShortcut.Status);pageSound?.Invoke();
            });
            view.Status.Inventory.onClick.AddListener(()=>{CloseStatus();Refresh(container);pageSound?.Invoke();});
            for(int i=0;i<categories.Length;i++)
            {
                var choice=(InventoryCategory)i;
                categories[i].onClick.AddListener(()=>
                {
                    if(HubTrade.Available(station))
                    {
                        tradePage=StationPage(choice);
                        selectedRecipe=confirmSalvage=null;
                    }
                    else { EndCrafting();category=choice; }
                    firstVisibleRow=0;Refresh(container);pageSound?.Invoke();
                });
                if(choice==InventoryCategory.All)LocalizedUiText.BindTree(categories[i].transform);
                else LocalizedUiText.Bind(categories[i].GetComponentInChildren<Text>(true),()=>
                    HubTrade.Available(station) && StationPage(choice)!=0?StationLabel(StationPage(choice)):choice switch
                {
                    InventoryCategory.Weapons=>GameLocalization.Original("pip:inv1[0]/n[0]"),
                    InventoryCategory.Armor=>GameLocalization.Original("pip:inv2[0]/n[0]"),
                    InventoryCategory.Items=>GameLocalization.Original("pip:inv3[0]/n[0]"),
                    InventoryCategory.Other=>GameLocalization.Original("pip:inv4[0]/n[0]"),
                    InventoryCategory.Ammunition=>GameLocalization.Original("pip:inv5[0]/n[0]"),
                    _=>throw new ArgumentOutOfRangeException(nameof(choice))
                });
            }
            rows=view.Rows;icons=view.Icons;weapons=view.WeaponIds;weaponButtons=view.Weapons;ids=new string[rows.Length];
            rowLabels=new Text[rows.Length];rowFontSizes=new int[rows.Length];rowText=new string[rows.Length];
            rowLabelSizes=new Vector2[rows.Length];rowPixelUnits=new float[rows.Length];
            rowMeasuredFonts=new Font[rows.Length];
            for(int i=0;i<rows.Length;i++)
            {
                rowLabels[i]=rows[i].GetComponentInChildren<Text>(true);
                if(rowLabels[i]==null || rowLabels[i].font==null || rowLabels[i].fontSize<MinimumRowFontSize)
                    throw new InvalidOperationException($"Личный инвентарь: строка {rows[i].name} требует назначенный шрифт размером не меньше {MinimumRowFontSize}.");
                // Item name and quantities are localized independently when the panel refreshes.
                var rowTextLabel=rowLabels[i];
                LocalizedUiText.Bind(rowTextLabel,()=>rowTextLabel.text);
                rowFontSizes[i]=rowLabels[i].fontSize;
                rowLabels[i].resizeTextForBestFit=false;
                rowLabels[i].supportRichText=false;
                rowLabels[i].horizontalOverflow=HorizontalWrapMode.Overflow;
                rowLabels[i].verticalOverflow=VerticalWrapMode.Truncate;
            }
            detailIcon=view.DetailIcon;previous=view.Previous;next=view.Next;deposit=view.Deposit;use=view.Use;
            // These buttons reuse prefab labels. Their current action already supplies localized text.
            BindActionLabel(use);
            BindActionLabel(deposit);
            scrollbar=view.Scrollbar;
            scrollbar.onValueChanged.AddListener(value=>
            {firstVisibleRow=Mathf.RoundToInt(value*Math.Max(0,(station==null?visible.Count:recipeIds.Count)-rows.Length));Refresh(container);});
            weaponPreview=view.WeaponPreview;weaponDetail=view.WeaponDetail;
            weaponDetail.resizeTextMaxSize=weaponDetail.fontSize;
            weaponDetail.resizeTextMinSize=11;
            weaponDetail.resizeTextForBestFit=true;
            description=view.Description;actionStatus=view.ActionStatus;
            view.PortraitParts=portrait.Parts;
            weaponIcons=new Image[weaponButtons.Length];
            shortcutLabels=new Text[weaponButtons.Length];
            for(int i=0;i<weaponButtons.Length;i++)
            {
                string weapon=i<weapons.Length?weapons[i]:null,slot=ItemShortcuts.Keys[i];
                weaponIcons[i]=view.WeaponIcons[i];
                var button=weaponButtons[i];
                // The old nine-sliced glow formed a bright vertical stripe in the middle.
                button.image.sprite=null;button.image.type=Image.Type.Simple;
                button.image.color=new Color(.13f,.64f,.4f,.42f);
                if(i>0)
                {
                    var rule=new GameObject("Разделитель",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
                    var rect=rule.rectTransform;
                    rect.SetParent(button.transform,false);
                    rect.anchorMin=new Vector2(0,0);rect.anchorMax=new Vector2(0,1);
                    rect.sizeDelta=new Vector2(1,-4);rect.anchoredPosition=new Vector2(-1,0);
                    rule.raycastTarget=false;rule.color=new Color(0,.82f,.55f,.65f);
                }
                shortcutLabels[i]=weaponButtons[i].GetComponentInChildren<Text>(true);
                weaponButtons[i].onClick.AddListener(()=>
                {
                    var actor=session.LocalActor;
                    if(actor?.weaponInventoryVersion==1)
                    {
                        if(ItemShortcuts.Assign(actor,slot,selected,out var reason)) session.PublishActor(actor);
                        else session.ShowNotice(reason);
                        Refresh(container);
                    }
                    else if(weapon!=null) {Debug.LogWarning($"Старый инвентарь не подготовлен: actor={actor?.id}, slot={slot}. Выбор определения доступен только для диагностики.",view);equip(weapon);}
                });
            }
            for(int i=0;i<rows.Length;i++)
            {
                int index=i;
                var clicks=rows[i].gameObject.AddComponent<InventoryRowClick>();
                clicks.ReadItem=()=>station==null && rows[index].IsInteractable()?ids[index]:null;
                clicks.Activate=()=>
                {
                    if(station==null && selected==ids[index] && use.isActiveAndEnabled && use.IsInteractable())
                        use.onClick.Invoke();
                };
                rows[i].onClick.AddListener(()=>
                {
                    if(station==null) selected=ids[index];else selectedRecipe=ids[index];
                    Refresh(container);
                });
            }
            previous.onClick.AddListener(()=>Scroll(-rows.Length));next.onClick.AddListener(()=>Scroll(rows.Length));
            view.ScrollRows+=Scroll;
            use.onClick.AddListener(()=>
            {
                if(station!=null) SubmitCraft();
                else if(selected!=null) Actions().ActivateItem(selected,toggleEquipped:true);
                Refresh(container);
            });
            deposit.onClick.AddListener(()=>
            {
                if(station!=null)SubmitCraft(secondary:true);
                else if(container!=null && selected!=null)session.Deposits.Request(container.id,selected,quantity());
                Refresh(container);
            });
            session.Deposits.Reconciled+=()=>Refresh(container);
        }
        private static void BindActionLabel(Button button)
        {
            var label=button.GetComponentInChildren<Text>(true);
            LocalizedUiText.Bind(label,()=>label.text);
        }
        private void Scroll(int rowsToMove)
        {
            if(Information.Active){Information.Scroll(rowsToMove);return;}
            if(status.Active){status.Scroll(rowsToMove);return;}
            firstVisibleRow+=rowsToMove;Refresh(container);
        }
        public void RefreshEffects()=>status.RefreshEffects();
        public void OpenNote(string id)
        {
            EndCrafting();
            CloseStatus();
            view.Items.SetActive(false);
            portrait.Refresh(null);
            Information.Open(3,id);
            Refresh(container);
        }

        internal void OpenPage(PipShortcut target)
        {
            if(station!=null)return;
            if(target==PipShortcut.Items)CloseStatus();
            else if(target is PipShortcut.Map or PipShortcut.Quests)
            {
                CloseStatus();view.Items.SetActive(false);portrait.Refresh(null);
                Information.Open(target==PipShortcut.Map?0:1);
            }
            else
            {
                Information.Close();
                view.Items.SetActive(false);
                var rect=(RectTransform)view.Portrait.transform;
                rect.anchoredPosition=new Vector2(102,-111);rect.sizeDelta=new Vector2(232,294);
                status.Open(target switch
                {
                    PipShortcut.Status=>CharacterStatusPanel.Page.Overview,
                    PipShortcut.Skills=>CharacterStatusPanel.Page.Skills,
                    PipShortcut.Health=>CharacterStatusPanel.Page.Health,
                    _=>throw new ArgumentOutOfRangeException(nameof(target))
                });
            }
            Refresh(container);
        }

        public void CloseStatus()
        {
            if(!status.Active && !Information.Active)return;
            Information.Close();
            status.Close();
            var rect=(RectTransform)view.Portrait.transform;
            rect.anchoredPosition=portraitPosition;rect.sizeDelta=portraitSize;
            view.Items.SetActive(true);
        }

        private int PrepareCraftingList()
        {
            int count=recipeIds.Count,last=Math.Max(0,count-rows.Length);
            firstVisibleRow=Mathf.Clamp(firstVisibleRow,0,last);
            scrollbar.gameObject.SetActive(last>0);
            scrollbar.size=Mathf.Min(1,rows.Length/(float)Math.Max(1,count));
            scrollbar.SetValueWithoutNotify(last>0?firstVisibleRow/(float)last:0);
            previous.interactable=firstVisibleRow>0;next.interactable=firstVisibleRow<last;
            foreach(var button in weaponButtons) button.gameObject.SetActive(false);
            weaponPreview.gameObject.SetActive(false);weaponDetail.gameObject.SetActive(false);
            detailIcon.gameObject.SetActive(false);deposit.gameObject.SetActive(false);
            portrait.Refresh(null);
            return count;
        }

        private static string ProgressionSkillName(string id)
            => GameLocalization.Text($"eff:{id}[0]/n[0]",id,nameof(PersonalInventoryPanel));

        public void Refresh(InventorySource destination)
        {
            container=destination;var actor=session.LocalActor;
            bool crafting=station!=null && actor!=null && actor.level==station.level && (!station.Portable || station.HasKit(actor));
            if(!crafting)EndCrafting();
            RefreshDevice(actor,crafting);
            if(Information.Active){Information.Refresh();return;}
            if(status.Active)
            {
                status.Refresh();
                return;
            }
            SetColumns(crafting);
            RefreshCategories(crafting);
            if(crafting){RefreshCrafting(actor);return;}
            if(actor!=null && actor.weaponInventoryVersion!=1 && legacyActors.Add(actor.id))
                Debug.LogWarning($"Личный инвентарь показывает диагностические определения: actor={actor.id}, inventoryVersion={actor.weaponInventoryVersion}. Для назначений любых предметов требуется миграция экземпляров.");
            visible.Clear();
            if(actor!=null) foreach(var item in actor.inventory) if(filter.Includes(item,category)) visible.Add(item);
            int count=visible.Count;
            if(!visible.Exists(item=>item.id==selected)) selected=null;
            for(int i=0;i<categories.Length;i++) OriginalButtonStyle.SetSelected(categories[i],i==(int)category);
            if(actor==null) container=null;
            for(int i=0;i<weaponButtons.Length;i++)
            {
                weaponButtons[i].gameObject.SetActive(true);
                bool instances=actor?.weaponInventoryVersion==1;
                var chosenItem=InventoryStacks.Find(actor,selected);
                string legacy=i<weapons.Length?weapons[i]:null;
                var assigned=ItemShortcuts.Get(actor,ItemShortcuts.Keys[i]);
                if(instances && assigned!=null)hotkeys[assigned.id]=shortcutLabels[i].text;
                OriginalButtonStyle.SetSelected(weaponButtons[i],instances?chosenItem!=null && assigned?.id==selected:legacy!=null && actor?.weapon==legacy);
                weaponButtons[i].interactable=actor is {down:false} && (instances?chosenItem!=null:legacy!=null);
                artwork.Set(weaponIcons[i],instances?assigned?.definition:legacy);
            }
            firstVisibleRow=Mathf.Clamp(firstVisibleRow,0,Math.Max(0,count-rows.Length));
            scrollbar.gameObject.SetActive(count>rows.Length);
            scrollbar.size=count==0?1:Mathf.Min(1,rows.Length/(float)count);
            scrollbar.SetValueWithoutNotify(count>rows.Length?firstVisibleRow/(float)(count-rows.Length):0);
            previous.interactable=firstVisibleRow>0;next.interactable=firstVisibleRow+rows.Length<count;
            var chosen=InventoryStacks.Find(actor,selected);
            if(chosen==null) selected=null;
            for(int i=0;i<rows.Length;i++)
            {
                int index=firstVisibleRow+i;var item=index<count?visible[index]:null;ids[i]=item?.id;
                rows[i].gameObject.SetActive(item!=null);
                int available=item==null?0:InventoryAvailability.Count(actor,item);
                artwork.Set(icons[i],item?.definition);
                FillColumns(i,item);
                string quantityText=item?.weaponState==null?$" × {item?.count}":WeaponCatalog.Get(item.definition).magazineSize>0?
                    $" · {item.weaponState.rounds}/{WeaponCatalog.Get(item.definition).magazineSize}":"";
                SetRowLabel(i,item?.id==selected && item!=null?"› ":"",item==null?"":itemName(item.definition)+LiftAccess.Label(item),item==null?"":quantityText+
                    (CosmeticEquipment.IsEquipped(actor,item.id)?GameLocalization.Ui("source.PersonalInventoryPanel.a6abe77607ca99cf"):"")+(available<item.count?GameLocalization.Ui("source.PersonalInventoryPanel.23a4454e13c00fc1",available):""),item?.id);
                rows[i].interactable=item!=null;
                OriginalButtonStyle.SetSelected(rows[i],item!=null && item.id==selected);
            }
            int availableChosen=chosen==null?0:InventoryAvailability.Count(actor,chosen);
            artwork.Set(detailIcon,chosen?.definition);
            int amount=quantity()==0?availableChosen:quantity();
            string rejection=container==null?GameLocalization.Ui("source.PersonalInventoryPanel.63b546a7df5d2c8f"):
                session.Rules.Deposit.AccessRejection(new LootAccessContext(actor,container));
            if(rejection==null && chosen!=null && amount>0) rejection=session.Rules.Deposit.Rejection(new DepositContext(actor,container,chosen,amount));
            bool paused=actor!=null && session.Pause.IsPaused(actor.level);
            deposit.interactable=chosen!=null && availableChosen>=amount && amount>0 && rejection==null && !paused;
            bool weaponSelected=WeaponInventory.IsEquippable(chosen) && actor.weaponInventoryVersion==1;
            detailIcon.gameObject.SetActive(!weaponSelected);
            weaponPreview.gameObject.SetActive(weaponSelected);weaponDetail.gameObject.SetActive(weaponSelected);
            portrait.Refresh(weaponSelected?null:actor);
            foreach(var control in new[]{use,deposit,previous,next}) control.gameObject.SetActive(true);
            actionStatus.gameObject.SetActive(true);
            string weaponInfo=null;
            if(weaponSelected)
            {
                artwork.Set(weaponPreview,chosen.definition);
                weaponInfo=WeaponDescription(actor,chosen.definition,chosen);
                weaponDetail.text=itemName(chosen.definition)+"\n"+weaponInfo;
            }
            var availability=chosen==null?default:Actions().GetAvailability(chosen.id,toggleEquipped:true);
            use.interactable=availability.Enabled;
            use.GetComponentInChildren<Text>().text=availability.Caption??GameLocalization.Ui("source.PersonalInventoryPanel.2c3624a41884a7c0");
            foreach(var button in new[]{use,deposit,previous,next})
                button.GetComponentInChildren<Text>().color=button.interactable?new Color(.65f,1,.75f):new Color(.3f,.4f,.34f);
            string details;
            if(chosen==null)
                details=count==0?GameLocalization.Ui("source.PersonalInventoryPanel.23635c01e24c578a"):
                    GameLocalization.Ui("source.PersonalInventoryPanel.4f52a82c66323c54");
            else
            {
                details=GameLocalization.Ui("source.PersonalInventoryPanel.81b1a4476c523547",
                    itemName(chosen.definition)+LiftAccess.Label(chosen),chosen.count,availableChosen);
                if(weaponSelected)details+=weaponInfo;
                else
                {
                    if(MineRules.PlacedWeapon(chosen.definition)!=null)
                        details+=GameLocalization.Ui("source.PersonalInventoryPanel.d8b9a22d810305a6",keys.Label(PlayerBinding.Grenade));
                    details+=itemText.Description(chosen.definition,"PersonalInventoryPanel: actor="+actor.id+", item="+chosen.id,actor.progression,keys);
                    details+=ArmorProtectionDescription.For(chosen.definition,chosen.armorGrade);
                }
            }
            description.SetText(details,actor?.id,chosen?.id,!weaponSelected);
            actionStatus.text=session.Deposits.Pending?GameLocalization.Ui("source.PersonalInventoryPanel.eb621b0e1b01469a"):chosen==null?"":
                availability.Rejection??(container==null?"":rejection??"");
            deposit.GetComponentInChildren<Text>().text=quantity()==0?GameLocalization.Ui("source.PersonalInventoryPanel.159752b94355b811"):GameLocalization.Ui("source.PersonalInventoryPanel.4373729eb0bafee9");
        }
        // Fit only changed row text/layout. Refresh itself never repeats font generation
        // for an unchanged row; quantity and equipped status remain visible if a mod name is shortened.
        private void SetRowLabel(int index,string prefix,string name,string suffix,string item)
        {
            if(name==null || item!=null && string.IsNullOrWhiteSpace(name))
                throw new InvalidOperationException($"Личный инвентарь: отсутствует название строки {rows[index].name}, actor={session.LocalActor?.id}, item={item}.");
            name=name.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
            var label=rowLabels[index];var size=label.rectTransform.rect.size;float units=label.pixelsPerUnit;
            string full=prefix+name+suffix;
            if(rowText[index]==full && rowLabelSizes[index]==size && rowPixelUnits[index]==units &&
                rowMeasuredFonts[index]==label.font) return;
            if(!float.IsFinite(size.x) || !float.IsFinite(size.y) || size.x<=0 || size.y<=0 || !float.IsFinite(units) || units<=0)
                throw new InvalidOperationException($"Личный инвентарь: неверные размеры строки {rows[index].name}, actor={session.LocalActor?.id}, item={item}, size={size}, pixelsPerUnit={units}.");
            // Temporarily span the secondary columns for long availability or equipment labels.
            if(station==null && !Fits(prefix+"…"+suffix,MinimumRowFontSize))
            {
                label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,368);
                size=label.rectTransform.rect.size;
                Device.Condition[index].text=Device.Ammo[index].text="";
            }
            int font=rowFontSizes[index];
            while(font>MinimumRowFontSize && !Fits(full,font)) font--;
            string display=full;
            if(!Fits(full,font))
            {
                if(!Fits(prefix+"…"+suffix,font))
                    throw new InvalidOperationException($"Личный инвентарь: количество и состояние не помещаются в строку {rows[index].name}, actor={session.LocalActor?.id}, item={item}, size={size}, font={font}.");
                var elements=StringInfo.ParseCombiningCharacters(name);int low=0,high=elements.Length;
                while(low<high)
                {
                    int middle=(low+high+1)/2;int length=middle==elements.Length?name.Length:elements[middle];
                    if(Fits(prefix+name.Substring(0,length)+"…"+suffix,font)) low=middle;else high=middle-1;
                }
                int keep=low==elements.Length?name.Length:elements[low];
                display=prefix+name.Substring(0,keep)+"…"+suffix;
                string key=session.LocalActor?.id+"/"+item+"/"+full+"/"+size;
                if(shortenedRows.Add(key)) Debug.LogWarning($"Длинное название сокращено только в строке инвентаря: actor={session.LocalActor?.id}, item={item}, row={rows[index].name}, size={size}, font={font}, name={name}. Полное название доступно в описании справа.");
            }
            label.fontSize=font;label.text=display;
            rowText[index]=full;rowLabelSizes[index]=size;rowPixelUnits[index]=label.pixelsPerUnit;
            rowMeasuredFonts[index]=label.font;
            bool Fits(string text,int fontSize)
            {
                float candidateUnits=label.canvas==null || label.font.dynamic?units:
                    label.font.fontSize>0?label.font.fontSize/(float)fontSize:1;
                var settings=label.GetGenerationSettings(Vector2.zero);
                settings.fontSize=label.font.dynamic?fontSize:0;settings.scaleFactor=candidateUnits;
                return label.cachedTextGeneratorForLayout.GetPreferredWidth(text,settings)/candidateUnits<=size.x-.5f &&
                    label.cachedTextGeneratorForLayout.GetPreferredHeight(text,settings)/candidateUnits<=size.y;
            }
        }
        private ItemShortcutActions Actions()=>itemActions?.Invoke()??throw new InvalidOperationException(
            $"Личный инвентарь: не подключён общий обработчик действий, actor={session.LocalActor?.id}, item={selected}. Настройте PrototypeHud.ConfigureItemActions.");
        private string WeaponDescription(ActorState actor,string weaponId,ItemStack owned)
        {
            var definition=WeaponCatalog.Get(weaponId);
            string resource=WeaponCatalog.IsGrenade(weaponId)
                ?GameLocalization.Ui("source.PersonalInventoryPanel.9bee75cb92184bc9",owned?.count??1)
                :definition.magazineSize>0
                    ?GameLocalization.Ui("source.PersonalInventoryPanel.87c26a8603a3dc99",owned==null?0:owned.weaponState.rounds,definition.magazineSize)
                    :definition.meleeMotion is {Length:>0}?GameLocalization.Ui("source.PersonalInventoryPanel.e0d367842b23fd7e"):"";
            var variant=AmmoVariants.Find(owned?.weaponState?.SelectedVariant);
            float damage=session.Rules.Damage.Calculate(weaponId,0);
            float blast=string.IsNullOrEmpty(definition.impactBlast)?0:session.Rules.Damage.Calculate(definition.impactBlast,0);
            var catalog=ProgressionCatalog.Original;
            if(!definition.IsGrenade || definition.explosive)
            {
                if(definition.projectileSpeed>0 && (damage>0 || blast==0)) damage+=catalog.WeaponFlatDamageBonus(actor.progression,weaponId)??0f;
                float scale=catalog.ActorWeaponMultiplier(actor,weaponId)*(variant?.damage??1);
                // Launchers with no direct hit damage deal their damage through the blast alone.
                if(damage==0 && blast>0)
                {
                    damage=blast;
                    blast=0;
                }
                damage*=scale;
                if(blast>0)resource+=DamageTypes.Name(DamageTypes.Explosion)+" · "+(blast*scale).ToString("0.##")+"\n";
                if(variant!=null)resource+=itemName(variant.id)+"\n";
            }
            if(!float.IsFinite(damage) || damage<0)
                throw new InvalidOperationException($"Некорректный урон в описании оружия {weaponId}: {damage}.");
            var requirements=new System.Text.StringBuilder();
            foreach(var requirement in catalog.WeaponRankRequirements(actor.progression,weaponId))
            {
                string label=requirement.id=="level"
                    ?GameLocalization.Original("pip:level[0]/n[0]")
                    :ProgressionSkillName(requirement.id);
                requirements.Append(label).Append(" · ").Append(requirement.current).Append('/').Append(requirement.required).Append('\n');
            }
            string rejection=catalog.WeaponRequirementRejection(actor.progression,weaponId,nameof(PersonalInventoryPanel));
            if(rejection!=null) requirements.AppendLine(rejection);
            string stats=GameLocalization.Ui("source.PersonalInventoryPanel.e1e4a78334833074",
                damage,DamageTypes.Name(variant?.type??definition.damageType),definition.cooldown)+
                resource+requirements.ToString();
            if(owned==null)return stats;
            string choice=!HeldItemSelection.HasSelection(actor) && actor.equippedWeaponItem==owned.id
                ?GameLocalization.Ui("source.PersonalInventoryPanel.11d62cb340edf8ca")
                :GameLocalization.Ui("source.PersonalInventoryPanel.085a6c05c8f4afda");
            return stats+GameLocalization.Ui("source.PersonalInventoryPanel.25780ed7a4264f96",choice);
        }

    }
}

