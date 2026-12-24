using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Runtime;
using Remains.Networking;
using UnityEngine;

namespace Remains.Editor
{
    internal static class WorkshopLoadoutChecks
    {
        const string Flight="item:potion_fly";
        static string Rifle=>OriginalWeaponIds.Runtime("pulser",0);

        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Снабжение цеха. "+detail);
        }

        static void Train(CharacterProgression progress,string skill,int points)
        {
            var catalog=ProgressionCatalog.Original;
            while(progress.SkillPointsIn(skill)<points)
                Check(catalog.IncreaseSkill(progress,skill,true),
                    $"Недостаточно очков для {skill}, нужно {points}, опыт {progress.experience}.");
        }

        // CheckResearch keeps a separate total for dialogue rewards. Apply it once before shopping,
        // along with just the four defeats recorded in this world (no kills in copied subtests).
        internal static void Prepare(WorldState world,ActorState actor,int questXp)
        {
            var progress=actor.progression;
            var catalog=ProgressionCatalog.Original;
            Check(actor.level=="hub" && progress.experience<CharacterProgression.ExperienceForNextLevel(1) &&
                progress.skillPoints==0 && progress.skills.Count==0 && !progress.perks.ContainsKey("spell_port") &&
                InventoryJournal.Count(actor,Flight)==0 && HubTrade.Caps(actor)==0,"Начальное состояние героя");
            var before=progress.experience;
            progress.AwardExperience(questXp);
            foreach(string id in new[]{CampaignKeys.Chief,CampaignProgress.AlicornBoss,CampaignProgress.Mchavi,CampaignProgress.ColdSight})
            {
                var defeated=world.Find(id);
                Check(defeated!=null && TrialProgress.IsDefeatedEnemy(defeated),"Не подтверждена победа над "+id);
                progress.AwardExperience(catalog.DefeatExperience(defeated));
            }

            // Loot stops are positioned, as in the other checks outside the walked segments.
            var inventory=new SharedInventory(world);
            void Take(ContainerState box,ItemStack item,string operation)
            {
                actor.level=box.level;
                actor.Position=box.Position;
                Check(inventory.PrepareClaim(operation,box.id,item.id,actor,out var reason),box.id+" "+reason);
                inventory.CommitGrant(world.pendingGrants.Single(g=>g.transaction==operation));
            }
            var available=world.containers.Where(c=>(c.level is "nio" or "stable" or "stable:stage:1" or "mane" or
                "mtn" or "mtn:back:1" or "canter" or "minst" or "minst:back:1" or "mbase") && c.lockLevel==0 && c.mineLevel==0 && !c.trialSealed).ToList();
            var books=available.SelectMany(c=>c.items.Where(i=>(i.definition is "item:sphera" or "item:magic" or "item:energy" or "item:lockpick") && ContainerAccess.VisibleTo(actor,i)),
                (box,item)=>(box,item)).ToList();
            var rolls=new System.Random(104);
            foreach(var pair in books)
            {
                string key=pair.item.definition;
                Take(pair.box,pair.item,"workshop-book:"+pair.item.id);
                Check(ProgressionItemUse.TryCommit(world,actor,actor.inventory.First(i=>i.definition==key),
                    "workshop-read:"+pair.item.id,rolls),"Чтение "+key);
            }
            progress=actor.progression;
            Train(progress,"barter",20);
            Train(progress,"repair",14);
            Train(progress,"energy",14);
            Train(progress,"lockpick",1);
            Check(!catalog.CanBuyPerk(progress,"spell_port"),"Ранняя телепортация");
            var funds=available.SelectMany(c=>c.items.Where(i=>i.definition=="item:bit" && ContainerAccess.VisibleTo(actor,i)),
                (box,item)=>(box,item)).OrderByDescending(pair=>pair.item.count).Take(2).ToList();
            foreach(var pair in funds)Take(pair.box,pair.item,"workshop-funds:"+pair.item.id);
            var gun=WeaponCatalog.Get(Rifle);
            var supplies=available.SelectMany(c=>c.items.Where(i=>i.definition==gun.ammo && ContainerAccess.VisibleTo(actor,i)),
                (box,item)=>(box,item)).ToList();
            foreach(var pair in supplies)
            {
                if(InventoryJournal.Count(actor,gun.ammo)>=3*gun.magazineSize)break;
                Take(pair.box,pair.item,"workshop-ammo:"+pair.item.id);
            }
            actor.level="hub";
            var hub=RoomLayout.Load(actor.level,world);
            var vendor=hub.stations.First(HubTrade.Available);
            actor.Position=new Vector2(vendor.x,vendor.y);
            int Trade(TradePage page,string item,string operation)
            {
                var offer=HubTrade.Offers(actor,page,world,vendor).Single(q=>q.id==item);
                Check(offer.allowed && HubTrade.TryCommit(world,actor,vendor,hub,offer.key,operation),
                    $"Торговля {item}, нужно {offer.caps}, есть {HubTrade.Caps(actor)}.");
                return offer.caps;
            }
            int income=Trade(TradePage.Sell,"item:bit","workshop-sell");
            vendor=hub.stations.Single(p=>p.kind==CampDialogue.Mage);
            actor.Position=new Vector2(vendor.x,vendor.y);
            int price=Trade(TradePage.Buy,Flight,"workshop-buy");
            Check(price>0 && HubTrade.Caps(actor)==income-price && InventoryJournal.Count(actor,Flight)==1,
                "Оплата зелья полёта");
            vendor=hub.stations.Single(p=>p.kind==CampDialogue.Mechanic);
            actor.Position=new Vector2(vendor.x,vendor.y);
            const string rune="item:runa";
            int toolPrice=Trade(TradePage.Buy,rune,"workshop-rune");
            const string weaponCase="canter:7,2:Hz3v2AKMaFAdftlu";
            var stash=world.containers.SingleOrDefault(c=>c.id==weaponCase);
            Check(stash!=null && stash.items.Any(i=>i.definition==Rifle && ContainerAccess.VisibleTo(actor,i)),
                $"Мир {world.worldId}, в {weaponCase} нет {Rifle}");
            actor.level=stash.level;
            actor.Position=stash.Position;
            Check(LockTools.TryContainer(world,actor,stash,RoomLayout.Load(actor.level,world),stash.lockAttempts??0,
                actor.inventory.Single(i=>i.definition==rune).id,"workshop-open") && !LockSkillRules.IsLocked(stash) &&
                InventoryJournal.Count(actor,rune)==0 && HubTrade.Caps(actor)==income-price-toolPrice,"Руна для "+stash.id);
            Take(stash,stash.items.First(i=>i.definition==Rifle && ContainerAccess.VisibleTo(actor,i)),"workshop-rifle");
            actor.level="hub";
            actor.Position=new Vector2(vendor.x,vendor.y);
            Debug.Log($"WorkshopLoadout PASS опыт {before} + {questXp} + {progress.experience-before-questXp}, уровень {progress.Level}, оружие {stash.id}, продажа {income}, зелье {price}, руна {toolPrice}.");
        }

