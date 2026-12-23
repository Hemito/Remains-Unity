using System;
using System.Linq;
using Remains.Content;
using Remains.Gameplay;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignDroneChecks
    {
        static void Check(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException("Мега-Дрон. "+message);
        }

        public static void Patrol(WorldState world,FactoryLevelRoot root)
        {
            var patrol=FactoryRandomEncounters.Plan(root).Where(p=>p.Unit=="dron").ToArray();
            Check(patrol.Length==55,"План патрулей seed 104, дронов "+patrol.Length);
            foreach(var p in patrol)
            {
                var actor=world.Find("encl:"+p.LocalId);
                Check(actor!=null && actor.actorType==p.Variant && (p.Variant!="dron3" || p.EnemyType==9),"Тип патруля "+p.LocalId);
            }
            Check(RandomEncounterRules.DroneVariant(9,()=>.249)=="dron1" && RandomEncounterRules.DroneVariant(9,()=>.25)=="dron2" &&
                RandomEncounterRules.DroneVariant(9,()=>.5)=="dron3" && RandomEncounterRules.DroneVariant(9,()=>.999)=="dron3" &&
                RandomEncounterRules.DroneVariant(11,()=>.999)=="dron2","Шансы вариантов");
            var room=RoomLayout.Load("encl",world);
            var spark=world.actors.First(a=>a.level=="encl" && a.actorType=="dron3" &&
                room.BoundsAt(a.Position).Contains(a.Position+Vector2.right*10) &&
                RoomVisibility.Clear(room,a.BodyPosition+Vector2.up*(Anatomy.Movement(a).height*.5f),
                    a.Position+Vector2.right*10+Vector2.up*ActorTypes.Get(a.actorType).perception.targetHeight)).Copy();
            Check(spark.factoryEnemy?.baseHealth==60 && ProgressionCatalog.Original.DefeatExperience(spark)==600,"Электрический дрон");
            var user=new ActorState {id="drone-target",owner="peer",health=100,connected=true,player=true,level="encl",actorType="pony"};
            var start=spark.Position;
            var settings=ActorTypes.Get(spark.actorType).motion;
            var mind=new DroneCombat();
            var gun=WeaponCatalog.Get(DroneCombat.Spark);
            int hits=0;
            for(int t=0;t<100;t++)
            {
                spark.Position=start;
                user.Position=start+Vector2.right*10;
                if(!mind.Step(spark,settings,room,user,1f/30))continue;
                var shot=CreatureSpells.Shot(spark,user,gun.id,room);
                Check(shot!=null && gun.damageType==DamageTypes.Electric,"Электрический разряд");
                shot.sourceOwner="owner";
                RangedShotPreparation.ValidateOwner(shot,spark,world.worldId,gun,new SmoothWeaponRecoilRule());
                ProjectileLaunch.PrepareOwnerLaunch(shot,gun,.5f,.5f);
                RangedShotPreparation.ValidateReceived(StateJson.Copy(shot),world.worldId);
                hits++;
            }
            var fresh=spark.Copy();
            fresh.Velocity=Vector2.zero;
            var receiver=new DamageReceiver(new PrototypeDamageRule(),null,new TypeHitProtectionRule(a=>DamageTargetContact.InRoom(a,room)));
            var incoming=new AttackEvent {id="evade",level=fresh.level,attacker=user.id,weapon=gun.id,speed=gun.projectileSpeed,endX=1};
            while(EquippedArmorProtection.Roll("drone-hit",incoming.id,fresh.id)<.15)incoming.id+="x";
            Check(receiver.Apply(fresh,incoming,true) && fresh.health==spark.health && fresh.Velocity.x==0 &&
                Mathf.Abs(fresh.Velocity.y)>0 && fresh.creature.drone.evadeTicks==45,"Уход в сторону от разряда");
            fresh=StateJson.Copy(fresh);
            Check(!receiver.Apply(fresh,incoming,true),"Повтор разряда после загрузки");
            incoming.id+="next";incoming.progressionDamageMultiplier=8;
            Check(receiver.Apply(fresh,incoming,true) && fresh.health<spark.health,"Попадание во время восстановления");
            for(int t=0;t<45;t++)fresh.creature.drone.Step(fresh,settings,room,null,1f/30);
            Check(fresh.creature.drone.evadeTicks==0,"Восстановление без цели");
            Check(hits==6,"Две очереди разрядов "+hits);
            Debug.Log("Патруль Анклава PASS, 6 разрядов, "+string.Join(", ",patrol.GroupBy(p=>p.Variant).Select(g=>g.Key+" ×"+g.Count())));
        }
        private sealed class BeforeArmor : IHitProtectionRule
        {
            public float Resolve(ActorState target,AttackEvent attack,float incomingDamage)=>incomingDamage;
        }

        private static void CheckBlasts(ActorState boss,ActorState drone,ActorState player)
        {
            var guard=drone.Copy();
            guard.id="guard";
            guard.orders=NpcOrders.PlayerFaction;
            var rat=new ActorState {id="rat",level=boss.level,actorType="rat",health=100};
            var arena=new WorldState {actors={boss,drone,guard,rat,player}};
            var damage=new DamageReceiver(new PrototypeDamageRule(),protection:new BeforeArmor());
            foreach(string weapon in new[]{DroneCombat.Grenade,WeaponCatalog.Get(DroneCombat.Rocket).impactBlast})
            {
                var attack=new GrenadeState {id="test:"+weapon,weapon=weapon,attacker=boss.id,level=boss.level}.Attack();
                var saved=StateJson.Copy(ExplosionRules.Record(arena,attack,arena.actors.Select(a=>a.id),false));
                Check(saved.npcDamageMultipliers is {Count:2} && saved.npcDamageMultipliers[boss.id]==.25f &&
                    saved.npcDamageMultipliers[drone.id]==.25f && saved.players.Contains(player.id),"Стороны взрыва "+weapon);
                var plain=StateJson.Copy(saved);
                plain.npcDamageMultipliers=null;
                foreach(var actor in arena.actors)
                {
                    var copy=actor.Copy();
                    copy.Position=Vector2.zero;
                    copy.health=2000;
                    var control=copy.Copy();
                    Check(GrenadeRules.Resolve(copy,saved,damage,copy.Position) &&
                        GrenadeRules.Resolve(control,plain,damage,control.Position),"Нет взрыва "+weapon+" для "+actor.id);
                    float baseline=2000-control.health;
                    float multiplier=actor==boss || actor==drone ? .25f : 1f;
                    Check(baseline>0 && Mathf.Abs(2000-copy.health-baseline*multiplier)<.001f &&
                        !GrenadeRules.Resolve(copy,saved,damage,copy.Position),"Ошибка урона "+weapon+" для "+actor.id);
                }
            }
            Debug.Log("Мега-Дрон PASS, граната и ракета, четверть урона своим, полный остальным.");
        }

        public static void Run(WorldState source,RoomLayout room)
        {
            var root=FactoryContentSources.Require(source,"mbase").GetComponent<FactoryLevelRoot>();
            var chest=root.Objects.Single(p=>p.Room.Template.Template=="remains:mbase:konets" && p.Source.Type=="remains:obj:basechest");
            var container=source.containers.Single(c=>c.id==chest.Id);
            Check(container.lootCategory=="chest" && (int)container.extensions["sourceLockType"]==2,"Тип замка сундука базы");
            CampaignPowerChecks.Run(source,"mbase");
            var fields=DroneEncounter.Fields(root,out var marker);
            Check(marker!=null && fields.Count==3,"Нет конечной комнаты и трёх полей");
            var world=StateJson.Copy(source);
            var boss=world.Find(marker.Id);
            Check(boss?.actorType==DroneCombat.Boss && boss.factoryEnemy?.baseHealth==5000,"Нет босса или неверное здоровье "+marker.Id);
            var player=new ActorState {id="drone-target",owner="peer",health=100,connected=true,player=true,level="mbase",actorType="pony"};
            player.Position=boss.Position+Vector2.left*4;
            var guest=StateJson.Copy(player);guest.id="guest";guest.owner="second";
            var controls=FactoryContentSources.CreateTrialControls(world);
            Check(controls.Drones!=null && fields.All(p=>world.FindDoor(p.Id) is {open:false}),"Открытый проход до боя");
            int rockets=0;
            bool Shot(AttackEvent attack)
            {
                Check(attack.weapon==DroneCombat.Rocket && attack.attacker==boss.id,"Чужая ракета");
                rockets++;
                return true;
            }
            double now=0;
            var party=new[]{player,guest};
            bool Tick(double t){now=t;return controls.Drones.Step(world,party,_=>now,Shot);}
            Tick(0);Tick(119d/30);
            Check(world.campaign.droneBattle is {serial:0,ticks:119},"Ранний запуск или двойной темп");
            Check(Tick(4) && world.campaign.droneBattle.serial==1,"Нет первого помощника на такте 120");
            Check(!Tick(4),"Дубль помощника");
            var battle=world.campaign.droneBattle;
            var random=new System.Random(104);
            string Spawn(int n)=>DroneEncounter.Spawn(world,boss,n,random);
            battle.burst=3;battle.throwDelay=0;battle.attack=100;
            void Advance(int count)=>battle.Step(world,boss,player,count/30d,Shot,Spawn,random);
            int before=world.grenades.Count;
            Advance(1);
            world=StateJson.Copy(world);boss=world.Find(marker.Id);battle=world.campaign.droneBattle;
            Advance(19);
            Check(world.grenades.Count==before+2 && battle.burst==1,"Нарушена серия после загрузки");
            Advance(1);
            var last=world.grenades.Last();
            Check(world.grenades.Count==before+3 && last.remaining==2 && last.weapon==DroneCombat.Grenade,"Нет третьей гранаты");
            var sticky=StateJson.Copy(last);
            sticky.Velocity=Vector2.down*20;
            GrenadeRules.Step(sticky,room,1);
            var point=sticky.Position;
            GrenadeRules.Step(sticky,room,.25f);
            Check(sticky.attached && sticky.Position==point && sticky.remaining>0,"Граната не прилипла");
            Advance(2800);
            Check(rockets>0 && battle.serial==5 && battle.children.Count==5,"Не сработали ракеты или ограничение помощников");
            Check(DroneCombat.Closest(boss,room,party)==player,"Цель Мега-Дрона в комнате");
            var touch=NpcNaturalAttack.Definition(boss.actorType);
            Check(touch.damageType==DamageTypes.Electric && touch.damage==100 && touch.bypassDodge==1,
                "Урон корпусом и подавление уклонения");
            var striker=boss.Copy();
            var victim=player.Copy();
            victim.Position=boss.Position+Vector2.up*(Anatomy.Movement(boss).height+.01f);
            Check(!NpcNaturalAttack.Begin(striker,victim),"Контакт выше корпуса");
            victim.Position=boss.Position;
            Check(NpcNaturalAttack.Begin(striker,victim),"Нет касания");
            victim.Position+=Vector2.left*4;
            Check(NpcNaturalAttack.Complete(striker,victim,room)==null,"Контакт после расхождения");
            striker.attackCooldown=0;
            victim.Position=boss.Position;
            Check(NpcNaturalAttack.Begin(striker,victim),"Нет второго касания");
            var strike=NpcNaturalAttack.Complete(striker,victim,room);
            Check(strike!=null && strike.naturalAttackVariation is >=-.2f and <=.2f,"Разброс контактного урона");
            NpcNaturalAttack.ValidateEvent(strike,striker);
            Check(DroneCombat.Closest(boss,room,new[]{guest,player})==player,"Равная дистанция зависит от порядка группы");
            guest.Position=boss.Position+Vector2.left*2;
            Check(DroneCombat.Closest(boss,room,party)==guest,"Преследование дальнего игрока");
            guest.health=0;
            Check(DroneCombat.Closest(boss,room,party)==player,"Цель без здоровья");
            guest.health=100;
            guest.Position=player.Position;
            var pursuing=boss.Copy();
            var mind=new DroneCombat();
            var profile=ActorTypes.Get(pursuing.actorType).motion;
            for(int i=0;i<30;i++)mind.Step(pursuing,profile,room,player,1f/30);
            Check(pursuing.x<boss.x-1 && mind.tick==110,"Нет преследования");
            // Compare the speed caps on the same tick, away from contact and already at speed.
            float Chase(ActorState prey)
            {
                var copy=boss.Copy();
                copy.Velocity=Vector2.left*10;
                new DroneCombat().Step(copy,profile,room,prey,1f/30);
                return copy.Velocity.magnitude;
            }
            var jumper=player.Copy();
            jumper.airJumpUsed=true;
            jumper.vy=-3;
            float normal=Chase(player);
            Check(normal>0 && Mathf.Approximately(Chase(jumper),normal),"Прыжок ускоряет преследователя");
            var airborne=jumper.Copy();
            airborne.flightActive=true;
            ActorPose.CopyMotion(StateJson.Copy(airborne),jumper);
            var writer=new Mirror.NetworkWriter();
            writer.Write(new Remains.Networking.PoseMessage {flightActive=jumper.flightActive,airJumpUsed=false});
            writer.Write(new Remains.Networking.PoseMessage {flightActive=false,airJumpUsed=true});
            var reader=new Mirror.NetworkReader(writer.ToArraySegment());
            Check(reader.Read<Remains.Networking.PoseMessage>() is {flightActive:true,airJumpUsed:false} &&
                reader.Read<Remains.Networking.PoseMessage>() is {flightActive:false,airJumpUsed:true},
                "Передача полёта отдельно от воздушного прыжка");
            Check(Mathf.Abs(Chase(jumper)-normal*1.6f)<.001f,"Нет ускорения при полёте");
            jumper.level="hub";
            ActorPose.CopyMotion(airborne,jumper);
            Check(!jumper.flightActive,"Полёт перенесён между уровнями");
            Debug.Log($"Мега-Дрон PASS, предел скорости за пешей целью {normal}, за летящей {Chase(airborne)}.");
            foreach(string type in new[]{"dron1","dron2"})
            {
                var helper=world.actors.FirstOrDefault(x=>x.actorType==type && battle.children.Contains(x.id))?.Copy();
                Check(helper!=null,"Не вызван "+type);
                helper.Position=boss.Position;
                var remote=player.Copy();
                remote.Position=helper.Position+Vector2.left*10;
                var pilot=new DroneCombat();
                var settings=ActorTypes.Get(type).motion;
                string gun=DroneCombat.Gun(type);
                var def=WeaponCatalog.Get(gun);
                int hits=0;
                for(int i=0;i<130;i++)
                {
                    helper.Position=boss.Position;
                    if(!pilot.Step(helper,settings,room,remote,1f/30))continue;
                    var shot=CreatureSpells.Shot(helper,remote,gun,room);
                    Check(shot!=null,"Нет выстрела "+gun);
                    shot.sourceOwner="owner";
                    RangedShotPreparation.ValidateOwner(shot,helper,"world",def,new SmoothWeaponRecoilRule());
                    ProjectileLaunch.PrepareOwnerLaunch(shot,def,.5f,.5f);
                    RangedShotPreparation.ValidateReceived(StateJson.Copy(shot),"world");
                    ProjectileLaunch.Create(shot,def);
                    if(++hits==def.magazineSize)pilot=StateJson.Copy(pilot);
                }
                Check(hits==def.magazineSize*2,"Перезарядка "+gun+" выстрелов "+hits);
            }
            var drone=world.Find(battle.children[0]);
            CheckBlasts(boss,drone,player);
            drone.health=0;drone.down=true;
            Advance(1);
            Check(battle.serial==6 && battle.children.Count==5 && !battle.children.Contains(drone.id),"Не восполнился отряд");
            controls=FactoryContentSources.CreateTrialControls(world);
            boss.health=1;
            Check(!controls.OnActorChanged(boss) && fields.All(p=>!world.FindDoor(p.Id).open),"Поля открыты при живом боссе");
            var damage=new DamageReceiver(new PrototypeDamageRule());
            Check(damage.SelfDestruct(boss,"drone:terminal") && MachineDestruction.Pending(boss) && !ActorPresence.Hidden(boss) &&
                !TrialProgress.IsDefeatedEnemy(boss) && !controls.OnActorChanged(boss),"Поля открыты в момент попадания");
            Check(!damage.SelfDestruct(boss,"drone:again") && boss.Velocity==Vector2.zero,"Повторная гибель");
            var wreck=boss.Position;
            PassiveActorMotion.Step(boss,room,.25f,MovementSettings.Load());
            Check(boss.Position==wreck,"Корпус упал до окончания разрушения");
            Check(MachineDestruction.Step(boss,2) && !controls.OnActorChanged(boss),"Не сохранено начало разрушения");
            world=StateJson.Copy(world);
            boss=world.Find(marker.Id);
            boss.owner=guest.owner;
            controls=FactoryContentSources.CreateTrialControls(world);
            Check(boss.creature.breakup==90 && fields.All(p=>!world.FindDoor(p.Id).open),"Потерян отсчёт после загрузки");
            for(int i=0;i<89;i++)MachineDestruction.Step(boss,1f/30);
            Check(MachineDestruction.Pending(boss) && !controls.OnActorChanged(boss) &&
                fields.All(p=>!world.FindDoor(p.Id).open),"Защита снята на 149 кадре");
            Check(MachineDestruction.Step(boss,1f/30) && ActorPresence.Hidden(boss) &&
                TrialProgress.IsDefeatedEnemy(boss) && !MachineDestruction.Step(boss,1),"Ошибка на 150 кадре");
            Check(controls.OnActorChanged(boss) && !controls.OnActorChanged(boss),"Повтор команды allact");
            Check(AudioClipSource.Load("Original/Audio/bale_e").samples>0 && AudioClipSource.Load("Original/Audio/grenade-explosion").samples>0,
                "Нет звуков разрушения");
            var animation=GameAssets.Load<ExplosionAnimationAsset>("Presentation/BaleBlastAnimation").CreateArtwork();
            var view=GameAssets.Load<Remains.Presentation.ExplosionVisual>("Presentation/BaleBlast");
            view.Validate();
            Check(animation.frames.Length==30 && animation.framesPerSecond==30 && animation.frames.All(f=>f.rect.width==742 && f.rect.height==648),
                "Кадры финальной вспышки");
            Debug.Log("MachineDestruction PASS 150, загрузка после 60, смена владельца, поля и звук");
            var saved=StateJson.Copy(world);
            FactoryContentSources.CreateTrialControls(saved);
            Check(fields.All(p=>saved.FindDoor(p.Id).open),"Поля закрылись после загрузки");
            Debug.Log($"Мега-Дрон PASS — {marker.Id}, ракет {rockets}, гранат {battle.throws}, вызвано {battle.serial}, полей {fields.Count}");
        }
    }
}
