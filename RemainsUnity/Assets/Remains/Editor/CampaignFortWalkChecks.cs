using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;
using static UnityEngine.Vector2;

namespace Remains.Editor
{
    internal static class CampaignFortWalkChecks
    {
        public static void Run(WorldState source)
        {
            const string level="art";
            var player=new ActorState {id="fort-walker",owner="fort-test",level="begin",player=true,connected=true,health=100,
                progression=new CharacterProgression()};
            CampaignProgress.TeachAirJump(player);
            TravelRules.Apply(player,level,RoomLayout.Load(level,source));
            using var route=new CampaignWalk(source,player);
            var actor=route.walker;
            var world=route.world;
            CampaignStorm.EnterFort(world,actor);
            var rolls=new System.Random(1);
            int uses=0;
            void Drink()
            {
                var item=actor.inventory.Find(i=>i.definition==RatForm.Item);
                route.Check(ProgressionItemUse.TryCommit(world,actor,item,"skill-book:fort-"+(++uses),rolls) &&
                    RatForm.Active(actor),"Не удалось превратиться, применение "+uses);
            }
            void Return()
            {
                route.Check(RatForm.TryReturn(actor,route.room) && InventoryJournal.Count(actor,RatForm.Item)==1,
                    "Возврат в обычную форму, применение "+uses);
            }
            void At(float x,float y,string place)=>
                route.Check(Distance(actor.Position,new Vector2(x,y))<.4f,place);

            At(2.4f,45.6f,"Вход в форт");
            route.Move(right,17,sprint:true);
            route.Check(FactoryContentSources.EnterCampaignArea(world,actor) &&
                world.campaign.Done(CampaignStorm.Quest,3),"Вход в область fortRocks1");
            route.Move(right,163,sprint:true);
            route.Move(right,80,jump:true,sprint:true);
            route.Move(right,20,sprint:true);
            At(26.7f,48.8f,"Спуск в нору");
            Drink();
            route.Move(right,157);
            route.Move(left,120);
            route.Move(left,69,jump:true);
            route.Move(left+down,88);
            route.Move(left,50);
            route.Move(right,170);
            route.Move(left,130);
            route.Move(left,115,jump:true);
            route.Move(left,120,jump:true);
            route.Move(right,163,sprint:true);
            route.Move(right,100,jump:true,sprint:true);
            route.Move(right,115,jump:true,sprint:true);
            route.Move(right,114,jump:true);
            route.Move(right,96,jump:true);
            route.Move(right,96,jump:true);

            At(41.3f,24,"Уступ в нижнем ходе");
            Return();
            route.Move(right,76,jump:true);
            Drink();
            route.Move(right,64,jump:true);
            route.Move(left,60,jump:true);
            route.Move(right,65,jump:true);
            route.Move(right,133,jump:true);
            route.Move(right,340);
            route.Move(right,127,jump:true);
            At(73.3f,21.6f,"Дальний подъём");
            Return();
            route.Move(right,85,jump:true);
            route.Move(left,40,jump:true);
            route.Move(left,2);
            route.Move(left,120,jump:true);

            // Прыжок в обычной форме, затем превращение в воздухе перед узким ходом.
            Drink();
            route.Move(left,82);
            Return();
            route.Move(left,39,jump:true);
            Drink();
            route.Move(left,111);
            Return();
            route.Move(left,72,jump:true);
            Drink();
            route.Move(left,133);
            route.Move(left,100,jump:true);
            route.Move(left,105,jump:true);
            route.Move(right,110,jump:true);
            route.Move(right,90,jump:true);
            Return();
            route.Move(right,100,jump:true);

            At(49.9f,44.8f,"Перед стальной стеной");
            Drink();
            route.Move(right,100);
            route.Move(right,60,53.35f,jump:true);
            Return();
            route.Move(right,210,sprint:true);
            route.Open("art:1,0:aherdprbd793hm6Z");
            route.Move(right,80,71.12f);
            route.Move(up,170);
            At(70.62f,52,"Лестница за стеной");
            route.Move(right,200,sprint:true);
            At(91.5f,52,"Дверь базы");
            route.Open("art:2,0:jXtjcOznXX5XYadc");
            route.Move(right,105,99.12f,sprint:true);
            route.Move(up,100);
            route.Move(right,85,103.92f);
            route.Move(up,120);
            route.Move(right,65);
            route.Open("art:2,0:D0s2HAKrAtF30ObO");
            route.Move(right,110);
            At(110.7f,52,"Запертое поле перед вентиляцией");
            UnlockField(route);
            route.Move(right,145);
            route.Move(right,39,jump:true);
            Drink();
            route.CrossInterior("art:3,0:gYipC2tcCCP7y1bH");
            route.Move(right,65);
            route.CrossInterior("art:back:1:3,0:1fRNHAoVGJKp9K3G");
            route.Move(right,20);
            route.Check(actor.level=="art" && actor.x>123 && actor.y>=55,"Выход из вентиляции");
            route.Move(right,330);
            route.Open("art:3,0:UhQsFYvW12vLNhYi");
            route.Move(zero,60);
            route.Move(right,170);
            At(150.10f,52.80f,"Подъём из-под люка");
            route.Move(left,7);
            Return();
            route.Move(zero,10);
            route.Move(right,19,jump:true);
            Drink();
            route.Move(right,155);
            route.Move(right,220);
            At(167.70f,46.40f,"Нижняя галерея с дронами");
            Return();
            route.Move(up,160);
            route.Move(left,30,165.98f);
            route.Move(zero,8);
            route.Move(zero,18,jump:true);
            Drink();
            route.Move(right,145);
            route.Move(right,200);
            route.Move(right,65,jump:true);
            route.Move(right,120);
            At(183.70f,48.80f,"Перед решёткой турели");
            Return();
            route.Move(zero,19,jump:true);
            Drink();
            route.Move(left,93);
            Return();
            route.Move(zero,19,jump:true);
            Drink();
            route.Move(right,305);
            route.Move(left,128);
            route.Move(right,180,189.5f);
            Return();
            route.Move(zero,10);
            route.Move(zero,17,jump:true);
            route.Move(up,140,47.2f);
            route.Move(right,95);
            At(193.90f,47.20f,"Дверь над запертым коридором");
            route.Open("art:5,0:P3tpBihNvF1HqT2u");
            route.Move(right,290);
            route.Move(left,25);
            route.Move(zero,8);
            route.Move(right,19,jump:true);
            Drink();
            route.Move(right,205);
            Return();
            route.Move(zero,8);
            route.Move(zero,17,jump:true);
            route.Move(up,140,53.6f);
            route.Move(right,70);
            route.Move(right,305,sprint:true);
            At(245.10f,53.60f,"Верхний коридор у стекла");
            route.Check(world.FindDoor("art:5,0:jajj3yEi7gMEb33S").Locked &&
                world.FindDoor("art:5,0:AMdefMF2HeyftKeh").Locked,"Обход не должен снимать замки нижнего коридора");
            CampaignFortArtilleryChecks.Run(route,Drink,Return);
            Debug.Log($"CampaignFortWalkChecks PASS {actor.Position}, применений зелья {uses}");
        }

