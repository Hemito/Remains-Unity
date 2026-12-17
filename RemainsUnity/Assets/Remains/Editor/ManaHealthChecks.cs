using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Serialization;

namespace Remains.Editor
{
    public static class ManaHealthChecks
    {
        private static void Check(bool success,string context)
        {
            if(!success) throw new InvalidOperationException("Магическая сила: "+context);
        }

        public static void Run()
        {
            var catalog=ProgressionCatalog.Original;
            var progress=new CharacterProgression();
            Check(ManaHealth.Maximum(progress)==400 && ManaHealth.Current(progress)==400,"начальный запас.");
            progress.perks["trauma_mana"]=2;
            Check(ManaHealth.Current(progress)==200,"загрузка старого профиля.");
            for(int i=1;i<=30;i++)
                Check(catalog.TryDrinkProgressionPotion(progress,"item:potMP") && ManaHealth.Current(progress)==200+i*10,
                    $"сохранение доли при росте запаса, ранг {i}.");
            Check(!catalog.TryDrinkProgressionPotion(progress,"potMP") && ManaHealth.Maximum(progress)==1000,"предел роста.");
            ManaHealth.Spend(progress,250);
            Check(progress.perks["trauma_mana"]==3,"четверть запаса.");
            ManaHealth.Spend(progress,251);
            Check(ProgressionCatalog.MagicBlockedByTrauma(progress) && ManaHealth.Current(progress)==0,"выгорание.");

            var world=new WorldState();
            var actor=new ActorState {id="mage",level="factory:0",player=true,connected=true,mana=27,progression=progress};
            world.actors.Add(actor);
            var random=new Random(31);
            foreach(var (id,amount) in new[]{("potm1",200),("potm2",400),("potm3",800),("sparklecola",40),("radcola",100),("potion_mage",300)})
            {
                string key="item:"+id;
                ManaHealth.Spend(actor.progression,1000);
                var stack=InventoryStacks.Add(actor,SharedInventory.Create(key,2));
                Check(ManaHealth.Dose(id)==amount && ManaHealth.Dose(key)==amount && ProgressionCatalog.IsProgressionPotion(key),key);
                Check(ProgressionItemUse.TryCommit(world,actor,stack,key,random) &&
                    !ProgressionItemUse.TryCommit(world,actor,stack,key,random) && stack.count==1,key+" должен списываться один раз.");
                Check(ManaHealth.Current(actor.progression)==amount && actor.mana==27 &&
                    !ProgressionCatalog.MagicBlockedByTrauma(actor.progression),key+" должен лечить только долговременный запас.");
                if(id=="radcola") Check(Math.Abs(actor.radiation-33*catalog.MedicineFactor(actor.progression))<.001f,key+" доза радиации.");
                if(id=="potion_mage") Check(actor.progression.stimulants?.effects.Count>0,"пропал временный эффект зелья.");
            }
            ManaHealth.Restore(actor.progression,1000);
            Check(!actor.progression.perks.ContainsKey("trauma_mana") && !catalog.TryDrinkProgressionPotion(actor.progression,"potm1"),
                "лишний расход при полном запасе.");
            InventoryStacks.Add(actor,SharedInventory.Create("item:impl_mrech",1));
            ManaHealth.Spend(actor.progression,1000);
            actor.staminaCombatLevel=actor.level;
            actor.staminaCombatUntil=10;
            Check(ManaHealth.Current(actor.progression)==1 && !ManaHealth.Regenerate(actor,2,9),"защита имплантата в бою.");
            Check(ManaHealth.Regenerate(actor,1,10) && ManaHealth.Current(actor.progression)==10 &&
                ManaHealth.Regenerate(actor,100,11) && ManaHealth.Current(actor.progression)==200,"предел восстановления.");
            var saved=StateJson.Copy(actor);
            ManaHealth.OwnerSpend(actor,15);
            ManaHealth.ApplyExertion(saved,actor.magicExertion);
            ManaHealth.Restore(saved.progression,40);
            ManaHealth.ApplyExertion(saved,actor.magicExertion);
            Check(ManaHealth.Current(saved.progression)==225 && ManaHealth.Current(actor.progression)==185,
                "повтор передачи расхода или откат лечения после загрузки.");
            var flyer=new ActorState {id="flight",player=true,progression=new CharacterProgression {perks={["selflevit"]=1}}};
            Check(MovementMagic.Hover(flyer,new RoomLayout(),0,1) && flyer.mana==85 && ManaHealth.Current(flyer.progression)==397,
                "расход при левитации.");
            Check(!MovementMagic.Hover(flyer,new RoomLayout {levitationDisabled=true},0,1) && flyer.magicExertion==3,
                "расход при запрещённой левитации.");
            var other=StateJson.Copy(flyer.progression);
            ManaHealth.Spend(flyer.progression,397);
            other.skills["tele"]=1;
            Check(flyer.progression.AcceptRankAdvance(other) && ProgressionCatalog.MagicBlockedByTrauma(flyer.progression),
                "запоздалое подтверждение навыка отменило выгорание.");
        }
    }
}
