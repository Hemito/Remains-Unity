using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    // One seeded campaign. Skip navigation and aiming, but require the generated
    // entrances, objective events, inspection and shared inventory transactions.
    internal static class CampaignTrialOrders
    {
        internal static ActorState Collect()
        {
            ActorTypes.Load();ArmorProtectionCatalog.Load();PropImpactCatalog.Load();PropCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            world.worldId="31200000000000000000000000000104";
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            var player=new ActorState{id="trial-orders",owner="trial-orders",level="hub",connected=true,
                actorType="pony",health=100,player=true,weaponInventoryVersion=1,progression=new CharacterProgression()};
            world.actors.Add(player);
            var inventory=new SharedInventory(world);
            var trials=RoomTrialCatalog.Load();
            // Original object codes in rooms_prob.xml. Their in-game IDs can be named objectives.
            var needed=new Dictionary<string,(string code,string item)>
            {
                {"buttons1",("X39yGPSMpCoTBgld","box_screw")},{"sliv",("zYPKXLLoWUZcjZza","box_nut")},
                {"tower2",("btlyL6yEY5qJWRZq","tool_calipers")},{"scorpions",("oXY6WMeInVMfdB11","tabak")},
                {"slimes",("TrKbtm3Tdf3oiu8B","bong")},{"tower1",("o4DE96OPyfdV3LHW","tool_boltcutter")},
                {"buttons4",("JQwZTEMCbnxbqxWn","super_emerald")},{"digger",("qO7ExWlhEGppdBd4","super_sapphire")},
                {"lasertag",("oO44TO1UNbxvwuu3","super_ruby")},{"tech",("E3NFSRSjHtoas0KB","tool_oscilloscope")},
                {"platform",("Bz1l0oYkNtfSsa9J","tpipe")},{"speed",("oq4jageSFQY3U2G3","cigars")},
                {"lift",("OxXJ2tF4z2cfuVts","s_pmint")},{"zombies",("mG3t5i3h8DGp9hwG","s_stampede")},
                {"radioactive",("dmpyZYdWrp59C432","s_ultradash")},{"buttons5",("WaZ1NU5i75VIsgfr","s_spgren")},
                {"floating",("FbXBNFuTm3gE7MD5","glycerol")},{"blaster",("PEqXJL1emrXhrDiZ","blaster")}
            };
            int trialCount=needed.Count;
            var claimed=new HashSet<(string box,string item)>();
            int transaction=0;
            void Take(ContainerState box,string key,int quantity=1)
            {
                CampaignCacheChecks.Claim(world,player,inventory,box,key,++transaction,quantity);
                claimed.Add((box.id,key));
            }
            void Visit(string level,string code,string item)
            {
                try
                {
                    LevelTimeMigration.Prepare(world,new[]{level});
                    FactoryContentSources.Prepare(world,level);
                    var room=FactoryContentSources.Require(world,level);
                    var root=room.GetComponent<FactoryLevelRoot>();
                    RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,level));
                    var placement=root.Objects.SingleOrDefault(o=>o.Source.Code==code);
                    var prize=world.containers.SingleOrDefault(c=>c.id==placement?.Id);
                    if(prize==null)throw new InvalidOperationException($"Нет тайника {code} для {item} в {level}.");
                    string key=item=="blaster"?"weapon:blaster:grade:0":"item:"+item;
                    if(root.Prepared.Trial!=null)
                    {
                        if(item=="s_stampede")
                        {
                            // The medical cabinet is independent of the boss reward.
                            Take(prize,key);
                            if(world.trials[level].completed)throw new InvalidOperationException("Аптечка завершила "+level);
                        }
                        if(prize.trialSealed)
                        {
                            player.level=level;player.Position=prize.Position;
                            var reward=prize.items.Single(i=>i.definition==key);
                            if(inventory.PrepareClaim("early-"+code,prize.id,reward.id,player,out _))
                                throw new InvalidOperationException("Преждевременная выдача "+prize.id);
                        }
                        CompleteObjectives(world,player,inventory,root,ref transaction);
                    }
                    if(item!="s_stampede")Take(prize,key);
                    if(item=="blaster")Take(prize,"item:bcell",54);
                    Debug.Log($"CampaignTrialOrders {level} {code} получен {item}.");
                }
                finally{FactoryContentSources.Discard(world,level);}
            }
            foreach(string land in new[]{"plant","sewer","stable","mane"})
            {
                var catalog=FactoryCatalogAsset.ForLand(land);
                for(int stage=0;stage<(land=="plant"?1:12) && needed.Keys.Any(id=>trials.Require(id).land==land);stage++)
                {
                    string parent=land=="plant"?"factory:0":WorldFactories.StageLevel(land,stage);
                    if(WorldFactories.IsRegion(parent))FactoryPreparation.CreateRegion(world,parent);
                    var layout=WorldFactories.Require(world,parent,FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint);
                    trials.Prepare(layout);
                    foreach(var gate in layout.Cells)
                        if(gate.TrialId!=null && needed.Remove(gate.TrialId,out var source))
                            Visit(RoomTrialCatalog.Level(parent,gate),source.code,source.item);
                }
            }
            if(needed.Count>0)throw new InvalidOperationException("Не найдены испытания "+string.Join(", ",needed.Keys));
            FactoryPreparation.CreateRegion(world,"workshop");
            Visit("workshop:back:1","CTncFWFRw1e8eegE","rollup");

            var gems=new[]{"item:gem1","item:gem2","item:gem3"};
            int Count(string key)=>InventoryJournal.Count(player,key);
            const string Acid="item:acid";
            void Gather(string level)
            {
                try
                {
                    LevelTimeMigration.Prepare(world,new[]{level});
                    FactoryContentSources.Prepare(world,level);
                    var layout=RoomPhysicalContent.Read(FactoryContentSources.Require(world,level),level);
                    PhysicalContentInstaller.Apply(world,layout);
                    foreach(var box in world.containers.Where(c=>c.level==level && !c.AlarmArmed && !c.trialSealed))
                    {
                        if(Count(Acid)<100 && box.items.Count(i=>i.definition==Acid)==1 &&
                            box.items.Any(i=>i.definition==Acid && i.count==5 && i.requiredLootPerk==null && i.requiredLootItem==null))
                            Take(box,Acid,5);
                        var gem=box.items.FirstOrDefault(i=>i.count==1 && gems.Contains(i.definition) &&
                            i.requiredLootPerk==null && Count(i.definition)<10);
                        if(gem!=null && box.items.Count(i=>i.definition==gem.definition)==1)Take(box,gem.definition);
                    }
                    Debug.Log($"CampaignTrialOrders {level} камни {string.Join("/",gems.Select(Count))}, кислота {Count(Acid)}/100.");
                }
                finally{FactoryContentSources.Discard(world,level);}
            }
            Gather(WorldFactories.Level(0));
            if(Count(Acid)!=20)throw new InvalidOperationException("Кислота на заводе "+Count(Acid));
            BuyAcid(world,player);
            if(gems.Any(key=>Count(key)!=10))throw new InvalidOperationException("Недостаточно камней "+string.Join("/",gems.Select(Count)));
            var loaded=StateJson.Copy(world);
            var savedBoxes=loaded.containers.ToDictionary(c=>c.id);
            var collector=loaded.Find(player.id);
            if(loaded.trials.Values.Count(t=>t.completed)!=trialCount ||
                claimed.Any(pair=>!savedBoxes.TryGetValue(pair.box,out var box) || box.items.Any(i=>i.definition==pair.item)) ||
                InventoryJournal.Count(collector,"item:bdpass")!=1 || InventoryJournal.Count(collector,"item:bcell")!=54 ||
                collector.inventory.Single(i=>i.definition=="weapon:blaster:grade:0").weaponState?.conditionFraction!=1)
                throw new InvalidOperationException("После загрузки потеряно испытание или повторно выдан предмет.");
            Debug.Log($"CampaignTrialOrders PASS {trialCount} испытаний, пропуск, бластер, 54 батареи, холодильник цеха и 30 обычных камней и 100 единиц кислоты.");
            return collector;
        }

        // GameData.vendor_mech stocks 30 acid. Four successful restocks refill the entire lot.
        static void BuyAcid(WorldState world,ActorState player)
        {
            var hub=RoomLayout.Load("hub",world);
            var point=hub.stations.Single(p=>p.kind==CampDialogue.Mechanic);
            player.level="hub";
            player.Position=new Vector2(point.x,point.y);
            InventoryStacks.Add(player,SharedInventory.Create("item:money",1000));
            HubTrade.Quote Offer()=>HubTrade.Offers(player,TradePage.Buy,world,point).SingleOrDefault(q=>q.id=="item:acid");
            foreach(int level in new[]{1,5,9})
            {
                if(level>1)
                {
                    player.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(level-1);
                    if(Offer()!=null)throw new InvalidOperationException("Рост уровня вернул кислоту до пополнения.");
                    for(int i=0;i<4;i++)CampaignSupply.Refill(world.campaign);
                }
                int units=level==9?20:30;
                for(int i=0;i<units;i++)
                {
                    var quote=Offer();
                    if(quote==null || quote.stock!=30-i || quote.caps!=10 ||
                        !HubTrade.TryCommit(world,player,point,hub,quote.key,$"acid-{level}-{i}"))
                        throw new InvalidOperationException($"Покупка кислоты, уровень {level}, покупка {i+1}, запас {quote?.stock}, цена {quote?.caps}.");
                }
                if((Offer()?.stock??0)!=30-units)throw new InvalidOperationException("Остаток кислоты на уровне "+level);
            }
            if(InventoryJournal.Count(player,"item:acid")!=100)throw new InvalidOperationException("Кислота после покупок");
        }

        static void CompleteObjectives(WorldState world,ActorState player,SharedInventory inventory,FactoryLevelRoot root,ref int transaction)
        {
            string level=root.Prepared.Level;
            var controls=new TrialControls(world);
            var damage=new DamageReceiver(new PrototypeDamageRule());
            foreach(var target in root.Prepared.Trial.targets)
            {
                string key=level+":0,0:"+target.id;
                if(target.kind=="unit")
                {
                    var bot=world.Find(key);
                    if(root.Prepared.Trial.id=="blaster")
                        CampaignOrderSources.ClaimBody(world,inventory,damage,player,bot,"item:bdpass");
                    else if(bot==null || !damage.ApplyContact(bot,"test-shot:"+key,DamageTypes.Bullet,bot.health*10+1000))
                        throw new InvalidOperationException("Не поражена цель "+key);
                    if(!TrialProgress.RecordDefeat(world,bot,42))throw new InvalidOperationException("Не засчитана цель "+key);
                }
                else if(target.type=="remains:obj:knop1")
                {
                    player.level=level;
                    var ops=new MechanismOperations(world);
                    void Press(MechanismButtonState button,double time)
                    {
                        player.Position=new Vector2(button.x,button.y);
                        var radius=MechanismCatalogAsset.Load().Button(button.definition).CreateDefinition().interactionRadius;
                        var result=ops.TryToggleDoors(player,button,radius,button.revision,"mechanism:"+button.id,time);
                        if(!result.Changed)throw new InvalidOperationException(button.id+": "+result.Reason);
                    }
                    Press(world.mechanismButtons.Single(b=>b.id==key),40);
                    var other=world.mechanismButtons.Single(b=>b.level==level && b.trial?.action=="open");
                    Press(other,41);
                    if(!world.FindDoor(other.doors.Single()).open || world.trials[level].completed)
                        throw new InvalidOperationException("Поле перед сейфом "+level);
                }
                else if(target.type=="remains:obj:knop2")
                {
                    var button=world.mechanismButtons.Single(b=>b.id==key);
                    var center=button.trial.Bounds(button,42).center;
                    var source=root.Objects.Single(o=>o.Id==key).Source;
                    string type=source.Params.TryGetValue("tipdam",out var original)?
                        DamageTypes.FromOriginal(int.Parse(original,System.Globalization.CultureInfo.InvariantCulture)):DamageTypes.Bullet;
                    if(!controls.Flight(level,center-Vector2.right*.1f,center+Vector2.right*.1f,type,root.Prepared.Physics,42))
                        throw new InvalidOperationException($"Не засчитано попадание {type} в {key}.");
                }
                else
                {
                    var box=world.containers.Single(c=>c.id==key);
                    CampaignCacheChecks.Inspect(world,player,inventory,box,++transaction,box.items.FirstOrDefault());
                }
            }
            if(!world.trials[level].completed || !TravelPoint.FinishOpen(world,level))
                throw new InvalidOperationException("Нет зачёта испытания "+level);
        }
    }
}
