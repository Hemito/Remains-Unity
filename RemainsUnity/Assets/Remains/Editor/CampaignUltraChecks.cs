using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignUltraChecks
    {
        internal static void CheckCombat(ActorState boss,RoomLayout room,Action<bool,string> Require)
        {
            var type=ActorTypes.Get(boss.actorType);
            var random=new System.Random(104);
            var mind=(boss.creature??=new NpcCreatureState()).ultra=new UltraCombat();
            var origin=boss.Position;
            ActorState Visitor(string id)=>new ActorState {id=id,player=true,connected=true,health=100,level=boss.level,Position=origin};
            var pilot=Visitor("pilot");
            var gone=Visitor("gone");gone.connected=false;
            var fallen=Visitor("fallen");fallen.down=true;
            var away=Visitor("away");away.level="hub";
            pilot.Position=origin+Vector2.right*.1f;
            var selected=UltraCombat.SelectTarget(boss,null,room,new[]{gone,fallen,away,pilot},new StableProximityOwnershipRule(),0);
            Require(NpcCreatureBehaviours.AbsoluteSight(boss) && selected==pilot &&
                mind.Track(boss,type.motion,room,selected,0,random) && boss.target==pilot.id,"Выбор цели внутри арены");
            pilot.connected=false;
            Require(mind.Track(boss,type.motion,room,pilot,0,random) && boss.target==null,"Потеря отключённой цели");
            pilot.connected=true;
            pilot.Position=room.ultraArenas[boss.id]+new Vector2(17,2);
            int moving=0,aim=0,burst=0,attacks=0;
            for(int i=0;i<6000;i++)
            {
                bool afterGas=mind.phase==UltraCombat.Phase.Burst && mind.attack==UltraCombat.Attack.Gas && mind.ticks==0;
                mind.Track(boss,type.motion,room,pilot,1f/30,random);
                if(afterGas)Require(mind.phase==UltraCombat.Phase.Aim && mind.attack!=UltraCombat.Attack.Gas,"После газа нужен другой залп без перелёта.");
                if(mind.phase==UltraCombat.Phase.Burst)
                {
                    Require(mind.GunActive==(mind.attack==UltraCombat.Attack.Plasma),"Лишняя стрельба из пушки");
                    attacks|=1<<(int)mind.attack;
                }
                if(attacks==15 && burst>=150 && Vector2.Distance(origin,boss.Position)>1)break;
                if(mind.phase==UltraCombat.Phase.Relocate)moving++;
                if(mind.phase==UltraCombat.Phase.Aim)aim++;
                if(mind.phase==UltraCombat.Phase.Burst)burst++;
            }
            Require(attacks==15,"Проверены не все типы атак, маска "+attacks);
            Require(moving>=60 && aim>=30 && burst>=150 && Vector2.Distance(origin,boss.Position)>1,
                $"Фазы {moving}/{aim}/{burst}, смещение {origin} → {boss.Position}");
            boss.health=1;
            mind.Track(boss,type.motion,room,pilot,1f/30,random);
            float strength=mind.shield;
            Require(boss.weapon==UltraCombat.BoostedGun && strength>=2000 && mind.boosted,"Усиление при половине здоровья");
            var protection=new TypeHitProtectionRule();
            protection.ResolveContact(boss,DamageTypes.Bullet,100,"preview");
            Require(mind.shield==strength,"Предпросмотр израсходовал поле");
            protection.ResolveAcceptedContact(boss,DamageTypes.Bullet,100,"hit");
            Require(mind.shield==strength-100 && StateJson.Copy(boss).creature.ultra.shield==mind.shield,"Урон по полю");
            Debug.Log($"Бой Ультра-стража {boss.level}, щит {strength}, фазы {moving}/{aim}/{burst}");
        }

        internal static void Run(WorldState source,TravelPoint access)
        {
            void Require(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException("Стойло 88, Ультра-страж. "+detail);
            }
            var world=StateJson.Copy(source);
            var boss=world.Find(CampaignKeys.Ultra)??throw new InvalidOperationException("Не установлен "+CampaignKeys.Ultra);
            var room=FactoryContentSources.Require(source,boss.level).GetComponent<FactoryLevelRoot>().Prepared.Physics;
            var safe=world.containers.SingleOrDefault(x=>x.id==CampaignKeys.UltraSafe);
            var box=world.containers.SingleOrDefault(x=>x.id==CampaignKeys.UltraCase);
            Require(safe?.lockLevel>0 && box?.lockLevel>=0 && !access.Available(world),
                $"До боя сейф {safe?.lockLevel}, ящик {box?.lockLevel}, проход {access.Available(world)}");
            Require(boss.weapon==UltraCombat.Gun && NpcWeaponActions.ValidateEquipped(boss).weaponState.rounds==60,
                "Стартовая пушка "+boss.weapon);
            UltraOrdnanceChecks.Run();
            FlyingRamChecks.Run();
            ShieldChecks.Run();
            CheckCombat(boss,room,Require);
            CreatureDeathLootIds.PrepareWorld(world);
            boss.owner="host";
            var damage=new DamageReceiver(new PrototypeDamageRule());
            Require(damage.SelfDestruct(boss,"ultra:terminal") && MachineDestruction.Pending(boss) &&
                CreatureDeathLoot.PrepareSharedHost(world,boss,true)==null,"Добыча до разрушения");
            MachineDestruction.Step(boss,4);
            var remote=StateJson.Copy(world);
            CreatureDeathLootIds.PrepareWorld(remote);
            var before=remote.Find(boss.id);
            var after=StateJson.Copy(before);
            Require(MachineDestruction.Step(after,1) && ActorPresence.Hidden(after),"Не завершено разрушение после загрузки");
            var remoteLoot=CreatureDeathLoot.Prepare(remote,before,after);
            Require(remoteLoot!=null && remoteLoot.ApplyAccepted(remote) && !remoteLoot.ApplyAccepted(remote) &&
                remote.containers.Count(c=>c.id==CampaignKeys.CatacombDrop)==1,"Нет однократной выдачи после смены владельца");
            Require(MachineDestruction.Step(boss,1) && TrialProgress.IsDefeatedEnemy(boss),"Задержка победы");

            var plan=CreatureDeathLoot.PrepareSharedHost(world,boss,true);
            Require(plan!=null && plan.ApplyAccepted(world) && !plan.ApplyAccepted(world),"Однократная выдача");
            var key=world.containers.Single(x=>x.id==CampaignKeys.CatacombDrop);
            Require(world.containers.Count(x=>x.level==boss.level && x.id.StartsWith(CreatureDeathLootIds.DropPrefix,StringComparison.Ordinal) &&
                x.items.Any(i=>i.definition=="item:tmed"))==1,"Медицинский талисман");
            var actor=world.actors.Single(x=>x.player);
            actor.level=boss.level;actor.Position=key.Position;
            int safeLock=safe.lockLevel,caseLock=box.lockLevel;
            var inventory=new SharedInventory(world);
            Require(inventory.PrepareClaim("ultra-key",key.id,key.items.Single().id,actor,out var reason),"Подбор ключа "+reason);
            Require(!access.Available(world) && safe.lockLevel==safeLock && box.lockLevel==caseLock,"Резерв изменил замок");
            // AllData weapcase has lockch=0.9 and lock=1.8. Interact can roll zero.
            // Test the other outcome on a detached copy without changing the generated room.
            var other=StateJson.Copy(world);
            var otherBox=other.containers.Single(c=>c.id==CampaignKeys.UltraCase);
            otherBox.lockLevel=caseLock==0?1:0;
            new SharedInventory(other).CommitGrant(other.pendingGrants.Single());
            Require(access.Available(other) && otherBox.lockLevel==0,"Второй вариант замка оружейного ящика");
            CampArenaChecks.CheckAccess(world,actor,"bossultra1",false);
            inventory.CommitGrant(world.pendingGrants.Single());
            CampArenaChecks.CheckAccess(world,actor,"bossultra1",true);
            Require(access.Available(StateJson.Copy(world)) && safe.lockLevel==0 && box.lockLevel==0,"Ключ не открыл два тайника и дверь");
            Debug.Log("CampaignUltraChecks PASS");
        }
    }
}
