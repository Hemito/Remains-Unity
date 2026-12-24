using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class FishChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Рыбы. "+detail);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            try
            {
                foreach(string level in new[]{"sewer","canter"})
                {
                    FactoryPreparation.CreateRegion(world,level);
                    LevelTimeMigration.Prepare(world,new[]{level});
                    FactoryContentSources.Prepare(world,level);
                    var source=FactoryContentSources.Require(world,level);
                    var root=source.GetComponent<FactoryLevelRoot>();
                    var batch=RoomContentBatch.Read(source,level);
                    RoomContentInstaller.Apply(world,batch);
                    Check(!RoomContentInstaller.Apply(world,batch),level+" повтор установки");
                    var layout=root.Prepared.Grid.Layout;
                    var text=layout.Write();
                    Check(Remains.RoomFormat.FactoryLayoutReader.Read(text,level).WaterEncounters,level+" загрузка");
                    var plans=FactoryRandomEncounters.Plan(root).Where(p=>p.Unit=="fish").ToArray();
                    var group=plans.Select(p=>world.Find(level+":"+p.LocalId)).ToArray();
                    Check(group.All(a=>a!=null && (level=="sewer"?a.actorType is "fish1" or "fish2":a.actorType=="fish3")),
                        level+" виды");
                    int wet=group.Count(f=>root.Prepared.Physics.WaterAt(f.Position,Anatomy.Movement(f).height)==WaterDepth.Swimming);
                    int fat=group.Sum(f=>InventoryJournal.Count(f,"item:fishfat"));
                    Debug.Log($"FishRandom {level} count={group.Length} wet={wet} fat={fat}");
                    Check(group.Length==(level=="sewer"?69:19) && wet==group.Length,level+" подводные точки");
                    if(level=="sewer")Report(world,group);
                    else Check(fat==0,"Мутировавшие рыбы");
                    WaterChecks.Check(source,true);
                    layout.WaterEncounters=false;
                    var old=layout.Write();
                    Check(!Remains.RoomFormat.FactoryLayoutReader.Read(old,level).WaterEncounters &&
                        !FactoryRandomEncounters.Plan(root).Any(p=>p.Unit=="fish"),level+" ранее созданная расстановка");
                    layout.WaterEncounters=true;
                }
            }
            finally{FactoryContentSources.Clear();}
            Debug.Log("FishChecks PASS");
        }

        static void Report(WorldState world,ActorState[] group)
        {
            var player=new ActorState{id="diver",owner="collector",player=true,connected=true,health=100,
                actorType="pony",level="hub",progression=new CharacterProgression()};
            world.actors.Add(player);
            const string id="collectFishfat";
            world.campaign.objectives.Add("storyStable",new(){1});
            var hub=RoomLayout.Load("hub",world);
            var point=hub.stations.Single(s=>s.kind==CampDialogue.Doctor);
            player.Position=new Vector2(point.x,point.y);
            HubTrade.Quote Request()=>HubTrade.Offers(player,TradePage.Orders,world,point).Single(q=>q.quest==id);
            bool Submit(string op)=>HubTrade.TryCommit(world,player,point,hub,Request().key,op);
            Check(Submit("accept-fat"),"Взять поручение");
            player.level="sewer";
            var loot=new SharedInventory(world);
            foreach(var fish in group)
            {
                var item=fish.inventory.SingleOrDefault(i=>i.definition=="item:fishfat");
                if(item==null)continue;
                player.Position=fish.Position;
                fish.down=true;fish.health=0;
                Check(loot.PrepareClaim("pick-"+fish.id,InventorySource.BodyId(fish.id),item.id,player,out var reason),"Подбор "+reason);
                loot.CommitGrant(world.pendingGrants.Single());
                if(InventoryJournal.Count(player,"item:fishfat")==20)break;
            }
            world=StateJson.Copy(world);
            player=world.Find("diver");
            player.level="hub";player.Position=new Vector2(point.x,point.y);
            Check(Request().delivered==20 && Submit("report-fat") && HubTrade.Caps(player)==500 &&
                InventoryJournal.Count(player,"item:fishfat")==0 && world.campaign.completed.Contains(id),"Сдача двадцати порций");
            Debug.Log("FishReport PASS 20");
        }

        public static void CheckLevel(WorldState world,string level,int expected)
        {
            var fish=world.actors.Where(a=>a.level==level && a.actorType is "fish1" or "fish2" or "fish3").ToArray();
            var room=RoomLayout.Load(level,world);
            int wet=fish.Count(f=>room.WaterAt(f.Position,Anatomy.Movement(f).height)==WaterDepth.Swimming);
            Debug.Log($"FishLevel {level} count={fish.Length} wet={wet} fat={fish.Sum(f=>InventoryJournal.Count(f,"item:fishfat"))}");
            Check(wet==expected && fish.Length==expected,level+" расстановка "+fish.Length);
            foreach(var actor in fish)
            {
                Check((actor.actorType=="fish3")==(level=="minst"),level+" вариант "+actor.id);
                int fat=InventoryJournal.Count(actor,"item:fishfat");
                Check(actor.actorType switch {"fish1"=>fat<=1,"fish2"=>fat==1,_=>fat==0},actor.id+" жир "+fat);
            }
            if(level!="raiders")return;
            var donor=fish.First(f=>f.actorType=="fish2");
            var copy=StateJson.Copy(world);
            var corpse=copy.Find(donor.id);
            corpse.down=true;corpse.health=0;
            var player=new ActorState{id="diver",owner="collector",player=true,connected=true,health=100,
                actorType="pony",level=level,Position=corpse.Position,progression=new CharacterProgression()};
            copy.actors.Add(player);
            var loot=new SharedInventory(copy);
            var item=corpse.inventory.Single(i=>i.definition=="item:fishfat");
            Check(loot.PrepareClaim("fat",InventorySource.BodyId(corpse.id),item.id,player,out var reason),"Подбор "+reason);
            loot.CommitGrant(copy.pendingGrants.Single());
            Check(InventoryJournal.Count(player,"item:fishfat")==1 && InventoryJournal.Count(corpse,"item:fishfat")==0,"Выдача");
            Motion(donor.Copy());
        }

        static void Motion(ActorState fish)
        {
            var room=new RoomLayout{id="pool",left=0,right=15,bottom=-1,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface{x=0,y=-1,width=15,height=1}},
                water=RoomWater.Create(new[]{"~~~~~~~~~~.....","~~~~~~~~~~.....","~~~~~~~~~~....."},1)};
            RoomSurfaces.Prepare(room);
            fish.level=room.id;fish.Position=new Vector2(1,1);fish.Velocity=Vector2.zero;
            var prey=new ActorState{id="swimmer",actorType="pony",level=room.id,health=500,connected=true,player=true,x=13};
            var type=ActorTypes.Get(fish.actorType);
            var controller=new NpcCreatureController();
            bool Step()=>controller.Step(fish,type,prey,prey.Position,room,null,1f/60);
            Check(!Step(),"Цель на берегу");
            prey.x=6;prey.y=.5f;
            AttackEvent hit=null;
            for(int i=0;i<420 && hit==null;i++)
            {
                if(i==32)fish=StateJson.Copy(fish);
                if(Step() && NpcNaturalAttack.Begin(fish,prey))hit=NpcNaturalAttack.Complete(fish,prey,room);
            }
            Check(hit!=null && hit.naturalAttackTarget==prey.id && fish.x>4,"Плавание и укус "+fish.Position);
            fish.creature.mode="dash";
            fish.attackCooldown=0;
            Check(NpcNaturalAttack.Begin(fish,prey),"Начало броска");
            var dash=NpcNaturalAttack.Complete(fish,prey,room);
            Check(dash.naturalAttackVariation==1,"Двойной урон броска");
            NpcNaturalAttack.ValidateEvent(dash,fish);
            fish.creature.mode="idle";
            bool rejected=false;
            try{NpcNaturalAttack.ValidateEvent(dash,fish);}catch(InvalidOperationException){rejected=true;}
            Check(rejected,"Двойной урон без броска");
            fish.Position=new Vector2(13,5);fish.Velocity=Vector2.zero;
            prey.x=14;
            for(int i=0;i<30;i++)Step();
            Check(fish.y<4 && fish.vy<0,"Падение вне воды");
            Debug.Log("FishMotion PASS");
        }
    }
}
