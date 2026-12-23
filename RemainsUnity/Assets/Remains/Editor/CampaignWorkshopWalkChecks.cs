using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using static UnityEngine.Vector2;

namespace Remains.Editor
{
    internal static class CampaignWorkshopWalkChecks
    {
        const string Level="workshop";
        public static void Run(WorldState world,ActorState actor,Action<string> finish,Action terminal)
        {
            using var route=CampaignWalk.Enter(world,actor,Level);
            route.Move(right,115,sprint:true);
            route.Check(FactoryContentSources.EnterCampaignArea(world,actor),"Вход в цех");
            finish("dialHelpCamp1");
            finish("dialHelpCamp2");
            UpperPassage(route);
            OpenShaft(route);
            CrossHall(route);
            Ventilation(route);
            LowerShaft(route);
            var perks=actor.progression.perks;
            bool learned=perks.TryGetValue("spell_port",out int rank);
            perks["spell_port"]=1;
            TurretRoom(route);
            if(learned)perks["spell_port"]=rank;
            else perks.Remove("spell_port");
            SupplyRoom(route);
            terminal();
            finish("dialHelpCamp3");
            route.Move(right,31);
            route.Move(zero,15);
            route.Move(up,140);
            route.Move(left,45,jump:true);
            route.Move(left,215,86.6f,sprint:true);
            route.Move(zero,20);
            CampaignReturnChecks.Return(route);
            Debug.Log("CampaignWorkshopWalkChecks PASS, от входа через турель к терминалу и обратно в лагерь. Гибель стражей имитирована, выданы зелье полёта, телепортация и мана.");
        }

        static void Press(CampaignWalk route,string buttonId)
        {
            var world=route.world;
            var button=world.mechanismButtons.Single(b=>b.id==buttonId);
            var use=new MechanismOperations(world).TryToggleDoors(route.walker,button,
                MechanismCatalogAsset.Load().Button(button.definition).CreateDefinition().interactionRadius,
                button.revision,"mechanism:"+button.id);
            route.Check(use.Changed && button.doors.All(id=>!world.FindDoor(id).Blocks),button.id+" "+use.Reason);
            route.Refresh();
        }

        static void TurretRoom(CampaignWalk route)
        {
            const string hall="workshop:1,2:";
            var world=route.world;
            route.Move(left,16);
            route.Move(zero,15);
            route.Move(zero,17,jump:true);
            route.Move(up,200,jump:true);
            route.Move(left,13);
            route.Move(up,150);
            route.Move(right,35);
            Press(route,hall+"qjWi8Rjc83u495Uu");

            // Заряд начинается на краю площадки, отпускание на лету напротив решётки.
            route.Move(left,38);
            route.Cast(new Vector2(44,10.8f),leftFrames:2);
            route.Move(up,60,jump:true);
            route.Move(right,230,59);
            route.Move(zero,465);
            route.Cast(new Vector2(59.4f,18.4f));
            route.Move(right,30);
            route.Move(right+down,300);
            route.Move(right,110);
            route.Move(zero,35);
            Press(route,hall+"DmIQVJ8h2DenyGOH");

            route.Move(down,85,drop:true);
            route.Move(zero,120);
            route.Cast(new Vector2(72,10));
            route.Move(zero,80);
            route.Move(left,50);
            route.Move(zero,620);
            route.Cast(new Vector2(68,2));
            route.Move(right,78);
            Press(route,hall+"An76h4kim0GZyhL5");
            route.Move(left,290);
            route.Open(hall+"zbXVeiwRpViptk1r");
            route.Move(left,130);
            route.Check(!world.campaign.workshopBypassed && FactoryContentSources.EnterCampaignArea(world,route.walker) &&
                world.campaign.workshopBypassed && world.FindDoor(hall+"window1b").Destroyed,"Отключение турели и разрушение стекла");
            route.Refresh();
            route.Move(right,83);
            route.Move(zero,17,jump:true);
            route.Move(up,70,jump:true);
            route.CrossInterior(CampaignRoute.WorkshopPassage);
        }

        static void SupplyRoom(CampaignWalk route)
        {
            route.Move(zero,25);
            route.Move(zero,17,jump:true);
            route.Move(up,78,jump:true);
            route.Move(right,300);
            route.Move(up,30);
            Press(route,"workshop:back:1:1,2:gCWutt3deiDFxLLk");
            route.Move(down,120,drop:true);
            route.Move(left,43);
            route.Move(zero,58);
            route.Move(right,160,80);
            route.CrossInterior("workshop:back:1:2,2:tKlUL2zu3jL3CzRc");
            route.Move(right,25);
            route.Check(FactoryContentSources.EnterCampaignArea(route.world,route.walker) &&
                route.world.campaign.workshopResupplied,"Пополнение припасов");
            route.Refresh();
            route.Move(right,410,107.1f);
            route.Move(down,90,drop:true);
            route.Move(left,30);
            var panel=FactoryContentSources.Security(route.world,Level).Panels.Single(p=>p.kind==PanelKind.Conversation);
            route.Check(panel.Available(route.world,route.walker,route.room),"Доступ к терминалу цеха");
        }

