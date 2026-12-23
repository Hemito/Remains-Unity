using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // GameData.vse. Время в тактах Script.step. Первые четыре команды
    // удерживают чёрный экран, последняя перед репликой сбрасывает затемнение.
    internal static class GraveOpening
    {
        internal const string Level="grave",Dialogue="dialEnd0",Uniform="armor.pip",Reward="armor.ali";
        internal const int Message=5,Dress=74,Turn=75,Reveal=76,Clear=166,FirstLine=167;

        internal static CampaignMeeting Active(CampaignState state,ActorState actor)=>
            actor is {level:Level,player:true,down:false,health:>0}?CampaignMeeting.Find(state,Level):null;

        internal static int Next(int tick)=>tick switch
        {
            0=>Dress,Dress=>Turn,Turn=>FirstLine,
            _=>throw new InvalidOperationException("Неизвестный такт сцены на кладбище "+tick)
        };

        internal static bool Valid(CampaignState state,int tick)=>
            (tick is 0 or Dress or Turn or FirstLine) && state.conversations.Contains("dialFB9") &&
            state.Done(CampaignStorm.Battle,4) && !state.completed.Contains(CampaignStorm.Battle);

        internal static int Tick(CampaignMeeting scene,double now)
        {
            if(!double.IsFinite(now))throw new InvalidOperationException("Не заданы часы кладбища.");
            // Не открывать сцену до получения авторитетной смены одежды и поворота.
            int limit=scene.tick<Turn?Turn:Message+250;
            return (int)Math.Clamp(Math.Floor((now-scene.started)*30+1e-7),scene.tick,limit);
        }

        internal static float Darkness(int tick)=>tick>=Clear?0:Math.Clamp(1000-(tick-Reveal+1)*11,0,1000)/1000f;

        internal static void DressVisitor(WorldState world,string visitor)
        {
            var actor=world.Find(visitor);
            if(actor is not {level:Level,player:true,connected:true,down:false,health:>0})return;
            // Invent выдаёт pip с самого начала. В Unity стартовый набор свободный,
            // поэтому выдаём форму при первой смене одежды, если её ещё нет.
            var uniform=actor.inventory.Find(i=>i.definition==Uniform && i.armorDurability is not <0 && InventoryAvailability.Count(actor,i)>0);
            if(uniform==null && !actor.inventory.Exists(i=>i.definition==Uniform))
            {
                uniform=InventoryStacks.Add(actor,SharedInventory.Create(Uniform,1));
                actor.revision++;
                WorldChanges.Mark(world,actor);
            }
            if(uniform==null)
            {
                Debug.LogWarning($"Кладбище, игрок {visitor}. Форма {Uniform} сломана или зарезервирована, смена одежды отменена.");
                return;
            }
            if(!CosmeticEquipment.TryEquip(actor,uniform.id,false,out string reason))
            {
                Debug.LogWarning($"Кладбище, игрок {visitor}. Не надета форма {Uniform} ({uniform.id}). {reason}");
                return;
            }
            WorldChanges.Mark(world,actor);
        }

        // Вызывает только хозяин после успешного общего подтверждения dialEnd0.
        internal static void Award(WorldState world,IEnumerable<ActorState> participants)
        {
            foreach(var actor in participants)
            {
                if(actor is not {level:Level,player:true,connected:true})continue;
                InventoryStacks.Add(actor,SharedInventory.Create(Reward,1));
                actor.revision++;
                WorldChanges.Mark(world,actor);
            }
        }
    }
}
