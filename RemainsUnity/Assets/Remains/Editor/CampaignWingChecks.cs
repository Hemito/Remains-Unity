using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignWingChecks
    {
        static void Check(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException("Ангар Анклава. "+message);
        }

        internal static void Both(WorldState source)
        {
            var world=StateJson.Copy(source);
            FactoryPreparation.CreateRegion(world,"comm");
            FactoryContentSources.Prepare(world,EnclaveBattle.Story);
            var hangar=FactoryContentSources.Require(world,EnclaveBattle.Story);
            RoomContentInstaller.Apply(world,RoomContentBatch.Read(hangar,EnclaveBattle.Story));
            var pair=FactoryContentSources.CreateTrialControls(world);
            ActorState Visitor(string level)=>new ActorState {
                id="guest-"+level,player=true,connected=true,health=100,level=level,
                Position=world.actors.Single(a=>a.level==level && EnclaveWing.Number(a.actorType)==1).Position
            };
            var party=new[]{Visitor(EnclaveBattle.Story),Visitor(EnclaveBattle.Arena)};
            Check(pair.Wing.Step(world,party,0) && pair.ArenaWing.Step(world,party,0),"Два ангара одновременно");
            pair.Wing.Step(world,party,1);
            pair.ArenaWing.Step(world,party,2.5);
            Check(world.campaign.enclaveBattle.coverTicks==120 && world.trials[EnclaveBattle.Arena].enclaveBattle.coverTicks==75 &&
                world.doors.Count(d=>d.level==EnclaveBattle.Arena && d.coverSignal!=0)==6 &&
                !world.doors.Any(d=>d.level==EnclaveBattle.Story && d.coverSignal!=0),"Сигналы перешли между ангарами");
            FactoryContentSources.Discard(world,EnclaveBattle.Story);
            Debug.Log("CampaignWingChecks PASS два ангара, разные часы боя");
        }

        public static void Run(WorldState source,string level=EnclaveEncounter.Level)
        {
            bool arena=level==EnclaveBattle.Arena;
            EnclaveEncounter Bind(WorldState state)
            {
                var controls=FactoryContentSources.CreateTrialControls(state);
                return arena?controls.ArenaWing:controls.Wing;
            }
            var world=StateJson.Copy(source);
            var room=RoomLayout.Load(level,world);
            var squad=world.actors.Where(a=>a.level==level && EnclaveWing.Number(a.actorType)>0).OrderBy(a=>a.actorType).ToArray();
            Check(squad.Length==3,"Командиров "+squad.Length);
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            var ids=root.Objects.Where(EnclaveEncounter.Cover).OrderBy(p=>p.Source.Params["allid"]).Select(p=>p.Id).ToArray();
            var doors=ids.Select(id=>world.FindDoor(id)).ToArray();
            Check(doors.Length==6 && doors.All(d=>d!=null && !d.CanInteract) && doors.Count(d=>d.open)==1 && doors[3].open,"Шесть укрытий и исходное a4");
            var user=new ActorState {id="pilot-target",owner="peer",health=100,connected=true,player=true,actorType="pony",level=level};
            var area=room.BoundsAt(squad[0].Position);
            user.Position=area.center;
            var party=new[]{user,StateJson.Copy(user)};
            var encounter=Bind(world);
            Check(encounter!=null && encounter.Step(world,party,0),"Координатор");
            var battle=EnclaveBattle.State(world,level);
            var rng=new System.Random(104);
            int i=0;
            foreach(var pilot in squad)
            {
                i++;
                var type=ActorTypes.Get(pilot.actorType);
                Check(pilot.weapon==EnclaveWing.Gun(pilot.actorType) && pilot.factoryEnemy?.baseHealth==1800 &&
                    ProgressionCatalog.Original.DefeatExperience(pilot)==14000,"Оружие, здоровье или опыт "+pilot.id+" "+pilot.weapon);
                var flight=new EnclaveFlight();
                var start=pilot.Position;
                for(int t=0;t<60;t++)
                    Check(flight.Step(pilot,type.motion,room,user,battle,1f/30,rng)==(t>=29 && i==1),"Очередь стрелка "+pilot.id);
                Check(Vector2.Distance(start,pilot.Position)>1,"Полёт "+pilot.id+" "+start+" -> "+pilot.Position);
                Check(NpcAttackRules.TryBegin(pilot,user) && pilot.npcWeaponAction?.kind==NpcWeaponActions.Shot,"Подготовка выстрела "+pilot.id);
                pilot.owner="owner";
                var target=user.Copy();
                target.Position=pilot.Position+Vector2.left*4;
                pilot.attackRemaining=0;
                var shot=NpcAttackRules.Complete(pilot,target,room);
                Check(shot!=null,"Нет боевого выстрела "+pilot.id);
                shot.sourceOwner=pilot.owner;
                var def=WeaponCatalog.Get(shot.weapon);
                RangedShotPreparation.ValidateOwner(shot,pilot,world.worldId,def,new SmoothWeaponRecoilRule());
                float factor=EnclaveWing.Speed(pilot.id,shot.weapon);
                ProjectileLaunch.Prepare(shot,def,def.projectileSpeed*factor,factor);
                RangedShotPreparation.ValidateReceived(StateJson.Copy(shot),world.worldId);
                var path=ProjectileLaunch.Create(shot,def,factor).Copy().Path();
                path.Advance(1f/30,(_,_)=>null);
                if(i==3)Check(Mathf.Abs(path.Traveled-.252f)<.0001f,"Скорость ракеты "+path.Traveled);
                var magazine=WeaponAmmunition.Magazine(pilot,def.id);
                magazine.rounds=0;
                pilot.attackCooldown=0;
                Check(NpcAttackRules.TryBegin(pilot,target) && pilot.npcWeaponAction.kind==NpcWeaponActions.Reload &&
                    (i!=3 || pilot.attackRemaining==1),"Перезарядка "+pilot.id);
                pilot.attackRemaining=0;
                NpcAttackRules.Complete(pilot,target,room);
                Check(magazine.rounds==def.magazineSize && !EnclaveWing.Supplies(user,def.id),"Магазин "+pilot.id);
                Check(EnclaveWing.Armor(pilot.actorType,DamageTypes.Bullet)==(i==1?20:i==2?0:10) &&
                    EnclaveWing.Armor(pilot.actorType,DamageTypes.Plasma)==(i==2?20:i==1?0:10),"Броня "+pilot.id);
            }
            encounter.Step(world,party,55d/30);
            Check(!battle.MayFire(1) && battle.fireTicks==45,"Пауза 45 кадров");
            Check(encounter.Step(world,party,75d/30) && doors.All(d=>d.coverSignal!=0),"Сигнал за 75 кадров");
            var commands=doors.Select(d=>d.coverSignal).ToArray();
            Check(commands.Count(v=>v<0) is >=1 and <=3,"Число укрытий");
            squad[1].health=0;squad[1].down=true;
            CreatureDeathLootIds.PrepareWorld(world);
            var loot=CreatureDeathLoot.PrepareSharedHost(world,squad[1],true);
            Check(loot!=null && loot.ApplyAccepted(world) && !loot.ApplyAccepted(world) && world.containers.Any(c=>
                c.level==level && c.items.Any(item=>item.definition==squad[1].weapon && item.weaponState!=null)),"Плазмомёт после гибели");
            world=StateJson.Copy(world);
            encounter=Bind(world);
            encounter.Step(world,party,75d/30);
            encounter.Step(world,party,100d/30);
            Check(EnclaveBattle.State(world,level).MayFire(3),"Очередь после гибели второго командира");
            encounter.Step(world,party,5);
            for(int n=0;n<ids.Length;n++)
            {
                var door=world.FindDoor(ids[n]);
                Check(door.open==(commands[n]>0) && door.coverSignal==0,"Состояние после сигнала "+door.id);
            }
            user.level=party[1].level="comm";
            encounter.Step(world,party,50);
            Check(EnclaveBattle.State(world,level).coverTicks==300,"Таймер без игроков в комнате");
            Debug.Log($"CampaignWingChecks PASS {level}, три командира, шесть дверей, сигналы, очередь после загрузки");
        }
    }
}