        static void BreakFloor(CampaignWalk route,int start,int row,int width,int health,params int[] strikes)
        {
            int index=row*10;
            foreach(int x in strikes)
            {
                route.StrikeTerrain(new Vector2(x,-10),++index);
                route.Refresh();
            }
            route.Check(Enumerable.Range(start,width).All(x=>route.world.wallBlocks.Any(b=>
                b.id==TerrainDurability.Key(Level,x,row) && b.maxHealth==health && b.Destroyed)),
                "Пролом настила в строке "+row);
        }

        static void UpperPassage(CampaignWalk route)
        {
            route.Move(right,290,sprint:true);
            route.Open("workshop:0,0:QzFXgL8ndjv5cnOS");
            route.Move(right,120,42.2f);
            route.Move(zero,20);
            route.Move(zero,15,jump:true);
            route.Move(up,100);
            route.Open("workshop:1,0:CukqAh2dEHnGuBqa");
            route.Move(up,70);
            route.Move(up+right,35);
            route.Move(right,162,60.7f,sprint:true);
            route.Move(zero,23);
            BreakFloor(route,75,68,3,40,0,6,-6);
            route.Move(zero,15);
            route.Move(right+down,160);
            route.Open("workshop:1,0:HDr7kf8fwVp6ZzeF");
            route.Move(right+down,320);
            route.Move(zero,40);
            route.Move(zero,16,jump:true);
            route.Move(right,60,jump:true);
            route.Move(zero,15);
            for(int i=0;i<6;i++)route.Move(zero,80,drop:true);
        }

        static void OpenShaft(CampaignWalk route)
        {
            var world=route.world;
            var actor=route.walker;
            route.Move(right,110,sprint:true);
            route.Open("workshop:2,0:NwMzO6j628Y5KPVY");
            route.Move(right,100,sprint:true);
            route.Open("workshop:2,0:OxjeuSVDIiaSPrtJ");
            route.Move(right,110,sprint:true);
            var skills=actor.progression.skills;
            bool hadRepair=skills.TryGetValue("repair",out var saved);
            skills["repair"]=20;
            route.Open("workshop:2,0:iWPfqz8EKAlUSnoM",true);
            if(hadRepair)skills["repair"]=saved;
            else skills.Remove("repair");
            route.Move(right,95,sprint:true);
            var button=world.mechanismButtons.Single(b=>b.id=="workshop:2,0:QpIToYnL1oFWRBtT");
            const string floor="workshop:2,0:iM3D0NitAV9ZtmFY";
            route.Check(button.doors.Count==4 && button.doors.Contains(floor) &&
                button.doors.All(id=>world.FindDoor(id).Blocks),"Исходные платформы группы a5");
            var use=new MechanismOperations(world).TryToggleDoors(actor,button,
                MechanismCatalogAsset.Load().Button(button.definition).CreateDefinition().interactionRadius,
                button.revision,"mechanism:"+button.id);
            route.Check(use.Changed && button.doors.All(id=>!world.FindDoor(id).Blocks),"Платформы a5 "+use.Reason);
            route.Refresh();
            route.Move(left,190,100.6f);
            route.Move(zero,90);
            route.Check(actor.y<32 && actor.y>29,"Спуск в зал под кнопкой a5");
        }

        static void CrossHall(CampaignWalk route)
        {
            void Run(int frames,bool jump=false)=>route.Move(left,frames,jump:jump,sprint:true);
            route.Move(left,34,jump:true);
            route.Move(zero,36,jump:true);
            route.Move(zero,59);
            Run(17);
            Run(40,true);
            Run(48,true);
            Run(20);
            Run(30,true);
            Run(40,true);
            Run(145);
            route.Move(zero,75,drop:true);
            Run(110);
            route.Open("workshop:1,1:gCG07hpozeUnZSrA");
            Run(110);
            route.Open("workshop:1,1:L2gkrwoECVlrkIC8");
            Run(55);
            Run(31,true);
            Run(61,true);
            route.Move(left,14);
            var button=route.world.mechanismButtons.Single(b=>b.id=="workshop:0,1:IPyEZ5cPV0w7n214");
            var platform=route.world.movingPlatforms.Single(p=>p.id==button.platformId);
            route.StartPlatform(button,platform);
            route.Move(left,23);
            // Платформа уже движется, когда персонаж сходит с края на неё.
            route.Move(zero,37);
            var boarding=route.PlatformPose(platform.id);
            float offset=route.walker.x-boarding.Anchor.x;
            route.Move(zero,473);
            var landing=route.PlatformPose(platform.id);
            route.Check(platform.segment.durationSeconds==8 && boarding.Moving && landing.Completed &&
                Mathf.Abs(platform.Start.x-landing.Anchor.x-20)<.01f &&
                Mathf.Abs(route.walker.x-landing.Anchor.x-offset)<.05f &&
                Mathf.Abs(route.walker.y-landing.SupportBounds.yMax)<.05f,
                $"Переправа {platform.id}, опора {boarding.Anchor} → {landing.Anchor}, смещение {offset}");
        }