        static void UnlockField(CampaignWalk route)
        {
            var world=route.world;
            var actor=route.walker;
            var security=FactoryContentSources.Security(world,actor.level);
            var panel=security.Panel("art:2,0:XTc540hu67dQQgcX");
            var gate=world.FindDoor("art:2,0:tLNak4pHgiU8mlYe");
            var other=world.FindDoor("art:2,0:mVrahVFL2BcrBjJN");
            var lower=world.FindDoor("art:5,0:AMdefMF2HeyftKeh");
            route.Check(panel is {kind:PanelKind.Locks,Difficulty:18} && panel.Available(world,actor,route.room) &&
                other.Locked && gate.Blocks && gate.Locked && lower.Blocks && lower.Locked &&
                gate.skillLock.kind==LockSkillRules.Panel && gate.skillLock.difficulty==7 && lower.skillLock.difficulty==7,
                "Терминал и замки форта");
            actor.progression.skills["science"]=20;
            var state=new PanelState();
            route.Check(security.AttemptPanel(world,panel,state,actor,new System.Random(1))==FactoryPanel.Result.Success,
                "Взлом терминала у поля");
            security.Unlock(world,panel.id);
            route.Check(!gate.Locked && gate.Blocks && other.Locked && lower.Locked,"Команда unlock группы 1");
            route.Open(gate.id);
        }
    }
}
