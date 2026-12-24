using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    // One copy of the live layout for the entire walk. No combat or world clock. Count down the transformation while walking.
    internal sealed class CampaignWalk : IDisposable
    {
        internal readonly ActorState walker;
        internal readonly WorldState world;
        internal RoomLayout room { get; private set; }
        readonly SimulationGeometry geometry;
        readonly ActorState[] players;
        string Level=>walker.level;
        MovementController motion;

        internal CampaignWalk(WorldState source,ActorState player)
            :this(StateJson.Copy(source),player.Copy(),true) {}

        // Продолжаем общую проверку заданий с тем же персонажем, инвентарём и журналом выдачи.
        internal static CampaignWalk Enter(WorldState world,ActorState actor,string level)
        {
            VerifyActor(world,actor);
            TravelRules.Apply(actor,level,RoomLayout.Load(level,world));
            return new CampaignWalk(world,actor,false);
        }

        internal static CampaignWalk Resume(WorldState world,ActorState actor)
        {
            VerifyActor(world,actor);
            return new CampaignWalk(world,actor,false);
        }

        static void VerifyActor(WorldState world,ActorState actor)
        {
            if(world.Find(actor.id)!=actor)throw new InvalidOperationException("В мире нет участника маршрута "+actor.id);
        }

        CampaignWalk(WorldState source,ActorState player,bool addWalker)
        {
            world=source;
            walker=player;
            if(addWalker)
            {
                walker.weapon="crowbar";
                PlayerStarterInventory.Give(walker);
                world.actors.Add(walker);
            }
            players=new[]{walker};
            geometry=new SimulationGeometry(id=>RoomLayout.Load(id,world));
            try{Refresh();}
            catch{geometry.Dispose();throw;}
        }

        PlatformSimulation platforms;
        double elapsed;
        internal void StartPlatform(MechanismButtonState button,MovingPlatformState platform)
        {
            var catalog=MechanismCatalogAsset.Load();
            var use=new MechanismOperations(world).TryActivate(walker,button,platform,
                catalog.Platform(platform.definition).CreateDefinition(),elapsed,button.revision,
                catalog.Button(button.definition).CreateDefinition().interactionRadius,"mechanism:"+button.id);
            Check(use.Changed,"Пуск платформы "+button.id+" "+use.Reason);
            SyncPlatforms();
        }
        internal double Elapsed=>elapsed;
        internal void SyncPlatforms()
        {
            var catalog=MechanismCatalogAsset.Load();
            if(platforms!=null){platforms.Reconcile();return;}
            platforms=new PlatformSimulation(geometry,()=>world,id=>id==Level,id=>elapsed,
                id=>catalog.Platform(id).CreateDefinition());
        }
        internal MovingPlatformSample PlatformPose(string id)
        {
            if(platforms==null || !platforms.TrySample(id,out var sample))
                throw new InvalidOperationException("Нет положения платформы "+id);
            return sample;
        }
        public void Dispose()
        {
            platforms?.Dispose();
            geometry.Dispose();
        }

        internal void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException($"{Level} {walker.Position}, {context}");
        }
        internal void Refresh()
        {
            room=geometry.InteractionRoom(world,players,Level);
            BodyTopSurfaces.Update(room,world,Level);
            motion=new MovementController(room);
            motion.PositionRecovered+=a=>
            {
                if(!releasing || a.teleportCooldown<=0)
                    throw new InvalidOperationException("Выталкивание при проверке маршрута "+a.Position);
            };
        }
        bool releasing;
        readonly MagicRecovery recovery=new();
        readonly float acceleration=TelekinesisSettings.Load().recoveryAcceleration;
        readonly System.Random lockRoll=new(16);

        internal void Cast(Vector2 target,int leftFrames=0)
        {
            int waited=0;
            for(;waited<1200 && (walker.mana<ActorState.MaxMana || walker.teleportCooldown>0);waited++)
                Move(Vector2.zero,1);
            Check(walker.teleportCooldown<=0 && walker.mana==ActorState.MaxMana,"Нет маны или идёт перезарядка до "+target);
            if(leftFrames>0)Move(Vector2.left,leftFrames,charge:target);
            Move(Vector2.zero,51-leftFrames,charge:target);
            releasing=true;
            try {Move(Vector2.zero,1,charge:target);}
            finally {releasing=false;}
            Check(walker.teleportCooldown>0 && walker.mana==ActorState.MaxMana-95 &&
                Vector2.Distance(InventorySource.BodyBounds(walker).center,target)<.05f,"Телепортация в "+target);
            Debug.Log($"WorkshopCast PASS {target}, дополнительное ожидание {waited} кадров, мана {walker.mana}.");
        }

        internal void Move(Vector2 input,int frames,float stop=float.NaN,bool jump=false,bool drop=false,bool sprint=false,
            Vector2? charge=null)
        {
            for(int t=0;t<frames;t++)
            {
                if(input.x>0?walker.x>=stop:input.x<0?walker.x<=stop:input.y>0?walker.y>=stop:walker.y<=stop)break;
                if(platforms!=null)
                {
                    elapsed+=1d/60;
                    platforms.Step(1d/60);
                }
                motion.Step(walker,input,jump && t==0,1f/60,sprint:sprint,jumpHeld:jump,dropThrough:drop && t==0,
                    teleportCursor:charge,teleportHeld:charge.HasValue && !releasing);
                if(Level=="workshop")recovery.Step(walker,walker.spendingMovementMana,acceleration,1f/60);
                if(RatForm.Dose(walker) is { } dose)
                    Check(dose.seconds>1d/60,"Истекло время превращения на маршруте");
                if(walker.progression?.stimulants?.effects.Count>0)
                    walker.progression.stimulants.Advance(1d/60,walker);
            }
        }
        internal void StrikeTerrain(Vector2 direction,int index)
        {
            var actor=walker;
            var definition=WeaponCatalog.Get(actor.weapon);
            var origin=WeaponPose.Origin(actor);
            var sweep=new MeleeSweep(actor.weapon,origin,direction.normalized,definition.range,room,1,WeaponPose.MeleeReachLimit(actor));
            sweep.Advance(origin,sweep.Duration,segment=>
            {
                var attack=new AttackEvent {id="wall-"+index,attacker=actor.id,weapon=actor.weapon,level=room.id,
                    originX=segment.start.x,originY=segment.start.y,endX=segment.end.x,endY=segment.end.y,
                    speed=segment.speed,radius=MeleeSweep.ContactRadius,meleeAnchor=segment.Anchor()};
                CoopSession.ApplySwingToWall(world,room,actor,attack,definition);
            },room);
        }

        internal void BreakWithCrowbar(string id,string definition,int health)
        {
            var actor=walker;
            var barrier=world.FindDoor(id);
            var origin=actor.Position+Vector2.up*.8f;
            var end=origin+Vector2.right;
            Check(barrier is {Blocks:true} && barrier.definition==definition && barrier.integrity?.health==health &&
                ShotObstacles.FirstContact(room,origin,end,out var surface).HasValue && surface.sourceDoorId==barrier.id,
                "Преграда перед ломом "+id);

            // Задаём короткий контакт от персонажа. Анимация замаха в проверке не участвует.
            var attack=new AttackEvent {id="crowbar:"+id,attacker=actor.id,weapon=actor.weapon,level=actor.level,
                sourceOwner=actor.owner,sourcePlayer=true,originX=origin.x,originY=origin.y,endX=end.x,endY=end.y,speed=4,radius=.08f};
            var request=new DoorDamageRequestData {world=world.worldId,door=barrier.id,decisionActor=actor.id,
                decisionGeneration=actor.generation,decisionLifecycle=actor.lifecycleSequence,sourceGeneration=actor.generation,
                sourceLifecycle=actor.lifecycleSequence,attack=attack,contact=new Vector2(barrier.x,origin.y)};
            var ledger=new DoorDamageAttackLedger();
            Check(actor.weapon=="crowbar" && ledger.Record(world.worldId,actor,attack)==null,"Регистрация удара ломом");
            var change=DoorDamageRequestRules.Apply(world,actor,request,false,ledger,new CatalogDoorImpactDamage(),
                key=>WeaponCatalog.Get(key),out var reason);
            Check(change==DoorChange.Changed && barrier.Destroyed && !barrier.Blocks,"Разрушение "+id+" "+reason);
            Refresh();
        }

        internal void Disarm(string id)
        {
            walker.progression.skills["sneak"]=20;
            var alarm=FactoryPanel.AttachedTo(world,Level,id);
            Check(alarm!=null && alarm.Available(world,walker,room) &&
                FactoryContentSources.Security(world,Level).AttemptPanel(world,alarm,new PanelState(),walker,
                    new System.Random(0))==FactoryPanel.Result.Success,"Снятие сигнализации "+id);
        }

        internal void Close(string id)
        {
            var door=world.FindDoor(id);
            Check(door!=null && door.open && !DoorOccupancy.IsOccupied(world,door),"Нельзя закрыть люк "+id);
            Check(DoorOperations.SetOpen(door,walker,door.revision,false,new NearbyDoorAccess(),false,out var why)==DoorChange.Changed &&
                door.Blocks,id+" "+why);
            Refresh();
        }

        internal void Open(string id,bool pick=false)
        {
            var door=world.FindDoor(id);
            Check(door!=null && door.Locked==pick && !door.open,id);
            var access=new NearbyDoorAccess();
            if(door.alarmLevel>0)
            {
                Disarm(id);
                Check(door.alarmLevel==0,"Осталась сигнализация "+id);
            }
            if(pick)
            {
                var skill=door.skillLock;
                double chance=LockSkillRules.SuccessChance(skill.kind,skill.difficulty,skill.masterRank,walker.progression);
                Check(!door.LockJammed && access.Rejection(walker,door)==null && LockSkillRules.HasTool(walker,skill.kind) && chance>0,
                    "Замок недоступен "+id);
                // Другие маршруты пока предполагают успешный бросок у доступного замка.
                if(Level=="workshop")
                {
                    double roll=lockRoll.NextDouble();
                    Check(roll<chance,"Неудачный бросок у замка "+id);
                    Debug.Log($"WorkshopLock PASS {id} шанс {chance}, бросок {roll}.");
                }
                DoorOperations.ReleaseLock(door,true);
                door.revision++;
                // У интерактивного поля успешное отключение сразу открывает проход.
                if(door.open)
                {
                    Check(!door.Blocks,"Поле осталось после отключения "+id);
                    Refresh();
                    return;
                }
            }
            Check(DoorOperations.SetOpen(door,walker,door.revision,true,access,false,out var why)==DoorChange.Changed,id+" "+why);
            Refresh();
        }
        internal void Finish(string dialogue)
        {
            Check(FactoryContentSources.EnterCampaignArea(world,walker) &&
                CampaignProgress.Finish(world.campaign,Level,dialogue,CampaignCatalog.Load(),out _),dialogue);
        }

        internal void CrossInterior(string id)
        {
            TravelPoint Point(string level,string key)=>Array.Find(FactoryContentSources.Require(world,level).TravelPoints(level),
                p=>p.id==key)??throw new InvalidOperationException("Нет перехода "+key);
            var exit=Point(Level,id);
            CheckExit(exit);
            var arrival=Point(exit.destination,exit.arrivalPoint);
            Check(TravelRules.MatchesInterior(exit,arrival),"Обратная сторона перехода "+id);
            var destination=RoomLayout.Load(exit.destination,world);
            Check(arrival.HasLanding(destination,Anatomy.Movement(walker)),"Место выхода "+arrival.id);
            TravelRules.Apply(walker,exit.destination,destination,arrival);
            Refresh();
            Check(arrival.HasLanding(room,Anatomy.Movement(walker)),"Занят выход "+arrival.id);
        }

        internal void CheckExit(TravelPoint exit)
        {
            Check(exit.Interactable(world,walker,room) &&
                TravelRules.Rejection(walker,Level,exit.destination,walker.generation,walker.lifecycleSequence,false,exit,world)==null,
                "Выход "+exit.id+" "+exit.Bounds);
        }
    }
}
