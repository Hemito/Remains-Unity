using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignCacheChecks
    {
        internal static void Claim(WorldState world,ActorState visitor,SharedInventory shared,ContainerState box,string key,int index,int quantity=1)
        {
            var item=box?.items.SingleOrDefault(i=>i.definition==key);
            if(item==null || item.count!=quantity || box.trialSealed)
                throw new InvalidOperationException($"Нет предмета {key} в {box?.id}.");
            int previous=InventoryJournal.Count(visitor,key);
            Inspect(world,visitor,shared,box,index,item);
            if(!shared.PrepareClaim("cache-"+index,box.id,item.id,visitor,out var reason))
                throw new InvalidOperationException($"Выдача {box.id}/{key}: {reason}");
            shared.CommitGrant(world.pendingGrants.Single(g=>g.transaction=="cache-"+index));
            if(InventoryJournal.Count(visitor,key)!=previous+quantity || box.items.Any(i=>i.definition==key))
                throw new InvalidOperationException("Передача "+key);
        }

        internal static void Inspect(WorldState world,ActorState visitor,SharedInventory shared,ContainerState box,int index,ItemStack item=null)
        {
            visitor.level=box.level;
            visitor.Position=box.Position;
            if(box.AlarmArmed)
            {
                if(item!=null && (shared.PrepareClaim("alarm-"+index,box.id,item.id,visitor,out var blocked) ||
                    blocked!=FactoryPanel.SignalText()))throw new InvalidOperationException("Сигнализация "+box.id+" "+blocked);
                FactoryPanel.AttachedTo(world,box.level,box.id).ClearProtection(world);
            }
            if(LockSkillRules.IsLocked(box))
            {
                int kind=LockSkillRules.Type(box);
                visitor.progression??=new CharacterProgression();
                visitor.progression.skills[LockSkillRules.SkillId(kind)]=20;
                // Late wall safes can exceed the unaided skill ceiling. Exercise the real consumable path.
                if(item?.definition=="item:tech5" || LockSkillRules.ContainerChance(box,visitor.progression)==0)
                {
                    string tool=kind switch
                    {
                        LockSkillRules.Mechanical=>"item:runa",
                        LockSkillRules.Electronic=>"item:reboot",
                        _=>throw new InvalidOperationException("Неизвестный тип замка "+box.id)
                    };
                    var hub=RoomLayout.Load("hub",world);
                    var shop=hub.stations.Single(s=>s.kind==CampDialogue.Mechanic);
                    visitor.level="hub";
                    visitor.Position=new Vector2(shop.x,shop.y);
                    InventoryStacks.Add(visitor,SharedInventory.Create("item:money",10000));
                    var quote=HubTrade.Offers(visitor,TradePage.Buy,world,shop).SingleOrDefault(q=>q.id==tool)
                        ?? throw new InvalidOperationException($"Нет {tool} у {shop.kind} для сейфа {box.id}.");
                    if(!HubTrade.TryCommit(world,visitor,shop,hub,quote.key,"cache-buy-"+box.id))
                        throw new InvalidOperationException("Покупка для сейфа "+box.id);
                    visitor.level=box.level;
                    visitor.Position=box.Position;
                    var stack=visitor.inventory.First(i=>i.definition==tool);
                    int count=InventoryJournal.Count(visitor,tool),difficulty=box.lockLevel;
                    if(!LockTools.TryContainer(world,visitor,box,RoomLayout.Load(box.level,world),
                        box.lockAttempts??0,stack.id,"cache-open-"+box.id) || LockSkillRules.IsLocked(box) ||
                        InventoryJournal.Count(visitor,tool)!=count-1)
                        throw new InvalidOperationException("Открытие сейфа "+box.id+" с помощью "+tool);
                    Debug.Log($"CampaignCacheChecks {box.id}, сложность {difficulty}, израсходовано {tool}.");
                }
                else TrialInteractionChecks.ModelUnlock(box,visitor);
            }
            if(ContainerInspectionRules.Apply(world,visitor,new ContainerInspectionContext(world,visitor,box),
                false,null,null,out var denial)==ContainerInspectChange.Rejected)
                throw new InvalidOperationException($"Осмотр {box.id}: {denial}");
        }

        public static void Run(WorldState source)
        {
            var world=StateJson.Copy(source);
            var ids=new[]{"OSehhC9BtlRssy5z","8y0sx4wl6WXHdpNX","A9OAuG6zXdnWIKOr","XKJHdvdQjEqdmTNd",
                "wWJer8pHpxEkSccC","Sv1l2xVvXcnppljz","i2V67y5u3NwUwHAR"};
            var visitor=new ActorState{id="bottles",owner="collector",player=true,connected=true,health=100,
                actorType="pony",level="hub",weaponInventoryVersion=1,progression=new CharacterProgression()};
            world.actors.Add(visitor);
            var shared=new SharedInventory(world);
            for(int index=0;index<ids.Length;index++)
            {
                string key="item:alc"+(index+1);
                var box=world.containers.SingleOrDefault(b=>b.id.EndsWith(":"+ids[index],StringComparison.Ordinal));
                Claim(world,visitor,shared,box,key,index);
            }
            // Some vaults require buying a rune. The unspent caps must survive the reload and quest turn-in.
            long before=HubTrade.Caps(visitor);
            world=StateJson.Copy(world);
            visitor=world.Find("bottles");
            visitor.level=CampRooms.Bar;
            var bar=CampRoomChecks.Bar(world);
            var point=bar.stations.Single(s=>s.kind==CampRooms.Bartender);
            visitor.Position=new Vector2(point.x,point.y);
            bool Give(string tx)
            {
                var quote=HubTrade.Offers(visitor,TradePage.Orders,world,point).Single(q=>q.quest=="collectAlc");
                return HubTrade.TryCommit(world,visitor,point,bar,quote.key,tx);
            }
            if(HubTrade.Caps(visitor)!=before || !Give("bottles-take") || !CampaignProgress.Finish(world.campaign,CampRooms.Bar,CampaignOrders.DrinksOffer,CampaignCatalog.Load(),out _) ||
                !Give("bottles-report") || !world.campaign.completed.Contains("collectAlc") || HubTrade.Caps(visitor)-before!=7250 ||
                !visitor.inventory.Any(i=>i.definition=="armor.socks"))
                throw new InvalidOperationException($"Сдача семи бутылок после загрузки. Крышки до {before}, после {HubTrade.Caps(visitor)}, ожидалось +7250.");
            Debug.Log("CampaignCacheChecks PASS, семь сейфов, осмотр, получение, загрузка, сдача бармену.");
        }
    }
}
