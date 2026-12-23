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
        }

        IEnumerator VerifyRestoredPhoenix()
        {
            var session=runtime.Session;
            yield return Until(()=>VisibleBirds()==1);
            Require(session.ServerWorld.campaign.phoenix is {recalled:false,whistleRevision:2} pet &&
                pet.friend==session.LocalActor.id && InventoryJournal.Count(session.LocalActor,PhoenixFriendship.Whistle)==1,
                "После смены хозяина изменился спутник или пропал свисток.");
            Require(session.ServerWorld.campaign.phoenix.health is {meals:1,fraction:1},
                "После смены хозяина пропало лечение.");
            var combat=session.ServerWorld.campaign.phoenix.combat;
            Require(combat!=null && (combat.fired>0 || combat.reloadUntil>0),
                "После смены хозяина пропало состояние оружия жар-феникса.");
            Debug.Log("PhoenixPair PASS: прежний владелец, спутник виден, один свисток после смены хозяина.");
        }
    }
}
