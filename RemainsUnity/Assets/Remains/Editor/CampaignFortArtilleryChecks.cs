using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;
using static UnityEngine.Vector2;

namespace Remains.Editor
{
    internal static class CampaignFortArtilleryChecks
    {
        public static void Run(CampaignWalk route,Action drink,Action normal)
        {
            var world=route.world;
            var actor=route.walker;
            var catalog=MechanismCatalogAsset.Load();
            var operations=new MechanismOperations(world);
            void Press(string id,int count=1)
            {
                var button=world.mechanismButtons.Single(b=>b.id==id && b.level==actor.level);
                var targets=button.doors.Select(key=>world.FindDoor(key)).ToArray();
                route.Check(targets.Length==count && targets.All(d=>d.Blocks),"Исходные преграды "+id);
                var use=operations.TryToggleDoors(actor,button,catalog.Button(button.definition).CreateDefinition().interactionRadius,
                    button.revision,"mechanism:"+id);
                route.Check(use.Changed && targets.All(d=>!d.Blocks),id+" "+use.Reason);
                route.Refresh();
            }

            route.BreakWithCrowbar("art:6,0:KYw58rDWtiPyerqs","window1",10);
            route.Move(right,320);
            route.Move(left,11);
            route.Move(zero,10);
            route.Move(zero,90,drop:true);
            route.Move(zero,90,drop:true);
            route.Open("art:6,0:gfGD2mpD7H2LeSyi");
            route.Move(zero,65,drop:true);
            drink();
            route.Move(left,70);
            route.Move(left,145,jump:true);
            route.Move(left,155,jump:true);
            normal();

            // Пересекаем шахту по двум коротким балкам без ожидания подвижной платформы.
            route.Move(right,200,264.55f,sprint:true);
            route.Move(zero,12);
            route.Move(zero,15,jump:true);
            route.Move(up,220,50.4f);
            route.Move(right,116);
            route.Move(right,14,sprint:true);
            void Leap(int ticks)=>route.Move(right,ticks,jump:true,sprint:true);
            Leap(14);
            Leap(10);
            route.Move(right,17,sprint:true);
            Leap(17);
            Leap(16);
            route.Move(right,8,sprint:true);
            Leap(20);
            Leap(22);
            route.Move(right,60,sprint:true);
            route.Check(Distance(actor.Position,new Vector2(291.5f,47.2f))<.4f,"Дальний край шахты");
            route.Move(zero,22,jump:true);
            drink();
            route.Move(right,205);
            normal();

            route.Move(right,190,318.9f,sprint:true);
            route.Move(zero,18);
            route.Move(zero,28,jump:true);
            route.Move(zero,54,jump:true);
            route.Move(zero,38);
            route.Move(left,16);
            route.Move(up,220,52);
            route.Move(right,65);
            Press("art:8,0:lyGB74P74338bhuw",3);
            route.Move(right,160);
            Press("art:8,0:0Mumtz1QrCzt09kN");
            route.Move(left,230,322);
            route.Move(zero,12);
            route.Move(zero,95,drop:true);
            route.Move(right,110);
            Press("art:8,0:haeqepSRd17N1Mx1");
            route.Move(left,170,319);
            route.Move(zero,10);
            route.Move(up,210,52);
            route.Move(right,260,336);
            route.Move(zero,80);
            route.Move(left,49);

            drink();
            route.CrossInterior("art:8,0:K4Q8zpRWCwXO6Q3g");
            route.Move(zero,80,drop:true);
            route.Move(left,455,309.5f);
            route.Move(zero,40);
            route.Move(zero,80,drop:true);
            route.Move(left,150);
            Press("art:back:1:8,1:2nTFTj1s2h52s5Vo");
            route.Move(right,140);
            route.Move(right,126,jump:true);
            route.Move(right,90,jump:true);
            route.Move(right,150,336.8f);
            route.CrossInterior("art:back:1:8,1:pU00IiqgM71NtwZ3");
            normal();
            route.Move(right,190,355.5f,sprint:true);
            route.Move(zero,20);
            DisableArtillery(route);

            route.Move(right,210,375.2f,sprint:true);
            route.Move(zero,20);
            route.Move(up,220,39.2f);
            route.Move(left,310,sprint:true);
            route.Move(right+up,380);
            route.Move(left+up,110);
            route.Move(right+up,300);
            const string gate="art:9,0:Kydzmcq25f1wynLT";
            route.Open(gate,world.FindDoor(gate).Locked);
            route.Move(right,265);
            Press("art:10,0:z2aUnEmRVvXJKseN");
            Press("art:10,0:HuPFVzoae14UHDhW");
            route.Move(right,232);
            route.Move(zero,10);
            route.Check(actor.level=="art" && Distance(actor.Position,new Vector2(407.2f,48))<.4f,"Каламити");
            route.Finish("dialStorm4");
        }

        static void DisableArtillery(CampaignWalk route)
        {
            var actor=route.walker;
            var world=route.world;
            var fields=world.doors.Where(d=>d.level==actor.level && d.campaignKey=="fortRocks2").ToArray();
            var panel=FactoryContentSources.Security(world,actor.level).Panel("art:9,1:ev5s0w485hvrddJO");
            route.Check(panel is {kind:PanelKind.Conversation,Dialogue:"dialStorm3"} &&
                panel.BeginConversation(world,actor,route.room),"Доступ к терминалу артиллерии");
            route.Check(fields.Length==3 && fields.All(d=>d.Blocks) &&
                CampaignProgress.Finish(world.campaign,actor.level,panel.Dialogue,CampaignCatalog.Load(),out _),
                "Завершение диалога терминала");
            CampaignStorm.Apply(world,actor,panel.Dialogue);
            route.Check(world.campaign.Done(CampaignStorm.Quest,4) && fields.All(d=>!d.Blocks),"Питание трёх полей");
            route.Refresh();
        }
    }
}
