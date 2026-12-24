using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using static UnityEngine.Vector2;

namespace Remains.Editor
{
    internal static class CampaignLegionWalkChecks
    {
        public static void Run(WorldState world,ActorState actor,SharedInventory inventory)
        {
            using var route=CampaignWalk.Enter(world,actor,"hql");
            var state=world.campaign;
            route.Check(!state.Done(CampaignAllies.Community,4),"Вход в штаб уже засчитан");
            Approach(route);
            route.Check(FactoryContentSources.EnterCampaignArea(world,actor) && state.Done(CampaignAllies.Community,4),
                "Вход в штаб hqlIn");
            Descend(route);

            // Ловушка YLd6qnuc45tFw5yt в rooms_hql.xml. Взлом замка не заменяет снятие сигнализации.
            const string gate="hql:6,1:DBJv1TDPM6OnXwVa";
            var door=world.FindDoor(gate);
            route.Check(door is {Blocks:true,alarmLevel:5} &&
                DoorOperations.SetOpen(door,actor,door.revision,true,new NearbyDoorAccess(),false,out var rejection)==DoorChange.Rejected &&
                rejection==FactoryPanel.SignalText(),"Дверь штаба без обезвреживания");
            route.Disarm(gate);
            route.Open(gate);
            route.Move(right,310,285.6f,sprint:true);
            route.Move(zero,18);
            var boss=world.Find(CampaignProgress.Centurion);
            route.Check(boss is {actorType:"zebra5-zebr",down:false} && actor.level==boss.level &&
                Distance(actor.Position,boss.Position)<.4f,"Путь к Центуриону");
            route.Check(boss.weapon==OriginalWeaponIds.Runtime("zebr",1) && boss.inventory.Count(i=>i.definition==boss.weapon)==1 &&
                !boss.inventory.Any(i=>i.definition==OriginalWeaponIds.Runtime("zebr",0)),"Улучшенная винтовка Центуриона");
            // Пропускаем бой. Ключ должен перейти с тела по обычной заявке и подтверждению игрока.
            boss.down=true;
            boss.health=0;
            route.Check(CampaignProgress.RecordDefeat(world,boss) && !CampaignAllies.CanReport(state),
                "Без документов рано сдавать задание");
            var gates=world.doors.Where(d=>d.campaignKey=="key_zebra").ToArray();
            var vault=world.containers.Single(c=>c.id==CampaignProgress.DocumentsSafe);
            var key=boss.inventory.Single(i=>i.definition=="item:key_zebra");
            route.Check(inventory.PrepareClaim("legion-key",InventorySource.BodyId(boss.id),key.id,actor,out var reason),
                "Ключ Центуриона "+reason);
            route.Check(gates.Length==2 && gates.All(d=>d.switchLocked && d.Blocks),"Хранилище открыто до получения ключа");
            inventory.CommitGrant(world.pendingGrants.Single());
            route.Check(gates.All(d=>!d.switchLocked && d.Blocks) && vault.lockLevel==0,"Замки хранилища после выдачи ключа");
            route.Refresh();

            route.Move(left,365,240.3f,sprint:true);
            route.Move(left,24,jump:true,sprint:true);
            route.Move(left,25,jump:true,sprint:true);
            route.Move(left,195,sprint:true);
            route.Open("hql:5,1:4a1IIrbgOhIP9Ggo");
            route.Move(left,165,sprint:true);
            route.Open("hql:5,1:RrXQ6zO2EGCYdQ9v");
            route.Move(left,78,sprint:true);
            route.Move(zero,12);
            var documents=vault.items.Single(i=>i.definition=="item:secret_doc");
            if(vault.AlarmArmed)
            {
                route.Check(!inventory.PrepareClaim("legion-alarm",vault.id,documents.id,actor,out reason) &&
                    reason==FactoryPanel.SignalText(),"Сигнализация сейфа штаба");
                route.Disarm(vault.id);
            }
            route.Check(inventory.PrepareClaim("legion-doc",vault.id,documents.id,actor,out reason),"Документы "+reason);
            route.Check(!CampaignAllies.CanReport(state),"Сдача до подтверждения выдачи документов");
            inventory.CommitGrant(world.pendingGrants.Single());
            route.Check(CampaignAllies.CanReport(state) && !actor.inventory.Any(i=>i.definition=="item:secret_doc"),
                "Документы для Аскари");
            route.Move(right,290,220,sprint:true);
            route.Move(zero,12);
            CampaignReturnChecks.Return(route);
            route.Check(CampaignAllies.CanReport(state),"Документы потеряны при возвращении из штаба");
            Debug.Log("CampaignLegionWalkChecks PASS, ключ, две двери, документы, возвращение в лагерь");
        }

