using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // The clinic and shops have no generated FactoryLevelRoot. A template marker
    // defines both the sprite origin and the interaction rectangle.
    internal sealed class CampResidents
    {
        private readonly Dictionary<string,FactoryPanel> panels=new();
        private readonly HashSet<string> reversed=new();
        internal CraftingStation Clinic {get;}
        internal readonly List<CraftingStation> Shops=new();
        internal IEnumerable<FactoryPanel> Panels=>panels.Values;
        internal FactoryPanel Find(string id)=>panels.TryGetValue(id,out var panel)?panel:null;
        internal static CampResidents Load(WorldState world)=>
            RoomAuthoring.Load("hub",world).GetComponent<HubTemplateLevel>().Residents;

        internal CampResidents(HubTemplateLevel hub)
        {
            var room=hub.Camp;
            float cell=(float)room.Cell;
            var speakers=new HashSet<string>();
            foreach(var marker in room.Objects)
            {
                if(marker.Type is not ("remains:obj:doctor" or "remains:obj:vendor") ||
                    !marker.Params.TryGetValue("npc",out string speaker) ||
                    (!CampDialogue.Contact(speaker) && speaker!=AutoDoc.Machine))continue;
                if(!speakers.Add(speaker) || marker.Params.ContainsKey("trig") || marker.Params.ContainsKey("invis"))
                    throw new InvalidOperationException($"Лагерь, неоднозначное размещение {speaker}, {marker.Code}.");
                var shape=hub.Definitions.Require(marker.Type,marker.Id);
                float x=(RoomSpriteLayout.ObjectCellX(room,marker,shape,false)+shape.ObjectSize*.5f)*cell;
                var area=new Rect(x-cell,marker.Y*cell,2*cell,2*cell);
                string key="hub:resident:"+marker.Code;
                if(speaker==AutoDoc.Machine || CraftingStation.VendorLevel(speaker)=="hub")
                {
                    var station=new CraftingStation{id=key,kind=speaker,level="hub",
                        x=x,y=area.yMin,width=area.width,height=area.height};
                    if(speaker==AutoDoc.Machine){Clinic=station;continue;}
                    Shops.Add(station);
                }
                panels.Add(key,FactoryPanel.ForConversation(key,"hub",area,speaker));
                if(marker.Params.TryGetValue("turn",out var side) && side=="-1")reversed.Add(key);
            }
            if(Clinic==null)throw new InvalidOperationException($"Лагерь, нет отметки {AutoDoc.Machine} в {room.Template}.");
            if(panels.Count!=6)throw new InvalidOperationException($"Лагерь, ожидалось 6 постоянных собеседников, найдены {string.Join(", ",speakers)}.");
        }

        internal void Place(Transform parent)
        {
            PlaceAt(Clinic.id,Clinic.kind,Clinic.Bounds);
            foreach(var point in panels.Values)PlaceAt(point.id,point.Dialogue,point.area);

            void PlaceAt(string id,string speaker,Rect area)
            {
                var prefab=CampaignCast.Portrait(speaker);
                if(prefab==null || prefab.sprite==null)
                    throw new InvalidOperationException($"Лагерь, нет изображения {speaker} для {id}.");
                var view=UnityEngine.Object.Instantiate(prefab,parent,false);
                view.name=id;
                view.transform.localPosition=new Vector2(area.center.x,area.yMin);
                view.flipX=reversed.Contains(id);
            }
        }
    }
}
