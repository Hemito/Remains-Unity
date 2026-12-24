using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool PhoenixProbe=>Application.isBatchMode && !string.IsNullOrEmpty(runtime.Options.SaveDirectory) &&
            File.Exists(runtime.Options.Report+".phoenix");

        // This isolated LAN scenario starts at the reward, not on the five factory perches.
        void PreparePhoenixReward()
        {
            var session=runtime.Session;
            var world=session.ServerWorld;
            var state=world.campaign;
            var guest=world.actors.Single(a=>a.player && a.connected && a.character=="pony-guest");
            Require(state.phoenix==null && !state.pending.ContainsKey(guest.level),"В лагере уже идёт разговор.");
            state.phoenix=new PhoenixFriendship();
            for(int i=0;i<PhoenixFriendship.Required;i++)state.phoenix.fed.Add(PhoenixFriendship.Prefix+"probe-"+i);
            state.objectives.Add(PhoenixFriendship.Id,new(){1});
            state.pending.Add(guest.level,PhoenixFriendship.Greeting);
            var data=CampaignCatalog.Load();
            Require(PhoenixFriendship.Befriend(state,guest.level,guest,data,out _) &&
                CampaignProgress.Finish(state,guest.level,PhoenixFriendship.WhistleLesson,data,out _),"Не выдан свисток.");
            InventoryStacks.Add(guest,SharedInventory.Create(PhoenixFriendship.Cookie,2));
            PhoenixCompanion.Advance(state.phoenix,guest,PhoenixCompanion.CallDelay);
            state.Validate();
            WorldChanges.Mark(world,guest);
            session.CommitWorld();
        }

        static int VisibleBirds()=>Object.FindObjectsByType<PhoenixView>(FindObjectsSortMode.None)
            .Count(view=>view.Picture && view.Picture.enabled && view.Picture.sprite);

        IEnumerator UseWhistle(int attempt)
        {
            var session=runtime.Session;
            evidence.stage="whistle-"+attempt;
            yield return Until(()=>session.World.campaign.phoenix?.friend==session.LocalActor.id &&
                InventoryJournal.Count(session.LocalActor,PhoenixFriendship.Whistle)==1 && VisibleBirds()==1-attempt);
            var pet=session.World.campaign.phoenix;
            Require(pet.whistleRevision==attempt && pet.recalled==(attempt==1),"Состояние спутника при входе.");
            if(attempt==1)yield return new WaitForSecondsRealtime(6);
            var item=session.LocalActor.inventory.Single(i=>i.definition==PhoenixFriendship.Whistle);
            session.CallPhoenix(item);
            session.CallPhoenix(item);
            yield return Until(()=>session.World.campaign.phoenix.whistleRevision==attempt+1 && VisibleBirds()==attempt);
            Require(InventoryJournal.Count(session.LocalActor,PhoenixFriendship.Whistle)==1,"Свисток израсходован.");
            if(attempt==1)
            {
                evidence.stage="phoenix-cookie";
                yield return Until(()=>session.World.campaign.phoenix.health is {fraction:>0 and <.49f});
                // Supply a known background only inside this isolated guest probe.
                evidence.stage="phoenix-radiation";
                var room=runtime.Geometry.Get(session.LocalActor.level);
                var background=room.radiationAt;
                float injured=session.World.campaign.phoenix.health.fraction;
                try
                {
                    room.radiationAt=(_,_)=>3;
                    yield return Until(()=>session.World.campaign.phoenix.health.fraction>injured+.01f);
                }
                finally{room.radiationAt=background;}
                Require(session.World.campaign.phoenix.health is {meals:0,fraction:<1},"Лечение до печенья.");
                Debug.Log($"PhoenixExposure PASS: фон 3 у гостя, здоровье {injured} → {session.World.campaign.phoenix.health.fraction}.");
                evidence.stage="phoenix-cookie";
                int before=InventoryJournal.Count(session.LocalActor,PhoenixFriendship.Cookie);
                var cookie=session.LocalActor.inventory.First(i=>i.definition==PhoenixFriendship.Cookie);
                session.FeedPhoenix(cookie);
                session.FeedPhoenix(cookie);
                yield return Until(()=>session.World.campaign.phoenix.health is {fraction:1,meals:1} &&
                    InventoryJournal.Count(session.LocalActor,PhoenixFriendship.Cookie)==before-1);
                Debug.Log($"PhoenixCare PASS: двойная команда, потрачено одно печенье из {before}.");
                yield return GuestPhoenixContact();
            }
            Debug.Log($"PhoenixPair PASS: вход {attempt}, команда {attempt+1}, видно {VisibleBirds()}.");
        }

        IEnumerator CheckPhoenixAttack()
        {
            evidence.stage="phoenix-fire";
            var session=runtime.Session;
            var world=session.ServerWorld;
            var guest=world.actors.Single(a=>a.player && a.connected && a.character=="pony-guest");
            var room=runtime.Geometry.Get(guest.level);
            var foe=CreatureCatalog.Load().Require("zombie3").spawn.Create(
                new TrainingPlacement {id="phoenix-probe",type="zombie3",facing=-1},guest.level);
            foe.creature=new NpcCreatureState();
            // The test only shortens the fight. Every point of damage still needs a real contact.
            foe.health=4;
            var hull=Anatomy.Movement(foe);
            bool placed=false;
            for(int i=0;i<16;i++)
            {
                var point=guest.Position+Vector2.right*((i%2==0?1:-1)*(2.5f+.25f*(i/2)));
                if(!ActorTerrainMotion.IsClear(room,hull,point) ||
                    !ActorTerrainMotion.SupportedByStaticSurface(room,hull,point) ||
                    !RoomVisibility.Clear(room,guest.Position+Vector2.up,point+Vector2.up))continue;
                foe.Position=point;placed=true;break;
            }
            Require(placed,"Нет места для проверки атаки жар-феникса рядом с "+guest.Position);
            var shots=new System.Collections.Generic.HashSet<string>();
            void Shot(AttackEvent attack)
            {
                if(attack.weapon==PhoenixFlame.Weapon && attack.attacker==guest.id)shots.Add(attack.id);
            }
            session.AttackReceived+=Shot;
            try
            {
                world.actors.Add(foe);
                WorldChanges.Mark(world,foe);
                session.CommitWorld();
                yield return Until(()=>session.ServerWorld.Find(foe.id) is {health:<=0} victim &&
                    victim.resolvedAttacks.Any(shots.Contains));
                Debug.Log($"PhoenixFirePair PASS: {guest.id}, цель {foe.id}, выстрелов {shots.Count}, попаданий {session.ServerWorld.Find(foe.id).resolvedAttacks.Count(shots.Contains)}.");
            }
            finally{session.AttackReceived-=Shot;}

            // A controlled incoming shot starts inside the sampled body, after the real fight.
            // Simulation belongs to the guest. The host resolves only a confirmed collision.
            evidence.stage="phoenix-incoming";
            var hp=session.ServerWorld.campaign.phoenix.health;
            float beforeHp=hp.fraction;
            int cookies=InventoryJournal.Count(guest,PhoenixFriendship.Cookie);
            var center=PhoenixHealth.Bounds(session.PhoenixSample.position).center;
            var incoming=new AttackEvent {id=System.Guid.NewGuid().ToString("N"),attacker=foe.id,level=guest.level,
                sourceOwner=guest.owner,weapon="npc-shot",originX=center.x,originY=center.y,endX=center.x+1,endY=center.y};
            ProjectileLaunch.PrepareOwnerLaunch(incoming,WeaponCatalog.Get(incoming.weapon),.5f,.5f);
            Require(session.Projectiles.Launch(incoming),"Повтор входящего выстрела.");
            yield return Until(()=>session.ServerWorld.projectiles.Any(f=>f.launch.id==incoming.id && f.finished && f.phoenixHit));
            Require(Mathf.Abs((beforeHp-hp.fraction)*PhoenixHealth.Maximum(guest)-12)<.001f,"Получен неверный урон.");
            yield return Until(()=>session.ServerWorld.campaign.phoenix.health is {meals:1,fraction:1} &&
                InventoryJournal.Count(session.ServerWorld.Find(guest.id),PhoenixFriendship.Cookie)==cookies-1);
            Debug.Log("PhoenixHurt PASS: снаряд гостя, 12 урона, полное лечение.");

            evidence.stage="phoenix-retaliation";
            deadline=Time.unscaledTime+60;
            string kind=File.ReadAllText(runtime.Options.Report+".phoenix").Trim();
            if(kind.Length==0)kind="zombie0";
            Require(kind=="zombie0" || GutsyAttack.Model(kind) || SentinelAttack.Model(kind),"Неизвестный противник феникса "+kind);
            guest=world.Find(guest.id);
            var spawn=CreatureCatalog.Load().Require(kind).spawn;
            var opponent=spawn.Create(
                new TrainingPlacement {id=PhoenixOpponent,type=kind,facing=session.PhoenixSample.position.x<foe.x?-1:1},guest.level);
            opponent.Position=foe.Position;
            if(kind=="zombie0")opponent.health=100;
            else
            {
                // Keep the robot's real armour. A level-one bird must ignore an impenetrable target.
                float protection=TypeHitProtectionRule.BaseProtection(opponent);
                Require(PhoenixCombat.Damage(guest)<protection+1-5,"Ожидалась непробиваемая броня "+kind);
                // One point above the target threshold. The bird gains 0.2 per level without Empathy.
                int levels=Mathf.CeilToInt((protection-5)*5);
                guest.progression.AwardExperience(checked((int)CharacterProgression.ExperienceForNextLevel(levels))-guest.progression.experience);
                // One charge left. Observe the actual outgoing flame before testing body contact during reload.
                if(GutsyAttack.Model(kind))
                    opponent.creature=new NpcCreatureState {flameSpent=WeaponCatalog.Get(GutsyAttack.Flame).magazineSize-1};
                guest.revision++;
                WorldChanges.Mark(world,guest);
                Debug.Log($"PhoenixRobot kind={kind} level={guest.progression.Level} armour={protection} flame={PhoenixCombat.Damage(guest)}");
            }
            float initial=opponent.health;
            var layout=new NpcLayout {patch=opponent.id+":fixture",level=guest.level,actors=new[]{opponent}};
            if(spawn.ReadInventory() is {} loot)layout.loot=new[]{new NpcLootBinding {actor=opponent.id,table=loot}};
            Require(NpcContentInstaller.Apply(world,layout),"Повторная установка "+opponent.id);
            opponent=world.Find(opponent.id);
            opponent.owner=guest.owner;
            WorldChanges.Mark(world,opponent);
            session.CommitWorld();
            yield return Until(()=>session.ServerWorld.campaign.phoenix.health.contactRemaining>0);
            var active=session.ServerWorld.Find(opponent.id);
            float amount=(1-session.ServerWorld.campaign.phoenix.health.fraction)*PhoenixHealth.Maximum(session.ServerWorld.Find(guest.id));
            if(GutsyAttack.Model(kind))
            {
                var flame=session.ServerWorld.projectiles.Single(p=>p.launch.attacker==active.id && p.launch.weapon==GutsyAttack.Flame);
                float fireDamage=flame.phoenixHit?WeaponCatalog.Get(GutsyAttack.Flame).damage*GutsyAttack.DamageFactor(active)*.5f:0;
                amount-=fireDamage;
                Debug.Log($"PhoenixBurner PASS kind={kind} shot={flame.launch.id} hit={flame.phoenixHit} fireDamage={fireDamage}");
            }
            float damage=NpcNaturalAttack.Definition(kind).damage;
            Require(active.owner==guest.owner && active.health<initial && session.PhoenixSample.Targets(active.target) &&
                amount>=damage*.8f-.001f && amount<=damage*1.2f+.001f,$"Неверный ответ {kind} на огонь феникса, урон {amount}");
            Debug.Log($"PhoenixRetaliation PASS kind={kind} victim={active.id} owner={active.owner} hp={active.health} damage={amount}");
        }

        const string PhoenixOpponent="phoenix-contact";
        string phoenixTouch;
        float phoenixAfterContact;
        IEnumerator GuestPhoenixContact()
        {
            evidence.stage="phoenix-aggro";
            deadline=Time.unscaledTime+60;
            var session=runtime.Session;
            string id=session.LocalActor.level+":"+PhoenixOpponent;
            ActorState Enemy()=>session.World.Find(id);
            yield return Until(()=>Enemy()!=null);
            string kind=Enemy().actorType;
            float initial=kind=="zombie0"?100:CreatureCatalog.Load().Require(kind).spawn.InitialHealth;
            yield return Until(()=>Enemy() is {health:>0} enemy && enemy.health<initial && enemy.owner==session.LocalOwner &&
                session.PhoenixSample.Targets(enemy.target));
            if(GutsyAttack.Model(kind))
            {
                evidence.stage="phoenix-burner";
                var previous=runtime.CommandSource;
                runtime.CommandSource=()=>default;
                try{yield return Until(()=>Enemy().creature is {flameSpent:0,flameReload:>0});}
                finally{runtime.CommandSource=previous;}
                Require(session.PhoenixSample.Targets(Enemy().target),"Робот стрелял по другой цели.");
            }
            evidence.stage="phoenix-contact";
            var actor=Enemy();
            var bird=session.PhoenixSample.position;
            // Put the retaliating enemy within reach just once. Target acquisition, attack,
            // transmission and damage go through the ordinary controller and host.
            var room=runtime.Geometry.Get(actor.level);
            var hull=Anatomy.Movement(actor);
            bool placed=false;
            foreach(float y in new[]{kind=="zombie0"?-.45f:.65f-hull.height,-.45f,-.2f,0f,-.7f})
            foreach(float x in new[]{-.28f,.28f,0f})
            {
                var point=bird+new Vector2(x,y);
                if(placed || !ActorTerrainMotion.IsClear(room,hull,point))continue;
                actor.Position=point;actor.facing=x>0?-1:1;actor.Velocity=Vector2.zero;
                actor.revision++;session.PublishActor(actor);placed=true;
            }
            Require(placed,"Нет пространства для контакта с фениксом в "+bird);
            void Observe(Mirror.NetworkDiagnostics.MessageInfo info)
            {
                if(info.message is not Remains.Networking.AttackMessage {phoenixSample:>0} message)return;
                var attack=message.Read();
                if(attack.attacker==id && session.PhoenixSample.Targets(attack.naturalAttackTarget))
                    phoenixTouch=attack.id;
            }
            var saved=runtime.CommandSource;
            Mirror.NetworkDiagnostics.OutMessageEvent+=Observe;
            runtime.CommandSource=()=>default;
            try{yield return Until(()=>phoenixTouch!=null);}
            finally{runtime.CommandSource=saved;Mirror.NetworkDiagnostics.OutMessageEvent-=Observe;}
            evidence.stage="phoenix-confirmation";
            Debug.Log($"PhoenixSent attack={phoenixTouch} level={actor.level} layout={room.id} target={actor.target}");
            yield return Until(()=>session.World.campaign.phoenix.health is {fraction:<1,contactRemaining:>0});
            phoenixAfterContact=session.World.campaign.phoenix.health.fraction;
            Mirror.NetworkDiagnostics.OutMessageEvent+=RestoredPhoenixShot;
            Debug.Log($"PhoenixTouch PASS attack={phoenixTouch} fraction={phoenixAfterContact}");
        }

        readonly System.Collections.Generic.HashSet<string> restoredPhoenixShots=new();
        void RestoredPhoenixShot(Mirror.NetworkDiagnostics.MessageInfo info)
        {
            if(!Mirror.NetworkServer.active || info.message is not Remains.Networking.AttackMessage message)return;
            var shot=message.Read();
            if(shot.weapon==PhoenixFlame.Weapon)restoredPhoenixShots.Add(shot.id);
        }

        IEnumerator VerifyRestoredPhoenix()
        {
            var session=runtime.Session;
            yield return Until(()=>VisibleBirds()==1);
            var pet=session.ServerWorld.campaign.phoenix;
            Require(pet is {recalled:false,whistleRevision:2} &&
                pet.friend==session.LocalActor.id && InventoryJournal.Count(session.LocalActor,PhoenixFriendship.Whistle)==1,
                "После смены хозяина изменился спутник или пропал свисток.");
            Require(session.ServerWorld.campaign.phoenix.health is {meals:1,fraction:>0 and <1} hp &&
                Mathf.Abs(hp.fraction-phoenixAfterContact)<.00001f &&
                session.ServerWorld.completedTransactions.Contains("phoenix-touch:"+phoenixTouch),
                "После смены хозяина пропало лечение или подтверждение удара по фениксу.");
            Mirror.NetworkDiagnostics.OutMessageEvent-=RestoredPhoenixShot;
            // A full magazine is valid immediately after a reload. Compare against the actual
            // selected snapshot, including any shots the new host fired before the view appeared.
            var saved=session.Lobby.Startup.Selected.CreateLiveWorld().campaign.phoenix.combat;
            var combat=pet.combat;
            Require(saved!=null && combat!=null && combat.level==saved.level,"Потеряно оружие жар-феникса.");
            saved.Validate(pet.friend);
            combat.Validate(pet.friend);
            int expected=(saved.fired+restoredPhoenixShots.Count)%WeaponCatalog.Get(PhoenixFlame.Weapon).magazineSize;
            Require(combat.fired==expected,$"Расход зарядов жар-феникса после смены хозяина {combat.fired}, ожидалось {expected}.");
            Debug.Log($"PhoenixMagazine PASS saved={saved.fired} new={restoredPhoenixShots.Count} current={combat.fired}");
            Debug.Log("PhoenixPair PASS: прежний владелец, спутник виден, один свисток после смены хозяина.");
        }
    }
}
