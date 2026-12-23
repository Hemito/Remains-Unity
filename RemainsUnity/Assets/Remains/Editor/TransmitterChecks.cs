using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Persistence;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TransmitterChecks
    {
        static void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Передатчик. "+context);
        }

        static void CheckMounts()
        {
            var map=new RoomFile {Width=3,Height=3};
            void Test(string top,string middle,string bottom,string type,int direction,float dx,float dy)
            {
                map.Layers[RoomLayers.Solid]=new[]{top,middle,bottom};
                var feet=new Vector2(1.2f,.82f);
                string mount=TransmitterPlacement.Mount(map,ref feet,out int facing);
                Check(mount==type && facing==direction && feet==new Vector2(1.2f+dx,.82f+dy),
                    $"Крепление {top}/{middle}/{bottom}, тип {mount}, направление {facing}, точка {feet}.");
            }
            Test("###","#.#","###",Transmitter.Standing,1,0,0);
            Test("###","#.#","...",Transmitter.Ceiling,1,0,.2f);
            Test("...","#.#","...",Transmitter.Wall,1,-.08f,0);
            Test("...","..#","...",Transmitter.Wall,-1,.08f,0);
            Check(TransmitterPlacement.Clear(map,new Vector2(1.2f,.82f)) &&
                !TransmitterPlacement.Clear(map,new Vector2(1.4f,.82f)),"Зазор над ящиком.");
        }

        static void CheckFall()
        {
            var room=new RoomLayout {id="transmitter",left=-5,right=5,bottom=-1,top=6,
                platforms=new[]{new RoomSurface {x=-5,y=-1,width=10,height=1}},ladders=Array.Empty<RoomLadder>()};
            RoomSurfaces.Prepare(room);
            var settings=MovementSettings.Load();
            foreach(string type in new[]{Transmitter.Wall,Transmitter.Ceiling,Transmitter.Standing})
            {
                var device=new ActorState {id="mount",actorType=type,anatomy=type,y=2,health=20};
                for(int i=0;i<60;i++)TransmitterFall.Step(device,room,settings,1f/30);
                Check(Mathf.Abs(device.y-(type==Transmitter.Standing?0:2))<.001f && device.vy==0 &&
                    !TransmitterFall.Step(device,room,settings,1f/30),$"Снятие опоры {type}, y={device.y}, vy={device.vy}.");
            }
        }

        static void CheckShelf()
        {
            var room=new RoomLayout {id="transmitter",left=-5,right=5,bottom=-1,top=6,
                platforms=new[]{new RoomSurface {x=-5,y=-1,width=10,height=1}},ladders=Array.Empty<RoomLadder>()};
            RoomSurfaces.Prepare(room);
            var settings=MovementSettings.Load();
            var world=new WorldState();
            var box=new ContainerState {id="chest",level=room.id,width=1.2f,height=.8f,hasPhysicalBody=true,movable=true};
            world.containers.Add(box);
            foreach(int rate in new[]{30,60,144})
            {
                float dt=1f/rate;
                var device=new ActorState {id="device",actorType=Transmitter.Standing,anatomy=Transmitter.Standing,
                    level=room.id,y=box.height+.02f,health=20};
                box.held=false;box.x=0;
                BodyTopSurfaces.Update(room,world,room.id);
                for(int i=0;i<rate;i++)TransmitterFall.Step(device,room,settings,dt);
                Check(Mathf.Abs(device.y-box.height)<.0002f && device.vy==0,
                    $"Передатчик над сундуком при {rate} Гц. Низ {device.y:R}, верх опоры {box.height:R}.");
                box.held=true;
                BodyTopSurfaces.Update(room,world,room.id);
                Check(TransmitterFall.Step(device,room,settings,dt) && device.vy<0 && device.y<box.height,
                    "Захваченный телекинезом ящик всё ещё поддерживает прибор.");
                box.x=2;box.held=false;
                BodyTopSurfaces.Update(room,world,room.id);
                for(int i=0;i<rate;i++)TransmitterFall.Step(device,room,settings,dt);
                Check(device.x==0 && Mathf.Abs(device.y)<.0002f && device.vy==0 &&
                    !TransmitterFall.Step(device,room,settings,dt),
                    $"Остановка на полу при {rate} Гц. Высота {device.y:R}, скорость {device.vy:R}.");
            }
            Debug.Log("TransmitterShelf PASS 30, 60, 144");
        }

        static void CheckWave()
        {
            Remains.Presentation.ExplosionEffects.LoadEffect("NecroNoise").Validate();
            var clip=GameAssets.Load<ExplosionAnimationAsset>("Presentation/NecroNoiseAnimation").CreateArtwork();
            Check(clip.frames.Length==9 && clip.framesPerSecond==30,"Длительность necronoise.");
            for(int i=0;i<clip.frames.Length;i++)
            {
                var frame=clip.frames[i];
                Check(frame.name==(i+1).ToString() && frame.pixelsPerUnit==150 &&
                    frame.rect==new Rect(i%3*564,i/3*564,564,564) &&
                    frame.pivot==new Vector2(282,282),"Кадр necronoise "+i);
            }
        }

        static void CheckDamage(WorldState world,ActorState device)
        {
            var player=new ActorState {id="receiver",player=true,connected=true,health=100,
                actorType="pony",level=device.level};
            var center=device.Position+Vector2.up*.2f;
            var bounds=new Rect(center-Vector2.one*12,Vector2.one*24);
            float At(float distance)
            {
                player.Position=center+Vector2.right*distance-Vector2.up*(Anatomy.Movement(player).height*.75f);
                return Transmitter.Damage(device,player,bounds);
            }
            Check(At(0)==20 && Mathf.Approximately(At(4),20) && Mathf.Approximately(At(6),10) && At(8)==0,"Дистанция.");
            var clip=Remains.Presentation.GameplayAudio.TransmitterClip();
            Check(clip.samples>0 && clip==AudioClipSource.Load("exported:sound_unit:21"),"Шум передатчика.");
            var exposure=new TransmitterExposure();
            var ids=new System.Collections.Generic.List<string>{device.id};
            var waves=new System.Collections.Generic.List<float>();
            exposure.Wave+=(source,alpha)=>
            {
                Check(source==device && Transmitter.Origin(source)==center,"Центр волны.");
                waves.Add(alpha);
            };
            int pulses=0;
            bool Contact(ActorState receiver,string id,string type,float amount)
            {
                Check(receiver==player && type==DamageTypes.Necrotic && Mathf.Approximately(amount,10),"Импульс.");
                pulses++;
                return true;
            }
            At(6);
            for(int i=0;i<20;i++)exposure.Step(world,player,bounds,ids,.1f,Contact);
            Check(pulses==2 && Mathf.Approximately(exposure.Gain,1),"Частота импульсов и нарастание звука.");
            Check(waves.Count==4 && waves.Select((v,i)=>Mathf.Approximately(v,.05f+i*.25f)).All(ok=>ok),
                "Волны должны выходить каждые 15 кадров с нарастающей яркостью.");
            At(15);
            exposure.Step(world,player,new Rect(center-Vector2.one*22,Vector2.one*44),ids,1,Contact);
            Check(waves.Count==5 && Mathf.Approximately(waves[4],.5f),"Задержка кадра или яркость дальней волны.");
            Check(pulses==2 && Mathf.Approximately(exposure.Gain,.5f),"Звук вне зоны урона.");
            exposure.Step(world,player,new Rect(player.Position-Vector2.one,Vector2.one*2),ids,.1f,Contact);
            Check(exposure.Gain==0,"Звук через границу комнаты.");
            var damage=new DamageReceiver(new PrototypeDamageRule());
            Check(damage.ApplyContact(player,"pulse",DamageTypes.Necrotic,At(0)) && player.health<100,"Некротический урон.");
            Check(Transmitter.Damage(device,player,new Rect(-10,-10,1,1))==0,"Другая комната.");
            Check(damage.ApplyContact(device,"destroy",DamageTypes.Bullet,1000) && device.down &&
                ActorPresence.Hidden(device) && At(0)==0,"Отключение после разрушения.");
            exposure.Step(world,player,bounds,ids,.1f,Contact);
            Check(exposure.Gain==0 && waves.Count==5 && pulses==2,"Импульс после разрушения.");
        }

        static void CheckIntro(WorldState world)
        {
            const string level=Transmitter.IntroLevel,dialogue=Transmitter.Intro;
            FactoryContentSources.Prepare(world,level);
            try
            {
                var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
                var trigger=root.Objects.Single(p=>p.Source.Id==Transmitter.IntroZone);
                var device=root.Objects.Single(p=>p.Source.Id=="canterTransm1");
                var actor=new ActorState {id="visitor",actorType="pony",anatomy="pony",level=level,health=100,
                    player=true,connected=true,progression=new CharacterProgression()};
                actor.Position=Runtime.CharacterSelectionProbe.Approach(root,trigger,actor);
                var other=actor.Copy();other.id="other";
                var zones=new CampaignAreas(root);
                var broken=StateJson.Copy(world);
                var damage=new DamageReceiver(new PrototypeDamageRule());
                Check(damage.ApplyContact(broken.Find(device.Id),"early-shot",DamageTypes.Bullet,1000) &&
                    !zones.Enter(broken,actor,null,0) && !zones.Enter(StateJson.Copy(broken),other,null,2) &&
                    !broken.campaign.conversations.Contains(dialogue),"Раннее разрушение не выключило зону.");
                var copy=StateJson.Copy(world);
                Check(zones.Enter(copy,actor,null,0) && !zones.Enter(copy,other,null,0) &&
                    CampaignMeeting.Local(copy.campaign,actor)!=null && CampaignMeeting.Local(copy.campaign,other)==null &&
                    CampaignProgress.Pending(copy.campaign,level)==null,"Вход двух участников.");
                Check(zones.Enter(copy,other,null,1d/30) && CampaignProgress.Pending(copy.campaign,level)==null &&
                    zones.Enter(copy,other,null,2d/30) && CampaignProgress.Pending(copy.campaign,level)==dialogue,
                    "Начало реплик.");
                var state=StateJson.Copy(copy).campaign;
                state.Validate();
                var target=world.Find(device.Id).Position;
                foreach(int page in new[]{0,1,2,1,0})
                {
                    var focus=CampaignMeeting.Focus(state,actor,dialogue,page);
                    Check((page==1?focus==target:!focus.HasValue) &&
                        CampaignMeeting.Focus(state,other,dialogue,page)==null &&
                        CampaignMeeting.Focus(state,actor,null,page)==null,"Камера на реплике "+page);
                }
                CampaignMeetingChecks.CameraFraming(actor,target);
                copy.campaign=state;
                Check(CampaignProgress.Finish(state,level,dialogue,CampaignCatalog.Load(),out int xp) && xp==0 &&
                    !zones.Enter(copy,actor,null,1) && CampaignMeeting.Focus(state,actor,dialogue,1)==null,
                    "Повтор при входе или из журнала.");
                state.Validate();
                Debug.Log($"TransmitterIntro PASS {device.Id}, перестановка страниц, камера, два участника, загрузка, раннее разрушение.");
            }
            finally{FactoryContentSources.Discard(world,level);}
        }

        public static void Run()
        {
            CheckWave();
            CheckMounts();
            CheckFall();
            CheckShelf();
            foreach(string level in new[]{"canter","minst"})
            {
                var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
                world.worldId="33000000000000000000000000000104";
                MechanismPersistence.Prepare(world,()=>{});
                ContainerAppearancePersistence.Prepare(world,()=>{});
                FactoryPreparation.CreateRegion(world,level);
                LevelTimeMigration.Prepare(world,new[]{level});
                NpcLayout Read()
                {
                    FactoryContentSources.Prepare(world,level);
                    try
                    {
                        var room=FactoryContentSources.Require(world,level);
                        var root=room.GetComponent<FactoryLevelRoot>();
                        var layout=RoomNpcContent.Read(room,level);
                        var devices=layout.actors.Where(a=>Transmitter.IsDevice(a.actorType)).ToArray();
                        int points=root.Objects.Count(p=>p.Source.Type==TransmitterPlacement.Source);
                        int shelves=devices.Count(d=>d.id.EndsWith(":transmitter",StringComparison.Ordinal));
                        Debug.Log($"Передатчики {level}. Точек {points}, устройств {devices.Length}, на мебели {shelves}, "+
                            string.Join(", ",devices.GroupBy(d=>d.actorType).Select(g=>g.Key+" "+g.Count())));
                        if(level=="minst")Check(points==14 && devices.Length==14,"Министерство.");
                        else
                        {
                            var point=root.Objects.Single(p=>p.Source.Id=="canterTransm1");
                            var start=devices.Single(d=>d.id==point.Id);
                            Check(start.actorType==Transmitter.Ceiling && start.Position==point.Position+Vector2.up*.22f &&
                                devices.Length>shelves && devices.Length-shelves<points,"Обязательная точка входа "+point.Id);
                        }
                        Check(devices.All(d=>d.health==20 && !ActorTypes.Get(d.actorType).bodyInventory),
                            "Здоровье или инвентарь "+level);
                        return layout;
                    }
                    finally{FactoryContentSources.Discard(world,level);}
                }
                var first=Read();
                Check(NpcContentInstaller.Apply(world,first),"Установка "+level);
                if(level==Transmitter.IntroLevel)CheckIntro(world);
                var device=world.actors.First(a=>Transmitter.IsDevice(a.actorType));
                var composer=new WorldTickComposer();
                var guest=StateJson.Copy(world);
                Check(composer.Next(world,_=>true)==null,"Начальное состояние "+level);
                CheckDamage(world,device);
                var tick=composer.Next(world,_=>true);
                Check(tick!=null,"Потеряно разрушение "+device.id);
                WorldTickApplier.Apply(guest,StateJson.FromJson<WorldTick>(StateJson.ToJson(tick)));
                Check(guest.Find(device.id) is {down:true,health:<=0} broken && ActorPresence.Hidden(broken) &&
                    StateJson.ToJson(broken)==StateJson.ToJson(device),"Состояние получателя "+device.id);
                var saved=StateJson.Copy(guest);
                var next=Read();
                string[] Positions(NpcLayout layout)=>layout.actors.Where(a=>Transmitter.IsDevice(a.actorType))
                    .Select(a=>a.id+" "+a.actorType+" "+a.x+" "+a.y+" "+a.facing).ToArray();
                Check(Positions(first).SequenceEqual(Positions(next)) && !NpcContentInstaller.Apply(saved,next) &&
                    ActorPresence.Hidden(saved.Find(device.id)),"Повторная установка "+level);
            }
            Debug.Log("TransmitterChecks PASS");
        }
    }
}
