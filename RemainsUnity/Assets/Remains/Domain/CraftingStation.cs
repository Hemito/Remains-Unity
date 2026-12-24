using System;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable]
    public sealed class CraftingStation
    {
        public string id,kind,level;
        public float x,y,width,height;
        public Rect Bounds=>new(x-width*.5f,y,width,height);
        public const string Zambezi="vendor_zebr",ZambeziLevel="covert";
        public static string VendorLevel(string vendor)=>vendor switch
        {
            CampDialogue.Armourer or CampDialogue.Doctor or CampDialogue.Mechanic or CampDialogue.Demolitions or
            CampDialogue.Gunsmith or CampDialogue.Mage=>"hub",
            RangerOrders.Vendor=>RangerOrders.Level,
            Zambezi=>ZambeziLevel,
            CampRooms.Maps or CampRooms.Cook or CampRooms.Bartender=>CampRooms.Bar,
            _=>null
        };
        public bool RangerShop=>kind==RangerOrders.Vendor && CampaignShop;
        internal bool OffersPage(TradePage page)=>!CampaignShop || page==TradePage.Buy ||
            page==TradePage.Orders && kind is not (CampRooms.Maps or CampRooms.Cook);
        public bool CampaignShop=>level!=null && VendorLevel(kind)==level;
        public string Title=>CampaignShop?kind switch
        {
            CampDialogue.Gunsmith=>Content.GameLocalization.Original("unit:vendor_weapon[0]/n[0]"),
            CampDialogue.Mage=>Content.GameLocalization.Original("unit:vendor_mage[0]/n[0]"),
            CampDialogue.Demolitions=>Content.GameLocalization.Original("unit:vendor_expl[0]/n[0]"),
            CampDialogue.Mechanic=>Content.GameLocalization.Original("unit:vendor_mech[0]/n[0]"),
            CampDialogue.Doctor=>Content.GameLocalization.Original("unit:vendor_medic[0]/n[0]"),
            CampDialogue.Armourer=>Content.GameLocalization.Original("unit:vendor_armor[0]/n[0]"),
            CampRooms.Maps=>Content.GameLocalization.Original("unit:vendor_maps[0]/n[0]"),
            CampRooms.Cook=>Content.GameLocalization.Original("unit:vendor_cook[0]/n[0]"),
            CampRooms.Bartender=>Content.GameLocalization.Original("unit:vendor_bar[0]/n[0]"),
            RangerOrders.Vendor=>Content.GameLocalization.Original("unit:vendor_sr[0]/n[0]"),
            Zambezi=>Content.GameLocalization.Original("unit:vendor_zebr[0]/n[0]"),
            _=>throw new InvalidOperationException("Неизвестный торговец "+kind)
        }:Portable?Content.ItemTextCatalog.Load().Name("item:"+kind,nameof(CraftingStation)):TitleFor(kind);
        public bool Portable=>PortableKind(kind)!=null;
        public bool CanRepair=>kind is "work" or "mworkbench";
        public const string PortablePrefix="portable:";
        public static string PortableKind(string definition)=>definition switch
        {
            "item:mworkbench" or "mworkbench"=>"mworkbench",
            "item:mworkexpl" or "mworkexpl"=>"mworkexpl",
            "item:mworklab" or "mworklab"=>"mworklab",
            _=>null
        };
        public static CraftingStation ForKit(string definition,string level)
        {
            string kind=PortableKind(definition);
            return kind==null?null:new CraftingStation{id=PortablePrefix+kind,kind=kind,level=level};
        }
        public bool HasKit(ActorState actor)=>Portable && actor.level==level && InventoryJournal.Count(actor,"item:"+kind,kind)>0;
        public static CraftingStation Resolve(WorldState world,ActorState actor,RoomLayout room,string stationId)
        {
            if(string.IsNullOrEmpty(stationId) || room==null)return null;
            if(!stationId.StartsWith(PortablePrefix,StringComparison.Ordinal))return Array.Find(room.stations,s=>s.id==stationId);
            var kit=ForKit(stationId.Substring(PortablePrefix.Length),actor.level);
            return kit!=null && kit.id==stationId && kit.HasKit(actor) && !world.IsTargeted(actor)?kit:null;
        }
        public static string TitleFor(string kind)=>kind==AutoDoc.Machine?
            Content.GameLocalization.UiText("items.autodoc","АвтоДок",nameof(CraftingStation)):Content.GameLocalization.Text("obj:"+kind+"[0]/n[0]",kind switch
        {
            "work"=>"Верстак","himlab"=>"Лабораторный стол","stove"=>"Плита",
            _=>throw new InvalidOperationException("Неизвестный тип станции "+kind)
        },nameof(CraftingStation));
        public static bool Supports(string type)=>type is "remains:obj:work" or "remains:obj:himlab" or "remains:obj:stove";
        public bool Accessible(ActorState actor,RoomLayout room)
        {
            if(actor==null || actor.level!=level || actor.down || actor.health<=0 || room==null) return false;
            if(Portable)return HasKit(actor);
            var start=actor.BodyPosition+Vector2.up*.55f;
            return (start-Bounds.center).sqrMagnitude<=4 && RoomVisibility.Clear(room,start,Bounds.center);
        }
    }
}
