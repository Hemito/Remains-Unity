using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CaptiveChecks
    {
        const string Level=CampaignCaptives.Level;
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Пленники Фолс Спрингс. "+detail);
        }
        private static void Encounters(WorldState source,FactoryLevelRoot root,ActorState hero)
        {
            var areas=new CampaignAreas(root);
            var boss=source.Find(CampaignSearch.Butch).Copy();
            var guard=source.Find(CampaignCaptives.Overseer).Copy();
            var world=new WorldState {seed=source.seed,worldId=source.worldId,campaign=StateJson.Copy(source.campaign)};
            world.actors.Add(boss);
            world.actors.Add(guard);
            world.actors.Add(hero);
            var catalog=CampaignCatalog.Load();
            var encounter=root.Objects.Single(p=>p.Source.Id=="Y4p4ABcKPMFxeftl");
            string Track()=>areas.Music(world.campaign,Level,encounter.Room.Template);
            void Move(string id)=>hero.Position=CampaignAreas.AreaBounds(root.Objects.Single(p=>p.Source.Id==id)).center;
            void Read(string id)
            {
                Check(areas.Enter(world,hero,null,0),"Вход "+id);
                var other=hero.Copy();
                other.id="player:second";
                if(id==FallsSprings.Butch)
                {
                    Check(Track()=="pre_1" && CampaignMeeting.Local(world.campaign,hero)==null &&
                        FallsSprings.Wait(world.campaign,boss),"Начало встречи с Бучем");
                    Check(areas.Enter(world,hero,null,1/30d) && CampaignMeeting.Local(world.campaign,hero)!=null &&
                        CampaignMeeting.Focus(world.campaign,hero,null)==null,"Блокировка управления перед показом Буча");
                    Check(areas.Enter(world,other,null,2/30d) && CampaignProgress.Pending(world.campaign,Level)==null &&
                        CampaignMeeting.Focus(world.campaign,hero,null)==boss.Position &&
                        CampaignMeeting.Focus(world.campaign,other,id)==null,"Показ Буча до беседы только инициатору");
                    world.campaign=StateJson.Copy(world.campaign);
                    world.campaign.Validate();
                    var point=boss.Position;
                    boss.x+=1;
                    Check(areas.Enter(world,other,null,3/30d) && CampaignMeeting.Focus(world.campaign,hero,id)==point &&
                        CampaignMeeting.Focus(world.campaign,other,id)==null,"Точка показа Буча после загрузки");
                    boss.Position=point;
                    CampaignMeetingChecks.CameraFraming(hero,point);
                }
                Check(CampaignProgress.Pending(world.campaign,Level)==id,"Реплики "+id);
                Check(!areas.Enter(world,other,null),"Второй вход "+id);
                world.campaign=StateJson.Copy(world.campaign);
                world.campaign.Validate();
                if(id==FallsSprings.Butch)Check(FallsSprings.Wait(world.campaign,boss) && Track()=="pre_1","Буч атакует или нет музыки встречи после загрузки");
                if(id==FallsSprings.Overseer)Check(FallsSprings.Wait(world.campaign,guard),"Надзиратель атакует во время встречи");
                Check(CampaignProgress.Finish(world.campaign,Level,id,catalog,out int xp) && xp==0 &&
                    !CampaignProgress.Finish(world.campaign,Level,id,catalog,out _) && !areas.Enter(world,hero,null),
                    "Однократное завершение "+id);
            }
            Move("rw3x4sRJMgb1jd5h");
            Check(areas.Enter(world,hero,null),"Обход заставы");
            world.campaign=StateJson.Copy(world.campaign);
            Move("surfAR1");
            Check(!areas.Enter(world,hero,null),"Предупреждение после обхода заставы");
            world.campaign=StateJson.Copy(source.campaign);
            Read(FallsSprings.Warning);
            Move("cjIaQlTFlEOJVr34");
            Read(FallsSprings.Sewer);
            guard.target=hero.id;
            guard.damageSequence++;
            Check(!areas.Enter(world,hero,null) && !FallsSprings.Wait(world.campaign,guard),"Сценарий тревоги после урона");
            guard.damageSequence--;
            Read(FallsSprings.Overseer);
            Check(!FallsSprings.Wait(world.campaign,guard),"Надзиратель не вернулся в бой");
            Move("CQCEktKvkxeibeea");
            Read(FallsSprings.Approach);
            Move(encounter.Source.Id);
            boss.down=true;
            Check(!areas.Enter(world,hero,null) && Track()==null,"Встреча с поверженным Бучем");
            boss.down=false;
            Read(FallsSprings.Butch);
            Check(!FallsSprings.Wait(world.campaign,boss) && Track()==null && CampaignMeeting.Focus(world.campaign,hero,FallsSprings.Butch)==null,"Не завершилась встреча с Бучем");
            Move("BxTYqo4iLDj3cAnv");
            world.campaign.objectives[CampaignOrders.Paints]=new(){1};
            world.campaign.completed.Add(CampaignOrders.Paints);
            Read(FallsSprings.Stable);
            Check(world.campaign.paintKeyReady,"Нет пополнения запасов у входа в Стойло");
            Debug.Log("FallsSprings PASS. Пять зон, обход, надзиратель, музыка Буча, загрузка, повторный вход и пополнение.");
        }

        public static void Run(WorldState source,ActorState player)
        {
            var root=FactoryContentSources.Require(source,Level).GetComponent<FactoryLevelRoot>();
            var layout=FactoryContentSources.Security(source,Level);
            var room=root.Prepared.Physics;
            var world=new WorldState {seed=source.seed,worldId=source.worldId,campaign=StateJson.Copy(source.campaign)};
            var hero=player.Copy();
            hero.level=Level;
            Encounters(source,root,hero.Copy());
            FallsAlarmChecks.Run(source,root,hero);
            FallsSupplyChecks.Run(source);
            var locker=StateJson.Copy(source.containers.Single(c=>c.id==CampaignKeys.RaidersCase));
            locker.lockLevel=2;
            world.containers.Add(locker);
            world.actors.Add(hero);
            var cages=layout.Panels.Where(x=>x.kind==PanelKind.Captive).OrderBy(x=>x.Difficulty).ToArray();
            Check(cages.Length==12,"Расстановка "+cages.Length);
            var trigger=root.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out string id) && id=="raidersCapt");
            hero.Position=CampaignAreas.AreaBounds(trigger).center;
            Check(new CampaignAreas(root).Enter(world,hero,null) &&
                CampaignProgress.Finish(world.campaign,Level,CampaignCaptives.Intro,CampaignCatalog.Load(),out _),"Вступление");
            Check(cages[0].Difficulty==1 && cages.All(x=>x.ForWorld(world).RequiresHold),"Замки без ключа");
            var locksmith=hero.Copy();
            locksmith.inventory.RemoveAll(i=>i.definition is "item:screwdriver" or "screwdriver");
            locksmith.progression=new CharacterProgression();
            locksmith.progression.skills["science"]=20;
            var mechanical=cages[0];
            Check(mechanical.LockKind==LockSkillRules.Mechanical &&
                mechanical.Attempt(new PanelState(),locksmith,new System.Random(104))==FactoryPanel.Result.Locked,"Открытие без инструмента");
            locksmith.inventory.Add(SharedInventory.Create("item:screwdriver",1));
            locksmith.progression.skills["lockpick"]=8;
            Check(mechanical.Attempt(new PanelState(),locksmith,new System.Random(104))==FactoryPanel.Result.Success &&
                mechanical.Attempt(new PanelState{lockHealth=0},locksmith,new System.Random(104))==FactoryPanel.Result.Locked,"Механический замок");
            var overseer=source.Find(CampaignCaptives.Overseer)?.Copy();
            Check(overseer!=null,"Нет надсмотрщика "+CampaignCaptives.Overseer+" "+string.Join(",",source.actors.Where(x=>x.level==Level && x.inventory.Any(i=>i.definition=="item:key_raiders")).Select(x=>x.id)));
            var key=overseer.inventory.Single(x=>x.definition=="item:key_raiders");
            world.actors.Add(overseer);
            hero.Position=overseer.Position;
            overseer.health=0;
            overseer.down=true;
            var inventory=new SharedInventory(world);
            Check(inventory.PrepareClaim("rescue-key",InventorySource.BodyId(overseer.id),key.id,hero,out var reason),"Подбор "+reason);
            Check(!world.campaign.raiderKey && locker.lockLevel==2,"Ранний доступ");
            CampArenaChecks.CheckAccess(world,hero,"bossraider2",false);
            inventory.CommitGrant(world.pendingGrants.Single());
            CampArenaChecks.CheckAccess(world,hero,"bossraider2",true);
            Check(world.campaign.raiderKey && locker.lockLevel==0,"Нет доступа к ящику после выдачи");
            int xp=0,points=0,reputation=world.campaign.reputation;
            var random=new System.Random(104);
            for(int i=0;i<cages.Length;i++)
            {
                if(i==6)
                {
                    world=StateJson.Copy(world);
                    world.campaign.Validate();
                    hero=world.Find(player.id);
                    Check(world.campaign.freedCaptives.Count==6,"Загрузка");
                }
                var cage=cages[i].ForWorld(world);
                Check(!cage.RequiresHold && cage.Attempt(new PanelState{lockHealth=0},hero,random)==FactoryPanel.Result.Success,
                    "Замок с ключом "+cage.id);
                bool reached=false;
                for(int y=-9;y<=9 && !reached;y++)
                    for(int x=-9;x<=9;x++)
                    {
                        hero.Position=cage.area.center+new Vector2(x,y)*.2f;
                        if(ActorTerrainMotion.IsClear(room,Anatomy.Movement(hero),hero.Position) && cage.Available(world,hero,room))
                        {reached=true;break;}
                    }
                Check(reached,"Нет места рядом "+cage.id+" "+cage.area);
                var attempt=new InteractionAttempt(world,hero,0,0);
                Check(attempt.MatchesPanel(world,hero,cage,room),"Первое нажатие "+cage.id);
                Check(layout.AttemptPanel(world,cage,new PanelState(),hero,random)==FactoryPanel.Result.Success,"Отпирание");
                var award=CampaignCaptives.Rescue(world.campaign,cage.id);
                xp+=award.experience;
                points+=award.points;
                Check(!attempt.MatchesPanel(world,hero,cage,room) && CampaignCaptives.Rescue(world.campaign,cage.id)==default,"Повторная выдача");
            }
            world.campaign.Validate();
            Check(xp==16000 && points==1 && world.campaign.reputation==reputation+5 && world.campaign.Done(CampaignCaptives.Id,1),"Награда");
            Debug.Log($"CaptiveChecks PASS. Клеток {cages.Length}, после загрузки выдано всего {xp} опыта и {points} ОН.");
        }
    }
}
