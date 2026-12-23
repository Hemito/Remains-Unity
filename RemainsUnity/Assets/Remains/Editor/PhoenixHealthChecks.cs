using System;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PhoenixHealthChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Здоровье жар-феникса: "+detail);
        }

        public static void Run()
        {
            WeaponCatalog.Load();
            var room=new RoomLayout {id="hub",left=0,right=40,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=0,y=-1,width=40,height=1}}};
            RoomSurfaces.Prepare(room);
            var hero=new ActorState {id="player:phoenix",owner="guest",connected=true,player=true,health=100,
                Position=new Vector2(18,0),level=room.id,progression=new CharacterProgression {perkPoints=4}};
            var combat=new PhoenixCombat();
            var pet=new PhoenixFriendship {friend=hero.id,combat=combat};
            var world=new WorldState {campaign=new CampaignState {phoenix=pet}};
            world.actors.Add(hero);
            PhoenixHealth.Call(pet,hero);
            var hp=pet.health;
            Check(PhoenixHealth.Maximum(hero)==50 && hp.fraction==.5f,"начальные 25/50");
            var gun=new AttackEvent {id="round",attacker="npc",weapon="npc-shot",level=room.id};
            hp.Hit(pet,hero,gun);
            Check(Mathf.Abs(hp.fraction*50-13)<.001f,"прямое попадание");
            var cookie=SharedInventory.Create(PhoenixFriendship.Cookie,2);
            var whistle=SharedInventory.Create(PhoenixFriendship.Whistle,1);
            InventoryStacks.Add(hero,cookie);InventoryStacks.Add(hero,whistle);
            Check(new StandardItemActions().Action(cookie)==StandardItemActions.FeedPet,"действие печенья");
            hero.inventoryReservations[cookie.id]=2;
            Check(!PhoenixHealth.Feed(world,hero,cookie.id,0,room),"резерв");
            hero.inventoryReservations.Clear();
            Check(PhoenixHealth.Feed(world,hero,cookie.id,0,room) && hp.fraction==1 &&
                !PhoenixHealth.Feed(world,hero,cookie.id,1,room),"лечение до максимума");
            hp.Hit(pet,hero,new AttackEvent {id="laser",attacker="npc",weapon="energy",level=room.id});
            Check(Mathf.Abs(hp.fraction*50-44)<.001f && !PhoenixHealth.Feed(world,hero,cookie.id,0,room) &&
                InventoryJournal.Count(hero,PhoenixFriendship.Cookie)==1,"лазер и повтор команды");
            combat.Step(world,hero,room,world.actors,1,1f/30,_=>throw new InvalidOperationException());
            var pose=new PhoenixPose {sequence=3,level=hero.level,friend=hero.id,world=world.worldId,branch=world.branchId};
            var sample=new PhoenixExposure {sample=3,interaction=new InteractionAttempt(world,hero,0,.1),rate=3,until=1};
            bool Apply()=>sample.Apply(world,hero,room,pose,1);
            Check(Apply() && Mathf.Abs(hp.fraction*50-44.6f)<.001f && !Apply(),"доза до защиты, повтор интервала");
            sample.until=1.05;
            Check(Apply() && Mathf.Abs(hp.fraction*50-44.9f)<.001f,"перекрывающиеся интервалы");
            sample.until=1.2;
            sample.rate=float.NaN;Check(!Apply(),"некорректная доза");
            sample.rate=3;pet.recalled=true;Check(!Apply(),"отзыв");pet.recalled=false;
            pose.deaths=1;Check(!Apply(),"другая жизнь");pose.deaths=0;
            pose.friend="other";Check(!Apply(),"другой владелец");pose.friend=hero.id;
            hero.down=true;Check(!Apply(),"владелец без сознания");hero.down=false;
            sample.rate=20;Check(Apply() && Mathf.Abs(hp.fraction*50-48.9f)<.001f,"доза 20");
            sample.until=1.3;Check(Apply() && hp.fraction==1,"предел здоровья");
            hp.fraction=44f/50;
            var point=PhoenixHealth.Bounds(combat.flight.Position).center;
            var blast=new AttackEvent {id="boom",attacker=hero.id,weapon="grenade",level=room.id,
                sourcePlayer=true,endX=point.x,endY=point.y,progressionDamageMultiplier=.2f};
            var behind=StateJson.Copy(blast);
            behind.id="behind";behind.originX=behind.endX=point.x-2;
            float beforeCover=hp.fraction;
            ExplosionRules.Record(world,behind,Array.Empty<string>(),true,
                cover:new[]{new GrenadeCoverVolume(new Rect(point.x-1,point.y-1,.25f,2))});
            Check(hp.fraction==beforeCover,"взрыв за укрытием");
            float expected=ExplosionRules.Damage(150,6,0,blast.id,"phoenix:"+hero.id)*.25f*.2f;
            ExplosionRules.Record(world,blast,Array.Empty<string>(),true);
            Check(Mathf.Abs(hp.fraction*50-(44-expected))<.001f,"свой взрыв и защита");
            blast=StateJson.Copy(blast);blast.id="lethal";blast.progressionDamageMultiplier=5;
            ExplosionRules.Record(world,blast,Array.Empty<string>(),true);
            Check(hp.remaining==30 && hp.fraction==0 && !combat.Active && hp.deaths==1 &&
                !PhoenixHealth.Feed(world,hero,cookie.id,1,room) &&
                PhoenixCompanion.Toggle(pet,hero,whistle.id,0,room)==PhoenixCompanion.Result.Recovering,"гибель");
            hero.connected=false;PhoenixCompanion.Advance(pet,hero,7);
            hero.connected=true;PhoenixCompanion.Advance(pet,hero,12);
            pet=StateJson.Copy(pet);hp=pet.health;hp.Validate(pet);
            Check(hp.remaining==18,"сохранение и остановка при отключении");
            PhoenixCompanion.Advance(pet,hero,17.99);
            Check(hp.fraction==0,"раннее возрождение");
            PhoenixCompanion.Advance(pet,hero,.02);
            Check(hp.fraction==.5f && hp.remaining==0,"перерождение");
            var catalog=ProgressionCatalog.Original;
            Check(!catalog.BuyPerk(hero.progression,"empathy"),"куплен раньше уровня");
            hero.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(14);
            float max=PhoenixHealth.Maximum(hero);
            Check(Mathf.Abs(max-(50+6*(hero.progression.Level-1)))<.001f && hp.fraction==.5f,"масштабирование");
            for(int rank=1;rank<=3;rank++)
            {
                Check(catalog.BuyPerk(hero.progression,"empathy"),"не куплен ранг "+rank);
                float before=hp.fraction;
                hp.Hit(pet,hero,gun);
                Check(Mathf.Abs((before-hp.fraction)*max-(12-rank*4)*(1-rank*.2f))<.001f,"защита ранга "+rank);
            }
            Check(!catalog.BuyPerk(hero.progression,"empathy") && hero.progression.perkPoints==1,"предел рангов");
            hero.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(29);
            max=PhoenixHealth.Maximum(hero);
            PhoenixHealth.Call(pet,hero);
            Check(Mathf.Abs(hp.fraction*max-Math.Min(100,max/2))<.001f,"предел восстановления");
            Debug.Log("PhoenixHealth PASS: пуля, лазер, взрыв, резерв, печенье, смерть, загрузка, 30 секунд и три ранга Эмпатии.");
        }
    }
}
