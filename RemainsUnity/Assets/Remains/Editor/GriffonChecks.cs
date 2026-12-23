using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class GriffonChecks
    {
        public static void Wave(WorldState world,string level,int index,double now)
        {
            var sources=new[]{
                "slaver1 slaver2 slaver3 vortex vortex vortex","zebra1 zebra2 zebra3 zebra4 msp msp",
                "merc1 merc2 merc3 merc4 merc5","alicorn1 alicorn2 alicorn1 alicorn3"
            }[index].Split(' ');
            var catalog=CreatureCatalog.Load();
            for(int i=0;i<sources.Length;i++)
            {
                var actor=world.Find($"{level}:0,0:wave:{index}:{i}");
                if(actor==null || catalog.Require(actor.actorType).sourceId!=sources[i] ||
                    actor.factoryEnemy.trialHero!=(index==3 && i==2))
                    throw new InvalidOperationException($"Волна {index+1}, {level}. Ожидался {sources[i]}, получен {actor?.actorType}.");
            }
            if(index==2 && (world.griffonOrdnance==null || !world.griffonOrdnance.TryGetValue(level,out var group) ||
                group.Count!=2 || !group.ContainsKey($"{level}:0,0:wave:2:2") || !group.ContainsKey($"{level}:0,0:wave:2:4")))
                throw new InvalidOperationException("Нет гранат у третьей волны "+level);
            if(world.trials[level].nextWaveAt!=(index==3?0:now+new[]{30,60,80}[index]))
                throw new InvalidOperationException("Срок следующей волны "+level);
        }

        public static void Trial(WorldState world,string level)
        {
            var catalog=CreatureCatalog.Load();
            var visitors=world.trials[level].remaining.Keys.Select(id=>world.Find(id)).ToArray();
            var ids=visitors.Select(a=>catalog.Require(a.actorType).sourceId).OrderBy(id=>id);
            if(!ids.SequenceEqual(new[]{"merc1","merc2","merc3","merc4","merc5"}) ||
                !visitors.Single(a=>catalog.Require(a.actorType).sourceId=="merc5").inventory.Any(i=>i.definition=="item:merc_note1" && i.count==1))
                throw new InvalidOperationException($"Охрана или записка {level}, {string.Join(",",ids)}");
            Debug.Log("GriffonChecks PASS "+level+" merc_note1");
        }

        public static void Gravity(WorldState world,string level,FactoryLevelRoot root)
        {
            RegionChecks.CheckPortals(root.Authoring,GriffonSupport.Trial);
            var room=root.Authoring.CreateLayout();
            room.BindLifts(world,level);
            if(room.lifts.Length!=1 || !Mathf.Approximately(room.GravityAt(room.lifts[0].Bounds.center),.2f))
                throw new InvalidOperationException("Поле пониженной гравитации "+level);
            var actor=new ActorState {id="test",owner="test",level=level,player=true,connected=true,health=100,
                anatomy="pony",Position=room.portals.Single(p=>p.Bounds.width>30).Destination};
            world.actors.Add(actor);
            var key=world.trials[level].remaining.Keys.Single(id=>world.Find(id).actorType=="merc3-antidrak");
            var controls=new TrialControls(world);
            TrialSensors.Bind(root,world,controls);
            void Step(double now,bool sees)
            {
                var guard=world.Find(key);
                guard.perception.securityAlert=sees;
                guard.target=sees?actor.id:null;
                controls.Step(new[]{actor},_=>now);
            }
            int Count()=>world.actors.Count(a=>a.level==level && a.actorType=="vortex");
            Step(1,true);Step(2,false);Step(3,true);Step(12,true);
            if(Count()!=1)throw new InvalidOperationException("Повторное подкрепление без новой цели "+level);
            world=StateJson.Copy(world);
            actor=world.Find(actor.id);
            controls=new TrialControls(world);
            TrialSensors.Bind(root,world,controls);
            Step(14,true);Step(15,false);Step(16,true);Step(18,false);Step(26,true);Step(30,false);Step(40,true);
            if(Count()!=3 || world.trials[level].remaining.Count!=4)throw new InvalidOperationException("Число вызванных дронов "+Count());
            Debug.Log($"GriffonChecks PASS {level}, 0,2 g, два портала, охранников 4, дронов 3");
        }

        static void CheckArm(ActorState actor,string source,Vector2 grip)
        {
            var prefab=UnityEditor.AssetDatabase.LoadAssetAtPath<Remains.Presentation.AtlasActorVisual>(
                "Assets/Remains/Prefabs/Actors/Creatures/"+source+".prefab");
            var view=UnityEngine.Object.Instantiate(prefab);
            try
            {
                view.Bind(actor);
                var arm=view.GetComponentsInChildren<SpriteRenderer>().Single(r=>r.gameObject!=view.gameObject);
                if(!arm.enabled || !arm.sprite || arm.flipY!=actor.weaponFlipY ||
                    (Vector2)arm.transform.position!=AtlasWeaponSockets.Anchor(actor) ||
                    Vector2.Distance(arm.transform.TransformPoint(new Vector2(grip.x,arm.flipY?-grip.y:grip.y)),WeaponPose.Mount(actor))>.001f)
                    throw new InvalidOperationException("Смещение оружия относительно лапы "+actor.actorType);
                actor.down=true;
                view.Draw();
                if(arm.enabled)throw new InvalidOperationException("Лапа после гибели "+actor.actorType);
                actor.down=false;
            }
            finally {UnityEngine.Object.DestroyImmediate(view.gameObject);}
        }

        static void Bombs(ActorState actor,ActorTypeDefinition type,RoomLayout room,int stock)
        {
            var profile=WeaponCatalog.Get("item:mercgr");
            if(profile.damage!=250 || profile.range!=4 || profile.damageType!="plasma" || profile.wallBlockDamage!=300 ||
                profile.grenadeFuseSeconds!=4 || type.raider.throwSkill!=(stock==4?1:1.6f))
                throw new InvalidOperationException("Параметры плазменной гранаты "+actor.actorType);
            var world=new WorldState();
            var target=new ActorState {id="player",player=true,connected=true,owner="one",level=actor.level,health=100,x=6};
            var second=new ActorState {id="guest",player=true,connected=true,owner="two",level=actor.level,health=100,x=-6};
            actor.target=target.id;
            world.actors.AddRange(new[]{actor,target,second});
            GriffonOrdnance.Register(world,actor);
            var ai=new NpcRaiderController(MovementSettings.Load(),new System.Random(104));
            for(int i=0;i<150 && actor.creature?.griffon?.attacking!=true;i++)
            {
                ai.Step(actor,type,target,true,room,1f/30);
                ai.EndFrame(1f/30);
            }
            if(actor.creature?.griffon is not {attacking:true,visibleTarget:true})
                throw new InvalidOperationException("Нет команды на бросок в бою "+actor.actorType);
            var random=new System.Random(104);
            var party=new[]{target,second};
            double now=0;
            bool Step()=>GriffonOrdnance.Step(world,party,_=>now,random);
            Step();
            var ammo=world.griffonOrdnance[actor.level][actor.id];
            if(ammo.next<50/30d || ammo.next>200/30d)throw new InvalidOperationException("Задержка броска");
            now=ammo.next;
            actor.creature.griffon.visibleTarget=false;
            if(Step())throw new InvalidOperationException("Бросок в невидимую цель");
            actor.creature.griffon.visibleTarget=true;
            double last=-10;
            for(int i=0;i<100;i++)
            {
                now=ammo.next;
                if(!Step())continue;
                var bomb=world.grenades.Last();
                if(Step() || now-last<3 || bomb.weapon!="item:mercgr" || bomb.remaining!=4 || bomb.attacker!=actor.id ||
                    bomb.owner!=target.owner || bomb.vx<=0 || world.grenades.Count!=ammo.spent)
                    throw new InvalidOperationException("Повтор или неверный бросок "+bomb.id);
                last=now;
                var flight=StateJson.Copy(bomb);
                flight.Velocity=Vector2.down*20;
                GrenadeRules.Step(flight,room,1);
                var contact=flight.Position;
                GrenadeRules.Step(flight,room,.25f);
                if(!flight.attached || flight.Position!=contact || flight.remaining<=0)
                    throw new InvalidOperationException("Граната не прилипла "+bomb.id);
                if(ammo.spent!=1)continue;
                world=StateJson.Copy(world);
                actor=world.Find(actor.id);
                actor.owner="two";
                GriffonOrdnance.Register(world,actor);
                ammo=world.griffonOrdnance[actor.level][actor.id];
                if(ammo.spent!=1 || Step())throw new InvalidOperationException("Повтор после загрузки "+bomb.id);
            }
            if(world.grenades.Count!=stock || world.grenades.Select(g=>g.id).Distinct().Count()!=stock)
                throw new InvalidOperationException("Расход гранат "+actor.actorType+" "+world.grenades.Count);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();
            var catalog=CreatureCatalog.Load();
            var room=new RoomLayout {id="flight",left=-20,right=20,bottom=-1,top=15,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-20,y=-1,width=40,height=1}}};
            RoomSurfaces.Prepare(room);
            int count=0;
            foreach(var entry in catalog.Creatures.Where(c=>c.sourceId.StartsWith("merc",StringComparison.Ordinal)))
            {
                var id=entry.actorType;
                var type=ActorTypes.Get(id);
                var actor=entry.spawn.Create(new TrainingPlacement {id="wings",type=id,facing=1},"level");
                actor.Position=Vector2.zero;
                actor.connected=true;
                actor.inventory.AddRange(entry.spawn.ReadInventory().Generate("world",actor.id));
                int stock=entry.sourceId=="merc3"?4:entry.sourceId=="merc5"?2:0;
                if(actor.inventory.Any(i=>i.definition=="grenade") || type.raider.stickyBombs!=stock)
                    throw new InvalidOperationException("Запас гранат "+id);
                if(stock>0)Bombs(actor.Copy(),type,room,stock);
                for(int i=0;i<60;i++)
                {
                    if(i==30)actor=StateJson.Copy(actor);
                    if(!GriffonFlight.Move(actor,type.raider,room,new Vector2(18,12),1f/30) || actor.pose!="jump")
                        throw new InvalidOperationException("Нет полёта "+id);
                    ActorPose.Advance(actor,1f/30);
                    actor.facing=i%2==0?1:-1;
                    var aim=actor.Position+new Vector2(9*actor.facing,Mathf.Sin(i*.2f)*5);
                    var preview=WeaponPose.PreviewAtlasAim(actor,aim);
                    WeaponPose.Aim(actor,aim,room);
                    var shot=WeaponPose.SampleRanged(actor);
                    if(i==32 || i==33)CheckArm(actor,entry.sourceId,type.raider.gripOffset);
                    if((preview.Muzzle-shot.Muzzle).sqrMagnitude>.000001f ||
                        Mathf.Abs((shot.Root-AtlasWeaponSockets.Anchor(actor)).magnitude-type.raider.gripOffset.magnitude)>.001f ||
                        Vector2.Dot((aim-shot.Muzzle).normalized,shot.Direction)<.9999f)
                        throw new InvalidOperationException($"Хват {id}, кадр {i}, направление {shot.Direction}, цель {aim}, ствол {shot.Muzzle}");
                }
                if(actor.x<.4f || actor.y<.2f)throw new InvalidOperationException($"Нет набора высоты {id} {actor.Position}");
                for(int i=0;i<120 && actor.creature.griffon.flying;i++)GriffonFlight.Move(actor,type.raider,room,null,1f/30);
                if(actor.creature.griffon.flying || Mathf.Abs(actor.y)>.01f)throw new InvalidOperationException("Посадка "+id);
                count++;
            }
            if(count!=32)throw new InvalidOperationException("Варианты грифонов "+count);
            Debug.Log($"GriffonChecks PASS, полёт, посадка, загрузка, гранаты и стрельба. Вариантов {count}");
        }
    }
}
