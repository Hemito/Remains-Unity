using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class UltraCueChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Сигналы Ультра-стража. "+detail);
        }

        static void CheckTargets()
        {
            var room=new RoomLayout {id="arena",right=40,top=20,platforms=Array.Empty<RoomSurface>(),ladders=Array.Empty<RoomLadder>(),
                ultraArenas=new() {{"boss",Vector2.zero}}};
            var boss=new ActorState {id="boss",owner="one",level=room.id,x=15,y=4,health=3600,actorType="bossultra",
                creature=new NpcCreatureState {ultra=new UltraCombat()}};
            ActorState Player(string id,float x)=>new ActorState {id=id,owner=id,level=room.id,x=x,y=4,player=true,connected=true,health=100};
            var first=Player("one",12);
            var second=Player("two",18);
            var players=new[]{second,first};
            var world=new WorldState();world.actors.Add(boss);world.actors.AddRange(players);
            var owners=new[]{"one","two"};
            var rule=new StableProximityOwnershipRule();
            var authority=new OwnershipService(rule);
            var mind=boss.creature.ultra;
            var random=new System.Random(104);
            var motion=ActorTypes.Get(boss.actorType).motion;
            ActorState Pick(float dt=1f/30)=>UltraCombat.SelectTarget(boss,world.Find(boss.target),room,players,rule,dt);
            void Step(float dt)
            {
                mind.Track(boss,motion,room,Pick(dt),dt,random);
                authority.Reassign(world,owners);
            }
            Check(Pick()==first,"Порядок игроков изменил выбор при равном расстоянии");
            Step(0);
            int generation=boss.generation;
            mind.phase=UltraCombat.Phase.Relocate;mind.ticks=60;
            for(int i=0;i<120;i++)
            {
                first.Position=boss.Position-Vector2.right*3;
                second.Position=boss.Position+Vector2.right*(i%2==0?2.9f:3.1f);
                Step(1f/60);
            }
            Check(mind.ticks==0 && boss.owner==first.owner && boss.generation==generation,"Дрожание поз передало босса");
            second.Position=boss.Position+Vector2.right;
            mind.phase=UltraCombat.Phase.Aim;mind.ticks=30;
            Check(Pick()==first,"Передача во время прицеливания");
            mind.phase=UltraCombat.Phase.Burst;mind.ticks=50;
            Check(Pick()==first,"Передача внутри залпа");
            mind.phase=UltraCombat.Phase.Relocate;mind.ticks=53;
            Check(Pick()==first && Pick(3f/30)==second,"Переход через замер при пропуске такта");
            Step(1f/30);
            Step(1f/60);
            Check(boss.owner==first.owner,"Передача до такта замера");
            Step(1f/60);
            Check(boss.owner==second.owner && boss.generation==generation+1 && mind.ticks==51,"Нет передачи на замере");
            mind.phase=UltraCombat.Phase.Burst;mind.ticks=50;
            second.down=true;Check(Pick(0)==first,"Захват игрока в нокдауне");second.down=false;
            second.connected=false;Check(Pick(0)==first,"Захват отключённого игрока");second.connected=true;
            second.level="hub";Check(Pick(0)==first,"Захват на другом уровне");second.level=room.id;
            second.x=42;Check(Pick(0)==first,"Захват за пределами комнаты");
            first.health=0;Step(0);Check(boss.target==null,"Пустая арена сохранила цель");
            first.health=100;Step(0);
            Check(boss.target==first.id && boss.owner==first.owner,"Не возобновлена атака после возвращения");
            Debug.Log("UltraTargets PASS");
        }

        public static void Run()
        {
            UltraOrdnanceChecks.Run();
            CheckTargets();
            WeaponRigs.Load();
            var root=new GameObject("Сигналы Ультра-стража");
            try
            {
                var session=root.AddComponent<CoopSession>();
                var target=new ActorState {id="listener",player=true,connected=true,level="hub",actorType="pony",health=100,x=6,y=1};
                var boss=new ActorState {id="boss",actorType="bossultra",owner="one",level=target.level,x=4,y=1,
                    health=3600,weaponInventoryVersion=1,creature=new NpcCreatureState {ultra=new UltraCombat()}};
                var world=new WorldState();world.actors.Add(target);world.actors.Add(boss);
                typeof(CoopSession).GetProperty("World").SetValue(session,world);
                typeof(CoopSession).GetProperty("LocalActorId").SetValue(session,target.id);
                var room=new RoomLayout {id="hub",right=40,top=20,platforms=Array.Empty<RoomSurface>(),ladders=Array.Empty<RoomLadder>(),
                    ultraArenas=new() {{boss.id,Vector2.zero}}};
                var geometry=new SimulationGeometry(_=>room);
                geometry.Reconcile(world);
                var controller=new ProjectileController(session,geometry,(_,_,_)=>{});
                var orders=new WorldVisualOrderTable();orders.Reconcile(world,target.level);
                var effects=root.AddComponent<LaserImpactEffects>();effects.Initialize(session,controller,orders);
                var audio=root.AddComponent<GameplayAudio>();
                audio.Initialize(session,new WeaponReloadController(session),root.AddComponent<Camera>());
                var cues=new UltraCues(effects,audio);
                var random=new System.Random(104);
                var motion=ActorTypes.Get(boss.actorType).motion;
                int flashes=0,sounds=0;
                cues.Played+=message=>{if(message.StartsWith("flash "))flashes++;else sounds++;};
                foreach(UltraCombat.Attack kind in Enum.GetValues(typeof(UltraCombat.Attack)))
                {
                    var pilot=boss.creature.ultra;
                    pilot.phase=UltraCombat.Phase.Aim;pilot.attack=kind;pilot.volley++;
                    pilot.ticks=kind==UltraCombat.Attack.Gas?15:kind==UltraCombat.Attack.Grenades?5:30;
                    pilot.LockSight(target);
                    float locked=pilot.sightX;
                    int count=flashes;
                    while(pilot.ticks>0)
                    {
                        target.x+=.03f;
                        bool sent=pilot.Track(boss,motion,room,target,1f/30,random);
                        bool pulse=pilot.ticks%5==1 && kind!=UltraCombat.Attack.Grenades;
                        if(kind!=UltraCombat.Attack.Plasma)Check(pilot.sightX==locked,"Потеря фиксированной цели");
                        else if(pilot.ticks%10==1)Check(pilot.sightX>locked,"Плазма перестала следить за целью");
                        int before=flashes;
                        cues.Observe(world.worldId,boss);
                        if(pulse)
                        {
                            Check(sent,"Пропуск сетевого обновления");
                            var replica=StateJson.Copy(boss);
                            replica.owner="two";replica.generation++;
                            cues.Observe(world.worldId,replica);
                            var view=root.GetComponentInChildren<LaserImpactView>();
                            string key=kind==UltraCombat.Attack.Plasma?"pfeUI:3049":kind==UltraCombat.Attack.Gas?"pfeUI:3055":"pfeUI:3063";
                            var catalog=ExportedContentCatalog.Load();
                            Check(view!=null && view.Artwork.sprite==catalog.FrameSprite(catalog.Resource(key).frames[0]),"Кадр "+key);
                            var delta=(Vector2)view.transform.position-new Vector2(pilot.sightX,pilot.sightY);
                            bool plasma=kind==UltraCombat.Attack.Plasma;
                            Check(Mathf.Abs(delta.x)<=(plasma?.5f:1) && delta.y>=0 && delta.y<=(plasma?.4f:1),"Разброс "+delta);
                            effects.Step(.101f);
                            Check(root.GetComponentInChildren<LaserImpactView>()==null,"Не погасла вспышка");
                        }
                        Check(flashes-before==(pulse?1:0),$"Сигнал {kind} на такте {pilot.ticks}");
                    }
                    Check(flashes-count==(kind==UltraCombat.Attack.Grenades?0:kind==UltraCombat.Attack.Gas?3:6),"Число вспышек "+kind);
                }
                var turning=boss.creature.ultra;
                boss.facing=-1;
                turning.phase=UltraCombat.Phase.Burst;turning.attack=UltraCombat.Attack.Grenades;
                turning.turnTicks=15;turning.ticks=120;
                turning.LockSight(target);
                turning.Track(boss,motion,room,target,16f/30,random);
                Check(boss.facing==-1 && turning.turnTicks==15,"Разворот во время бросков");
                turning.attack=UltraCombat.Attack.Plasma;
                for(int t=1;t<=15;t++)
                {
                    if(t==8)
                    {
                        boss=StateJson.Copy(boss);
                        boss.owner="two";boss.generation++;
                        turning=boss.creature.ultra;
                    }
                    turning.Track(boss,motion,room,target,1f/30,random);
                    Check(boss.facing==(t<15?-1:1),"Разворот на такте "+t);
                }
                foreach(var gun in new[]{UltraCombat.Gun,UltraCombat.BoostedGun})
                {
                    boss.inventory.Add(new ItemStack {id=gun,definition=gun,count=1,weaponState=new WeaponItemState()});
                    Check(WeaponInventory.Select(boss,gun,out var reason),reason);
                    NpcWeaponAim.Apply(boss,boss.Position+Vector2.left);
                    Check(boss.facing==1,"Пушка развернула корпус "+gun);
                    boss.attackBusy=true;boss.attackId="reload-"+gun;
                    boss.npcWeaponAction=NpcWeaponActions.Prepare(boss);
                    Check(boss.npcWeaponAction?.kind==NpcWeaponActions.Reload,"Не началась перезарядка "+gun);
                    cues.Observe(world.worldId,boss);
                    boss.owner=boss.owner=="two"?"one":"two";boss.generation++;
                    cues.Observe(world.worldId,StateJson.Copy(boss));
                    boss.attackBusy=false;
                }
                var voices=root.GetComponentsInChildren<AudioSource>();
                Check(sounds==2 && voices.Length==2,"Повторы звука "+sounds);
                foreach(var voice in voices)Check(voice.clip==AudioClipSource.Load("exported:sound_weapon:45"),"Клип laser_r");
                Debug.Log($"UltraCues PASS flashes={flashes} reloads={sounds}");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