        static void Approach(CampaignWalk route)
        {
            void Run(int frames)=>route.Move(right,frames,sprint:true);
            void Leap(int frames)=>route.Move(right,frames,jump:true,sprint:true);
            Run(110);
            route.BreakWithCrowbar("hql:0,0:XT3XRc0HzKdlsEPQ","septum",30);
            Run(330);
            Leap(36);
            Leap(55);
            Leap(95);
            Leap(36);
            Leap(80);
            Run(420);
            Leap(40);
            Leap(95);
            Leap(29);
            Leap(92);
            Run(190);
            route.Open("hql:3,0:tiofMPXyciysv7ks");
            Run(120);
            route.Open("hql:3,0:VLizDpxkEiMpZlKS");
            route.Move(right,23);
            route.Open("hql:3,0:Bp185xUdomOwF7K3");
            route.Move(right,165);
            route.Move(zero,75,jump:true);
            route.Move(right,135,jump:true);
            route.Open("hql:3,0:GQc4WeRFVpZvlBTd");
            route.Move(right,98);
            route.Open("hql:3,0:yWmIwHnhSENKO9kO");
            route.Move(right,165);
            route.Move(up,145);
            route.Move(right,34);
            route.Move(zero,10);

            // Рухлядь F под лестницей. Проверяем три соседние клетки и падение в нижний коридор.
            foreach(int x in new[]{0,6,-6})
            {
                route.StrikeTerrain(new Vector2(x,-10),x);
                route.Refresh();
            }
            route.Check(Enumerable.Range(196,3).All(x=>route.world.wallBlocks.Any(b=>
                b.id==TerrainDurability.Key("hql",x,35) && b.maxHealth==40 && b.Destroyed)),"Пролом настила");
            route.Move(zero,75);
            route.Move(right,120);
            route.Open("hql:4,0:w6PlxPqelOBYvOmb");
            Run(310);
            Leap(74);
            Run(90);
            Leap(105);
            Run(295);
            const string entrance="hql:5,0:ctB018YNx5hTmu37";
            route.Open(entrance,route.world.FindDoor(entrance).Locked);
            route.Move(right,170,226,sprint:true);
            route.Move(zero,20);
        }

        static void Descend(CampaignWalk route)
        {
            route.Move(right,95,sprint:true);
            route.Open("hql:6,0:DZYra4dS4CSuyZlb");
            route.Move(right,150,sprint:true);
            route.Move(zero,17,jump:true);
            route.Open("hql:6,0:fENCtFi1rL3zN89d");
            route.Move(up,110);
            route.Move(right,110);
            route.Open("hql:6,0:N2kCypoV6imyafkl");
            route.Move(right,60);
            route.Move(up,151);
            route.Open("hql:6,0:88Vmb0qhfmifTK56");
            route.Move(up,64);
            route.Move(left,190,jump:true);
            route.Open("hql:6,0:a42U2JLGHTDDQzbG");
            route.Move(right,25);
            route.Move(zero,70);
            route.Move(left,280);
            route.Open("hql:6,0:7yx5UOsY40M9U8Jh");
            route.Move(left,140);
            route.Move(zero,10);
            route.Move(up,123);
            route.Move(right,240,jump:true);
            route.Open("hql:6,0:Q2rHThZ3x3Rqx37l");
            route.Move(right,45);
            route.CrossInterior("hql:6,0:3phfc7RUuYjqbf6S");
            route.Move(left,65);
            route.Open("hql:back:1:6,0:XAtDd58QRmze39Xe");
            route.Move(left,77);
            route.Open("hql:back:1:6,0:csAY2mraACFkOw9q");
            route.Move(left,156);
            route.Move(zero,80,drop:true);
            route.Move(right,335,sprint:true);
            route.Open("hql:back:1:6,0:MyxtheKz6KVNvl1h");
            route.Move(left,25);
            route.Move(zero,70);
            route.Move(left,225,232.7f,sprint:true);
            route.Move(zero,20);
            route.Move(zero,170,drop:true);
            route.Move(right,78);
            route.CrossInterior("hql:back:1:6,1:CuuwSlgWb6IZRrBk");
            route.Move(right,39);
            route.Move(up,84);
            route.Move(right,165,jump:true);
        }
    }
}
