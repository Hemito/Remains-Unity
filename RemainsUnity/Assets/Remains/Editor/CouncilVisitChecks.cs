using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CouncilVisitChecks
    {
        const string Level=CouncilVisit.Level;
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Совет общины. "+detail);
        }

        static bool Centred(ActorState a,ActorState b,Vector2 marker)=>
            Vector2.Distance((a.Position+b.Position)*.5f,marker)<.001f && Mathf.Abs(a.x-b.x)>2;

        static void CheckPartySizes(WorldState source,FactoryLevelRoot root)
        {
            foreach(int count in new[]{1,3,4})
            {
                var world=StateJson.Copy(source);
                var visit=world.campaign.council;
                if(count==1)
                {
                    visit.members.Remove("peer");
                    world.Find("peer").level="hub";
                }
                while(visit.members.Count<count)
                {
                    var extra=world.Find("reader").Copy();
                    extra.id=extra.owner="visitor"+visit.members.Count;
                    world.actors.Add(extra);
                    visit.members.Add(extra.id);
                }
                var rooms=new CouncilRooms(root);
                Check(rooms.Advance(world,visit,3),"Вход в зал, группа "+count);
                CheckLayout("sovietStory","scr");
                Check(rooms.Advance(world,visit,6) && CouncilVisit.Finish(world.campaign,Level,7) &&
                    rooms.Advance(world,visit,10),"Выход из зала, группа "+count);
                CheckLayout("askari2","npc");

                void CheckLayout(string code,string field)
                {
                    var anchor=root.Objects.Single(p=>p.Source.Params.TryGetValue(field,out var value) && value==code);
                    var centre=root.Objects.Single(p=>p.Room==anchor.Room && p.Source.Type=="remains:obj:player").Position;
                    var group=visit.members.Select(id=>world.Find(id)).OrderBy(a=>a.x).ToArray();
                    Check(Mathf.Abs((group[0].x+group[^1].x)*.5f-centre.x)<.001f,"Смещение от "+code);
                    for(int i=0;i<group.Length;i++)
                    {
                        var actor=group[i];
                        var hull=Anatomy.Movement(actor);
                        Check(Mathf.Abs(actor.y-centre.y)<.001f && ActorTerrainMotion.IsClear(root.Prepared.Physics,hull,actor.Position) &&
                            ActorTerrainMotion.SupportedByStaticSurface(root.Prepared.Physics,hull,actor.Position) &&
                            (i==0 || actor.x-group[i-1].x>=(hull.width+Anatomy.Movement(group[i-1]).width)*.5f),
                            $"Расстановка {code}, группа {count}, {actor.id} в {actor.Position}");
                    }
                }
            }
        }

        internal static void Run(WorldState source,FactoryLevelRoot root,CampaignCast cast)
        {
            var world=StateJson.Copy(source);
            var catalog=CampaignCatalog.Load();
            var reader=world.Find("reader");
            var guest=world.Find("peer");
            var camp=world.Find("camp");
            var oldPosition=camp.Position;
            var state=world.campaign;
            state.objectives[CampaignAllies.Community]=new(){1};
            state.pending.Add(Level,CouncilVisit.Invitation);
            state.conversations.Add("vendor_armor_help2");
            var party=new[]{reader,guest,camp,world.Find("dropped")};
            bool Finish(string id,double clock)=>CampaignProgress.Finish(world.campaign,Level,id,catalog,out var xp,clock,reader.id,party) && xp==0;
            bool Step(double clock)=>FactoryContentSources.EnterCampaignArea(world,world.Find("peer"),levelTime:clock);
            Check(Finish(CouncilVisit.Invitation,1) && !Finish(CouncilVisit.Invitation,1),"Начало");
            var scene=state.council;
            Check(scene.members.Count==2 && scene.Includes(guest) && !scene.Includes(camp) &&
                !Step(2.99) && !Finish(CouncilVisit.Dialogue,2.99) && CampaignProgress.DialogueBusy(state,Level),"Ранний совет");
            Check(scene.Darkness(33)==1 && Mathf.Approximately(scene.Darkness(9),.3f),"Затемнение");
            var legacy=StateJson.Copy(world);
            legacy.campaign.council=null;
            Check(CampaignProgress.Finish(legacy.campaign,Level,CouncilVisit.Dialogue,catalog,out _) &&
                legacy.campaign.Done(CampaignAllies.Community,2),"Старое сохранение между репликами");
            CheckPartySizes(world,root);
            int revision=reader.lifecycleSequence;
            Check(Step(3) && scene.phase==CouncilVisit.Phase.Entering && !Step(3) &&
                scene.Darkness(0)==1 && scene.Darkness(34)==0,"Первый переход");
            var hall=root.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out string id) && id=="sovietStory");
            var home=root.Objects.Single(p=>p.Source.Params.TryGetValue("npc",out string id) && id=="askari2");
            cast.Refresh(state);
            var portraits=DialoguePortraits.Load();
            foreach(string who in catalog.conversations[CouncilVisit.Dialogue].speakers)
                Check(!string.IsNullOrEmpty(CampaignText.Speaker(CouncilVisit.Dialogue,who,"Игрок",CampaignText.Read)) &&
                    portraits.Resolve(who,false).width>0 && portraits.Resolve(who,true).width>0,"Портрет "+who);
            var residents=root.RoomInstance(hall.Room).GetComponentsInChildren<SpriteRenderer>(true);
            foreach(string id in new[]{"askari_s","velvet_s","zeb1","zeb2","zeb3","zeb4"})
            {
                var npc=root.Objects.Single(p=>p.Room==hall.Room && p.Source.Params.TryGetValue("npc",out var key) && key==id);
                var body=residents.Single(r=>r.name==npc.Id);
                Check(body.gameObject.activeSelf && body.sprite==CampaignCast.Portrait(id).sprite &&
                    Vector2.Distance(body.transform.localPosition,npc.Position-root.Offset(hall.Room))<.001f,"Участник совета "+id);
            }
            Vector2 PlayerAt(FactoryPlacedObject marker)=>root.Objects.Single(p=>p.Room==marker.Room &&
                p.Source.Type=="remains:obj:player").Position;
            Check(Centred(reader,guest,PlayerAt(hall)) && reader.lifecycleSequence==revision+1 &&
                TravelRules.Rejection(reader,Level,"hub",reader.generation,reader.lifecycleSequence,world:world)==TravelNotice.Unavailable,
                "Точка игрока в зале");
            world=StateJson.Copy(world);
            world.campaign.Validate();
            Check(!Step(5) && Step(5+2/30d) && CampaignProgress.Pending(world.campaign,Level)==CouncilVisit.Dialogue &&
                !Step(9) && Finish(CouncilVisit.Dialogue,10) && !Finish(CouncilVisit.Dialogue,10),"Открытие и подтверждение");
            world.Find("reader").connected=false;
            world=StateJson.Copy(world);
            world.campaign.Validate();
            Check(!Step(12.19) && Step(12.2) && world.campaign.council==null &&
                world.campaign.Done(CampaignAllies.Community,2) && world.Find("reader").lifecycleSequence==revision+2 &&
                Centred(world.Find("reader"),world.Find("peer"),PlayerAt(home)) &&
                world.Find("camp").Position==oldPosition && world.Find("camp").level=="hub" &&
                world.Find("dropped").level==ZebraEncounter.Road,"Возврат и отключение");
            Debug.Log($"CouncilVisit PASS {hall.Room.Template.Template} {PlayerAt(hall)} → {home.Room.Template.Template} {PlayerAt(home)}");
        }
    }
}