        internal static void ClearShaft(CampaignWalk route,Action<ActorState> defeated)
        {
            var pilot=route.walker;
            string original=pilot.equippedWeaponItem;
            WeaponRigs.Load();
            Check(WeaponInventory.Select(pilot,pilot.inventory.Single(i=>i.definition==Rifle).id,out var reason),reason);
            var gun=WeaponCatalog.Get(pilot.weapon);
            var magazine=WeaponAmmunition.Magazine(pilot,gun.id);
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            var random=new System.Random(104);
            int before=pilot.progression.experience;
            int ammunition=magazine.rounds+WeaponAmmunition.Reserve(pilot,gun);
            Check(gun.ammoPerShot>0 && ammunition>0,"Нет зарядов "+gun.id);
            int fired=0;
            foreach(string id in WorkshopSignalChecks.GuardSequence)
            {
                var target=route.world.Find("workshop:0,2:"+id);
                Check(target is {down:false,health:>0},"Нет живого стража "+id);
                var nearby=route.world.actors.Where(a=>a.level==pilot.level && !a.player && !a.down).ToList();
                int shots=0,hits=0;
                while(!target.down && fired<ammunition/gun.ammoPerShot)
                {
                    if(magazine.rounds<gun.ammoPerShot)
                        Check(WeaponAmmunition.CompleteReload(pilot,gun),$"Перезарядка {gun.id} у {id}, {target.health}, {hits}/{shots}");
                    Check(WeaponAmmunition.SpendHostShot(pilot,gun,out reason),reason);
                    fired++;
                    var shot=CampaignGunneryProbe.Trace(route.room,pilot,target,nearby,CampaignGunneryProbe.Aim(target),
                        $"shaft:{id}:{shots++}",(float)random.NextDouble(),(float)random.NextDouble());
                    if(shot==null)continue;
                    float health=target.health;
                    if(receiver.Apply(target,shot,true) && target.health<health)hits++;
                }
                Check(hits>0 && TrialProgress.IsDefeatedEnemy(target),
                    $"Огонь из {pilot.Position} по {id} {target.Position}, осталось {target.health}, попаданий {hits}/{shots}");
                defeated(target);
                pilot.progression.AwardExperience(ProgressionCatalog.Original.DefeatExperience(target));
                Debug.Log($"WorkshopGuard PASS {id} из {pilot.Position}, попаданий {hits}/{shots}.");
                route.Refresh();
            }
            Check(pilot.progression.experience-before==16000,"Опыт за четырёх стражей");
            int left=magazine.rounds+WeaponAmmunition.Reserve(pilot,gun);
            Check(ammunition-left==fired*gun.ammoPerShot,"Расход зарядов "+gun.id);
            Debug.Log($"WorkshopAmmo PASS {gun.id} выстрелов {fired}, заряды {ammunition} → {left}.");
            Check(WeaponInventory.Select(pilot,original,out reason),reason);
        }

        internal static void Fly(ActorState actor,WorldState world)
        {
            var potion=actor.inventory.Single(i=>i.definition==Flight);
            Check(ProgressionItemUse.TryCommit(world,actor,potion,"workshop-flight",new System.Random(5)) &&
                Stimulants.Add(actor.progression,"ableFly")>0 && InventoryJournal.Count(actor,Flight)==0,"Применение зелья полёта");
        }

        internal static void LearnTeleport(CharacterProgression progress)
        {
            Check(progress.Level>=12,"Не достигнут уровень телепортации");
            Train(progress,"magic",14);
            int points=progress.perkPoints;
            Check(ProgressionCatalog.Original.BuyPerk(progress,"spell_port") && progress.perkPoints==points-1,
                $"Телепортация, уровень {progress.Level}, опыт {progress.experience}");
            Debug.Log($"WorkshopMagic PASS уровень {progress.Level}, опыт {progress.experience}, свободно очков {progress.skillPoints}, способностей {progress.perkPoints}.");
        }
    }
}
