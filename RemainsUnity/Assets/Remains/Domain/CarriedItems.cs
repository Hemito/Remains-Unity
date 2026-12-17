using System;
using System.Collections.Generic;
using Remains.Content;

namespace Remains.Domain
{
    // Derived only from the holder's inventory. No replicated or saved copy of the bonuses.
    internal sealed class CarriedItems
    {
        private List<ItemStack> inventory;
        private int size=-1;
        private readonly HashSet<string> applied=new(StringComparer.Ordinal);
        private readonly Dictionary<string,float> flat=new(StringComparer.Ordinal),scales=new(StringComparer.Ordinal);

        internal static void Bind(ActorState actor,bool changed=false)
        {
            if(!actor.player || actor.progression==null || actor.inventory==null)return;
            var cache=actor.progression.carried??=new CarriedItems();
            if(!changed && cache.inventory==actor.inventory)return;
            cache.inventory=actor.inventory;
            cache.size=-1;
        }

        private float Value(string key,bool scale)
        {
            // Counts stay positive. Removing the last instance removes the stack.
            // Exchanges and network reconciliation replace the whole list.
            if(size!=inventory.Count)
            {
                flat.Clear();scales.Clear();applied.Clear();
                foreach(var item in inventory)
                {
                    var effect=CarriedItemCatalog.Original.Find(item.definition);
                    if(effect==null || item.count<=0 || !applied.Add(effect.id))continue;
                    foreach(var bonus in effect.bonuses)
                        if(bonus.scale)scales[bonus.key]=scales.GetValueOrDefault(bonus.key,1f)*bonus.value;
                        else flat[bonus.key]=flat.GetValueOrDefault(bonus.key)+bonus.value;
                }
                size=inventory.Count;
            }
            return scale?scales.GetValueOrDefault(key,1f):flat.GetValueOrDefault(key);
        }

        internal static float Bonus(CharacterProgression p,string key)=>p?.carried?.Value(key,false)??0;
        internal static float Factor(CharacterProgression p,string key)=>p?.carried?.Value(key,true)??1;

        internal static bool Regenerate(ActorState actor,float seconds,double levelTime)
        {
            float rate=Bonus(actor.progression,"regenFew")*30;
            if(rate<=0 || actor.down || actor.health<=0 || seconds<=0 || PlayerStamina.InCombat(actor,levelTime))return false;
            float limit=Math.Min(PlayerRadiation.HealthLimit(actor,out float full),full*Bonus(actor.progression,"regenMax"));
            if(actor.health>=limit)return false;
            actor.health=Math.Min(limit,actor.health+seconds*rate);
            return true;
        }
    }

    internal static class ItemModifiers
    {
        internal static float Add(CharacterProgression p,string key)=>Stimulants.Add(p,key)+CarriedItems.Bonus(p,key);
        internal static float Scale(CharacterProgression p,string key)=>Stimulants.Scale(p,key)*CarriedItems.Factor(p,key);
    }
}
