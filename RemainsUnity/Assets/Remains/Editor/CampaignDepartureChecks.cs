using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignDepartureChecks
    {
        internal static bool SeparateLanding(RoomLayout layout,ActorState one,ActorState two)
        {
            var spawn=new Vector2(layout.spawnX,layout.spawnY);
            float gap=Mathf.Abs(one.x-two.x);
            return (one.Position==spawn || two.Position==spawn) && one.y==spawn.y && two.y==spawn.y &&
                gap>=(Anatomy.Movement(one).width+Anatomy.Movement(two).width)*.5f && gap<=2.001f &&
                ActorTerrainMotion.IsClear(layout,Anatomy.Movement(one),one.Position) &&
                ActorTerrainMotion.IsClear(layout,Anatomy.Movement(two),two.Position) &&
                RoomSupport.IsSupported(layout,one.Position) && RoomSupport.IsSupported(layout,two.Position);
        }

        internal static void Run(CoopSession session,ActorState reader,ActorState peer,ActorState absent,ActorState distant)
        {
            var world=session.ServerWorld;
            var state=world.campaign;
            state.objectives["storyRanger"]=new(){1,8};
            state.conversations.AddRange(new[]{"dialRanger1","vendor_armor_quest3"});
            Visit("src","npc","steel",CampaignRoute.MilitaryDeparture,"mbase");
            state.objectives[CampaignEnclave.Quest]=new();
            state.conversations.Add(EnclavePostState.Dialogue);
            Visit("post","scr","postStory3",CampaignRoute.EnclaveDeparture,"encl");

            state.objectives[CampaignStorm.Battle]=new(){1,2};
            state.conversations.AddRange(new[]{"alicornArmor","dialFB1","dialFB2"});
            Visit("pis","npc","calam6",CampaignRoute.Flight,"thunder");

            void Visit(string source,string key,string marker,string line,string target)
            {
                void Check(bool success,string detail)
                {
                    if(!success)throw new InvalidOperationException($"Переход {source} → {target} по {line}. {detail}");
                }
                FactoryPreparation.CreateRegion(world,source);
                session.LevelTime.EnsureLevel(source);
                FactoryContentSources.Prepare(world,source);
                var room=FactoryContentSources.Require(world,source);
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,source));
                var root=room.GetComponent<FactoryLevelRoot>();
                var trigger=root.Objects.Single(p=>p.Source.Params.TryGetValue(key,out var id) && id==marker);
                bool flight=line==CampaignRoute.Flight;
                string Equip(ActorState pilot)
                {
                    pilot.weaponInventoryVersion=1;
                    TravelRules.Apply(pilot,source,root.Prepared.Physics);
                    Check(CampaignSuit.Equip(world,pilot),"Нет брони "+pilot.id);
                    var item=pilot.inventory.Single(i=>CampaignArmory.Issued(i.id) && i.definition==OriginalWeaponIds.Runtime("a_fire",0));
                    item.weaponState.rounds--;
                    Check(WeaponInventory.Select(pilot,item.id,out var reason),"Оружие "+pilot.id+" "+reason);
                    return item.id;
                }
                string gun=flight?Equip(reader):null,other=flight?Equip(peer):null;
                reader.level=peer.level=absent.level=source;
                reader.Position=trigger.Position;
                var first=reader.lifecycleSequence;
                var second=peer.lifecycleSequence;
                Check(!session.Travel.FinishDeparture(reader,line) && WorldFactories.Find(world,target)==null,"Доступ до встречи");
                if(flight)
                {
                    var contact=FactoryContentSources.Security(world,source).Panel(trigger.Id);
                    Check(!FactoryContentSources.EnterCampaignArea(world,reader) &&
                        contact.BeginConversation(world,reader,root.Prepared.Physics) &&
                        CampaignProgress.Finish(state,source,"dialFB3",CampaignCatalog.Load(),out _) &&
                        !session.Travel.FinishDeparture(reader,line) &&
                        contact.BeginConversation(world,reader,root.Prepared.Physics),"Два обращения к Каламити");
                }
                else Check(FactoryContentSources.EnterCampaignArea(world,reader),"Зона "+trigger.Id);
                Check(CampaignProgress.Pending(state,source)==line,
                    "У маркера "+trigger.Id+" ожидался разговор, получен "+CampaignProgress.Pending(state,source));
                Check(!session.Travel.FinishDeparture(absent,line) && !session.Travel.FinishDeparture(distant,line) &&
                    !session.Travel.FinishDeparture(reader,ZebraEncounter.Dialogue) && WorldFactories.Find(world,target)==null,
                    "Переход чужого участника или подмена диалога");
                var before=StateJson.Copy(world);
                before.campaign.Validate();
                Check(CampaignRoute.CanDepart(before.campaign,source,line),"Разговор потерян после загрузки");
                peer.vx=2;
                Check(session.Travel.FinishDeparture(reader,line),"Сервер отклонил отправление");
                Check(!session.Travel.FinishDeparture(peer,line),"Повтор ответа второго игрока");
                var saved=StateJson.Copy(world);
                saved.campaign.Validate();
                var layout=RoomLayout.Load(target,world);
                var spawn=new Vector2(layout.spawnX,layout.spawnY);
                var one=saved.Find(reader.id);
                var two=saved.Find(peer.id);
                bool placed=flight
                    ? (one.Position==spawn || two.Position==spawn) && one.y==spawn.y && two.y==spawn.y &&
                        Mathf.Abs(Mathf.Abs(one.x-two.x)-2f)<.001f && layout.IsOpenSkyAt(one.Position) && layout.IsOpenSkyAt(two.Position)
                    : SeparateLanding(layout,one,two);
                Check(one.level==target && two.level==target && placed &&
                    one.lifecycleSequence==first+1 && two.lifecycleSequence==second+1 && two.vx==0,$"Положение группы {one.Position}, {two.Position}, точка {spawn}");
                Check(saved.Find(absent.id).level==source && saved.Find(distant.id).level=="hub" &&
                    !saved.campaign.pending.ContainsKey(source) && saved.campaign.conversations.Count(x=>x==line)==1,
                    "Состав группы или завершение диалога");
                if(flight)
                {
                    void Verify(ActorState pilot,string weapon)
                    {
                        var old=before.Find(pilot.id);
                        Check(CampaignSuit.Active(pilot) && pilot.health==old.health &&
                            pilot.inventory.Count(i=>CampaignArmory.Issued(i.id))==5 &&
                            pilot.equippedWeaponItem==weapon &&
                            pilot.inventory.Single(i=>i.id==weapon).weaponState.rounds==
                                old.inventory.Single(i=>i.id==weapon).weaponState.rounds,"Снаряжение "+pilot.id);
                    }
                    Verify(one,gun);
                    Verify(two,other);
                    Check(saved.Find(CampaignFinal.ShipId) is {health:200000},"Корабль при вылете");
                }
                if(line==CampaignRoute.EnclaveDeparture)
                {
                    var exit=RoomContentBatch.Read(room,source).travelPoints.Single(p=>p.id=="post:onward");
                    Check(exit.Available(saved) && saved.campaign.objectives[CampaignEnclave.Quest].SequenceEqual(new[]{1}),
                        "Возврат опоздавшего на базу или повторная выдача этапа");
                }
                Debug.Log($"CampaignDeparture PASS {source} → {target}, {line}, точка {trigger.Id}, прибытие {spawn}.");
            }
        }
    }
}
