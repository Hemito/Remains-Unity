using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Remains.Content;
using Remains.Domain;

namespace Remains.Gameplay
{
    // Invent.itemsId is a separate selection, independent of the weapon and the numbered slots.
    public sealed class QuickConsumables
    {
        private readonly Dictionary<string,int> order=new(StringComparer.Ordinal);
        private readonly HashSet<string> potions=new(StringComparer.Ordinal);
        private string actorId;
        private readonly int count;
        private int current=-1;

        public QuickConsumables(ExportedContentCatalog catalog)
        {
            int index=0;
            foreach(var item in catalog.items)
            {
                if(item.category!="item")continue;
                var xml=XElement.Parse(item.rawXml);
                if((int?)xml.Attribute("us")>=2)
                {
                    order.Add(item.key,index);
                    order.Add(item.sourceId,index++);
                }
                if((string)xml.Attribute("heal")=="mana")
                {
                    potions.Add(item.key);potions.Add(item.sourceId);
                }
            }
            count=index;
        }

        public ItemStack Select(ActorState actor,int direction)
        {
            if(actorId!=actor.id){actorId=actor.id;current=-1;}
            int next=int.MaxValue;
            ItemStack choice=null;
            foreach(var item in actor.inventory)
            {
                if(!order.TryGetValue(item.definition,out int index) || InventoryAvailability.Count(actor,item)<=0)continue;
                if(direction==0)
                {
                    if(index==current)return item;
                    continue;
                }
                int distance=direction>0?index-current:(current<0?count:current)-index;
                if(distance<=0)distance+=count;
                if(distance>=next)continue;
                next=distance;choice=item;
            }
            if(choice!=null)current=order[choice.definition];
            return choice;
        }

        public ItemStack ManaPotion(ActorState actor)
        {
            if(actor.progression==null)return null;
            float missing=ManaHealth.Maximum(actor.progression)-ManaHealth.Current(actor.progression);
            if(missing<1)return null;
            float best=float.PositiveInfinity;
            ItemStack choice=null;
            foreach(var item in actor.inventory)
            {
                if(!potions.Contains(item.definition) || InventoryAvailability.Count(actor,item)<=0)continue;
                float distance=Math.Abs(ManaHealth.Dose(item.definition)-missing);
                if(distance<best || distance==best && order[item.definition]<order[choice.definition])
                {choice=item;best=distance;}
            }
            return choice;
        }
    }
}