        static void LowerShaft(CampaignWalk route)
        {
            const string shaft="workshop:0,2:";
            var actor=route.walker;
            var world=route.world;
            void Climb(string hatch,float height)
            {
                route.Move(zero,34,jump:true);
                route.Close(shaft+hatch);
                route.Move(zero,42);
                route.Check(Mathf.Abs(actor.y-height)<.01f,"Опора на люке "+hatch);
            }
            Climb("6Ix0KPJk9YiGgp7X",8);
            Climb("C0d737a3yeQgDu19",11.2f);
            route.Move(zero,12,jump:true);
            route.Open(shaft+"hBEqIRwt6vI5zqeT");
            route.Move(zero,50);
            Climb("hBEqIRwt6vI5zqeT",14.4f);
            route.Move(right+down,75);
            route.StrikeTerrain(new Vector2(99,-10),180);
            route.Refresh();
            route.Check(world.wallBlocks.Any(b=>b.id==TerrainDurability.Key(Level,21,18) && b.Destroyed),"Пролом в проходе над шахтой");
            route.Move(right+down,110);
            var controls=FactoryContentSources.CreateTrialControls(world);
            var visitors=new[]{actor};
            var plate=world.FindDoor(shaft+"plat7");
            route.Check(plate.Blocks && controls.Step(visitors,_=>10) && plate.open,"Датчик настила");
            // Изолируем проходимость. События смерти обрабатывают игровые механизмы.
            foreach(string id in WorkshopSignalChecks.GuardSequence)
            {
                var guard=world.Find(shaft+id);
                guard.health=0;
                guard.down=true;
                route.Check(controls.OnActorChanged(guard),"Гибель стража "+id);
            }
            route.Refresh();
            route.Move(right+down,55);
            route.Move(zero,7);
            var potion=SharedInventory.Create("item:potion_fly",1);
            actor.inventory.Add(potion);
            route.Check(ProgressionItemUse.TryCommit(world,actor,potion,"skill-book:workshop-flight",new System.Random(5)) &&
                Stimulants.Add(actor.progression,"ableFly")>0,"Применение зелья полёта");
            route.Move(up,124,jump:true);
            controls.Step(visitors,_=>13.1);
            route.Check(plate.Blocks && actor.y>=16,"Взлёт через открывшийся настил");
            const string door=shaft+"cByDhJey2V3f8kUs";
            var skills=actor.progression.skills;
            string skill=LockSkillRules.SkillId(world.FindDoor(door).skillLock.kind);
            bool trained=skills.TryGetValue(skill,out int prior);
            skills[skill]=20;
            route.Open(door,true);
            if(trained)skills[skill]=prior;
            else skills.Remove(skill);
            route.Move(left,155,16.5f);
            route.Move(zero,24);
            route.Check(world.FindDoor(shaft+"plat6").Blocks,"Поле до кнопки");
            Press(route,shaft+"RgXmQQes6yxJJcIT");
            route.Move(right,155,23.1f);
            route.Move(zero,85);
            route.Move(right,270,sprint:true);
            route.Check(Distance(actor.Position,new Vector2(41.1f,.8f))<.05f &&
                world.FindDoor("workshop:1,2:window1b").Blocks,"Путь от поля до бронестекла");
        }

        static void Ventilation(CampaignWalk route)
        {
            route.Move(left,160,6.65f);
            route.Move(zero,85);
            BreakFloor(route,7,36,2,150,0,6,-6,-6);
            route.Move(zero,95);
            route.Move(right,580,sprint:true);
            route.Move(zero,20);
            route.Move(up,120);
            route.Move(up+left,60);
            route.CrossInterior("workshop:0,1:wIWE6rENg5E2Tcon");
            for(int i=0;i<6;i++)route.Move(zero,65,drop:true);
            route.Move(left,190,14.5f,sprint:true);
            route.Move(zero,12);
            route.CrossInterior("workshop:back:1:0,2:gZHYFbVxB2JU5dko");
            route.Check(route.walker.level==Level && Distance(route.walker.Position,new Vector2(13.6f,4.8f))<.05f,
                "Возвращение из вентиляции к люкам");
        }
    }
}
