using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Presentation;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class LabyrinthMovementChecks
    {
        public static void Run()=>Prepare(false);
        public static void CheckDestruction()
        {
            try
            {
                FactoryEnemyScalingChecks.CheckSavedReturn();
                CheckParentReuse();
                ExplorationChecks.CheckThinBarrier();
                ExplorationChecks.CheckFloorFace();
                MeleeImpactAudioChecks.Run();
                Debug.Log("Обзор и контакты PASS");
                Run();
                CheckBranchLighting();
                Debug.Log("Terrain damage PASS");
            }
            catch(Exception error)
            {
                if(!Application.isBatchMode)throw;
                Debug.LogException(error);
                UnityEditor.EditorApplication.Exit(1);
            }
        }
        private static void CheckParentReuse()
        {
            const string parent="factory:0";
            var actor=new ActorState{id="viewer",player=true,connected=true,level=parent};
            var world=new WorldState {worldId="parent-test",mechanismVersion=1};
            world.actors.Add(actor);
            int loads=0;
            using var geometry=new SimulationGeometry(level=>{
                if(level==parent)loads++;
                return new RoomLayout{id=level,platforms=Array.Empty<RoomSurface>()};
            });
            geometry.Reconcile(world);
            var original=geometry.Get(parent);
            actor.level=parent+":trial:1,0";
            geometry.Reconcile(world);
            if(geometry.Find(parent)!=null)throw new InvalidOperationException("Завод остался активным в испытании.");
            actor.level=parent;geometry.Reconcile(world);
            if(loads!=1 || !ReferenceEquals(original,geometry.Get(parent)))throw new InvalidOperationException("Завод пересоздан при возврате.");
            actor.level=parent+":trial:1,0";geometry.Reconcile(world);
            world.seed++;actor.level=parent;geometry.Reconcile(world);
            if(loads!=2)throw new InvalidOperationException("Повторно использована геометрия другого зерна.");
            Debug.Log("Возврат к геометрии завода PASS");
        }
        public static void CheckBranchLighting()=>Prepare(true);
        static void Prepare(bool lighting)
        {
            Anatomy.Load();ActorTypes.Load();WeaponCatalog.Load();PonyAnimationData.Load();
            var world=new WorldState {mechanismVersion=1,worldId="labyrinth-path",seed=104};
            try
            {
                var factory=FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
                var layout=FactoryLayoutReader.Read(factory.layout,factory.level);
                RoomTrialCatalog.Load().Prepare(layout);
                string level=RoomTrialCatalog.Level(factory.level,layout.Cells.Single(c=>c.TrialId=="labirint"));
                FactoryContentSources.Prepare(world,level);
                var source=FactoryContentSources.Require(world,level);
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(source,level));
                var entrance=RoomTravelPointAuthoring.ReadAll(source,level).Single(p=>p.id==level+":return");
                if(lighting)
                {
                    CheckLighting(StateJson.Copy(world),level,entrance);
                    if(!layout.Cells.Where(c=>c.TrialId!=null && c.TrialId!="labirint")
                        .Any(c=>CheckOrdinary(StateJson.Copy(world),RoomTrialCatalog.Level(factory.level,c))))
                        throw new InvalidOperationException("В испытаниях нет составной стены.");
                    return;
                }
                SavedPlacementChecks.Run();
                foreach(int fps in new[]{30,60,120})Check(StateJson.Copy(world),level,entrance,fps);
            }
            finally {FactoryContentSources.Clear();}
        }

        static Func<Rect,bool> Tiles(GameObject visual,float size)
        {
            var layers=visual.GetComponentsInChildren<UnityEngine.Tilemaps.Tilemap>(true)
                .Where(map=>map.GetComponent<UnityEngine.Tilemaps.TilemapRenderer>().sharedMaterial is {} mat &&
                    mat.HasProperty("_EdgeWidth") && mat.GetFloat("_EdgeWidth")>0).ToArray();
            return Drawn;
            bool Drawn(Rect cell)
            {
                var tile=new Vector3Int(Mathf.RoundToInt(cell.x/size)*2,Mathf.RoundToInt(cell.y/size)*2,0);
                return layers.Any(map=>map.HasTile(tile) || map.HasTile(tile+Vector3Int.right) ||
                    map.HasTile(tile+Vector3Int.up) || map.HasTile(tile+Vector3Int.right+Vector3Int.up));
            }
        }

        static bool CheckOrdinary(WorldState world,string level)
        {
            FactoryContentSources.Prepare(world,level);
            var room=RoomAuthoring.Load(level,world).CreateLayout(false);
            float step=room.terrain.Cell;
            var authored=room.platforms;
            var regular=authored.FirstOrDefault(s=>!s.oneWay && s.width>=step*3 && s.height>=step-.001f &&
                room.terrain.Material(Mathf.RoundToInt(s.x/step)+1,Mathf.RoundToInt(s.y/step)) is {Threshold:>0});
            if(regular==null)return false;
            RegionWallChecks.InstallObstacles(world,FactoryContentSources.Require(world,level),level);
            world.actors.Add(new ActorState {id="wall",player=true,connected=true,level=level,health=100,actorType="pony",anatomy="pony"});
            var visual=AuthoredRoomVisual.Create(level,room,world);
            try
            {
                var view=visual.GetComponent<FactoryLevelView>();
                var terrain=room.terrain??throw new InvalidOperationException("Нет материалов Лабиринта.");
                float cell=terrain.Cell;

                var pos=new Vector2Int(Mathf.RoundToInt(regular.x/cell)+1,Mathf.RoundToInt(regular.y/cell));
                var rect=terrain.Bounds(pos);
                // Texels rounds outward. Exclude neighbouring cells at fractional world coordinates.
                var probeBounds=Rect.MinMaxRect(rect.xMin+.01f,rect.yMin+.01f,rect.xMax-.01f,rect.yMax-.01f);
                var key=TerrainDurability.Target(room,regular,rect.center);
                var material=terrain.Material(pos.x,pos.y);
                if(key==null)throw new InvalidOperationException("Нет цели у стены "+regular.texture);
                var cut=StateJson.Copy(world);cut.branchId="cut";
                if(TerrainDurability.Damage(cut,room,key,"weak",material.Threshold*.5f) ||
                    cut.wallBlocks.Count!=world.wallBlocks.Count)throw new InvalidOperationException("Подпороговый контакт изменил мир.");
                WallReplicationChecks.Check(world,level,key,()=>RoomAuthoring.Load(level,world).CreateLayout(false),ordinary:rect.center);
                if(!TerrainDurability.Damage(cut,room,key,"cut",material.Hp))throw new InvalidOperationException("Стена не разрушена.");
                var Drawn=Tiles(visual,cell);
                void Show(WorldState state)
                {
                    room.platforms=authored;
                    using var geometry=new SimulationGeometry(_=>room);
                    geometry.Reconcile(state);
                    view.Synchronize(room,state,geometry.OcclusionRevision(level));
                    view.Focus(rect.center);
                    view.SetViewArea(new Rect(rect.center.x-6,rect.center.y-4,12,8));
                    view.RenderMuzzleFlashes(null,null,null);
                }
                Show(world);
                var existing=view.Light;
                visual.SetActive(false);
                visual.SetActive(true);
                view.RestoreWindow();
                if(!ReferenceEquals(existing,view.Light))throw new InvalidOperationException("Свет пересоздан при возврате.");
                double initialAlpha=FactoryDoorLightChecks.ReadAlpha(view.Light,probeBounds);
                Show(StateJson.Copy(cut));
                bool Inside(Vector2 p)=>RoomSurfaces.NearStatic(room,new Rect(p,Vector2.one*.001f)).Any(s=>
                    !s.oneWay && new Rect(s.x,s.y,s.width,s.height).Contains(p));
                if(Drawn(rect) || Inside(rect.center) || !Inside(rect.center+Vector2.right*cell) || !Inside(rect.center-Vector2.right*cell))
                    throw new InvalidOperationException("Неверное разбиение стены "+key);
                double cutAlpha=FactoryDoorLightChecks.ReadAlpha(view.Light,probeBounds);
                Show(world);
                if(!Drawn(rect) || cutAlpha!=0 || initialAlpha<=cutAlpha || !Inside(rect.center) || initialAlpha!=FactoryDoorLightChecks.ReadAlpha(view.Light,probeBounds))
                    throw new InvalidOperationException($"Не обновилась маска стены {key}: {initialAlpha}/{cutAlpha}");
                Debug.Log($"Обычная стена PASS: {key}, {material.Id}, {initialAlpha} → {cutAlpha} → {initialAlpha}");
                return true;
            }
            finally {UnityEngine.Object.DestroyImmediate(visual);}
        }

        static void CheckLighting(WorldState world,string level,TravelPoint entrance)
        {
            var room=RoomAuthoring.Load(level,world).CreateLayout(false);
            var plug=room.wallBlocks.OrderBy(b=>b.x).First();
            string id=plug.WorldId(level);
            var bounds=new Rect(plug.x,plug.y,plug.width,plug.height);
            var actor=new ActorState {id="visitor",owner="visitor",player=true,connected=true,anatomy="pony",
                actorType="pony",health=100,pose="idle",facing=-1};
            TravelRules.Apply(actor,level,room,entrance);
            actor.x=bounds.xMax+.8f;actor.y=bounds.center.y-.55f;
            world.actors.Add(actor);
            var opened=StateJson.Copy(world);
            opened.branchId="opened";
            var block=opened.wallBlocks.Single(b=>b.id==id);
            block.ApplyContact("branch-check",block.health);
            var visual=AuthoredRoomVisual.Create(level,room,world);
            try
            {
                var view=visual.GetComponent<FactoryLevelView>();
                var field=new ExplorationField();
                var authored=room.platforms;
                var Drawn=Tiles(visual,plug.width);
                double Show(WorldState state,bool intact)
                {
                    // Independent admissions may report the same local revision in different branches.
                    // Start each admission from the authored surfaces, without the prior dynamic layer.
                    room.platforms=authored;
                    using var geometry=new SimulationGeometry(_=>room);
                    geometry.Reconcile(state);
                    if(room.platforms.Count(surface=>surface.sourceWallBlockId==id)!=(intact?1:0))
                        throw new InvalidOperationException("Неверная коллизия пробки "+id);
                    long revision=geometry.OcclusionRevision(level);
                    view.Synchronize(room,state,revision);
                    view.Focus(bounds.center);
                    view.SetViewArea(new Rect(bounds.center.x-6,bounds.center.y-4,12,8));
                    view.RenderMuzzleFlashes(null,null,null);
                    if(Drawn(bounds)!=intact || view.IsWallBlockVisible(id)!=intact || view.PresentedDoorRevision!=revision ||
                        !field.Refresh(state,state.Find(actor.id),room,revision,true))
                        throw new InvalidOperationException($"Лабиринт, ветка {state.branchId}, блок {id}, ожидался целым={intact}, виден={view.IsWallBlockVisible(id)}, версия={revision}.");
                    return FactoryDoorLightChecks.ReadAlpha(view.Light,bounds);
                }
                double before=Show(world,true);
                var fog=field.Fog.ToArray();var map=field.Map.ToArray();
                double after=Show(opened,false);
                if(before<=after || fog.SequenceEqual(field.Fog) || map.SequenceEqual(field.Map))
                    throw new InvalidOperationException($"Не проявился проход в Лабиринте: свет {before}/{after}, прежний туман {fog.SequenceEqual(field.Fog)}, прежняя карта {map.SequenceEqual(field.Map)}.");
                double restored=Show(StateJson.Copy(world),true);
                if(before!=restored || !fog.SequenceEqual(field.Fog) || !map.SequenceEqual(field.Map))
                    throw new InvalidOperationException("В Лабиринте остался проход из другой ветки.");
                Debug.Log($"Labyrinth lighting PASS: {id}, {before} → {after} → {restored}, туман и миникарта восстановлены.");
            }
            finally {UnityEngine.Object.DestroyImmediate(visual);}
        }

        static void CheckSavedPassage(WorldState state,string level,string actorId,string blockId)
        {
            foreach(bool legacy in new[]{false,true})
            {
                var world=StateJson.Copy(state);
                var actor=world.Find(actorId);
                var original=StateJson.ToJson(actor);
                var batch=RoomContentBatch.Read(FactoryContentSources.Require(world,level),level);
                if(legacy)
                {
                    // A save from before destructible trial terrain has no records for the plug.
                    world.wallBlocks.RemoveAll(b=>b.level==level);
                    world.contentPatches.Remove(batch.wallBlocks.Patch);
                    if(!RoomContentInstaller.Apply(world,batch))throw new InvalidOperationException("Не добавлена пробка старого мира.");
                }
                var room=RoomLayout.Load(level,world);
                StartupRoomPlan.PreparePlacement(world,level,room,0);
                if(world.wallBlocks.Single(b=>b.id==blockId).Destroyed==legacy)
                    throw new InvalidOperationException("Неверное состояние пробки после загрузки.");
                bool repaired=SavedActorPlacement.Repair(actor,room,"Лабиринт, позиция в проходе");
                if(repaired!=legacy || !legacy && StateJson.ToJson(actor)!=original ||
                    !ActorTerrainMotion.IsClear(room,Anatomy.Movement(actor),actor.Position) ||
                    legacy && !ActorTerrainMotion.Supported(room,Anatomy.Movement(actor),actor.Position) ||
                    SavedActorPlacement.Repair(actor,room,"Лабиринт, повторная проверка"))
                    throw new InvalidOperationException($"Лабиринт: загрузка в проходе, legacy={legacy}, перенос={repaired}, позиция={actor.Position}.");
                Debug.Log($"Saved passage PASS: legacy={legacy}, перенос={repaired}, позиция={actor.Position}.");
            }
        }

        static void CheckHandContacts(WorldState world,RoomLayout room,ActorState actor,WallBlockState plug)
        {
            foreach(var key in new[]{"crowbar","spear",PonyStrikeRules.Punch})
            {
                var copy=StateJson.Copy(world);
                var player=copy.Find(actor.id);player.facing=-1;player.weapon=key;
                var definition=WeaponCatalog.Get(key);
                var block=copy.wallBlocks.Single(b=>b.id==plug.id);
                if(key==PonyStrikeRules.Punch)
                {
                    var punch=new AttackEvent {id="check-punch",weapon=key,attacker=player.id,level=room.id};
                    PonyStrikeRules.ApplyStrikeToBlocks(copy,room,player,punch,MeleeSweep.ContactRadius);
                }
                else
                {
                    var origin=WeaponPose.Origin(player);
                    var sweep=new MeleeSweep(key,origin,Vector2.left,definition.range,room,1,WeaponPose.MeleeReachLimit(player));
                    sweep.Advance(origin,sweep.Duration,segment=>
                    {
                        var attack=new AttackEvent {id="check-"+key,attacker=player.id,weapon=key,level=room.id,
                            originX=segment.start.x,originY=segment.start.y,endX=segment.end.x,endY=segment.end.y,
                            speed=segment.speed,radius=MeleeSweep.ContactRadius,meleeAnchor=segment.Anchor()};
                        CoopSession.ApplySwingToWall(copy,room,player,attack,definition);
                        if(CoopSession.ApplySwingToWall(copy,room,player,attack,definition))
                            throw new InvalidOperationException("Повторно засчитан контакт "+key);
                    },room);
                }
                float damage=key switch {"crowbar"=>80,"spear"=>10,_=>4};
                if(definition.MeleeStructureDamage!=damage || block.health!=Mathf.Max(0,plug.health-(damage>=plug.damageThreshold?damage:0)))
                    throw new InvalidOperationException($"Нет контакта {key}, позиция {player.Position}, остаток {block.health}.");
                Debug.Log($"Контакт {key} PASS: {plug.health} → {block.health}");
            }
        }

        static void Check(WorldState world,string level,TravelPoint entrance,int fps)
        {
            using var geometry=new SimulationGeometry(_=>RoomAuthoring.Load(level,world).CreateLayout(false));
            var room=geometry.PrepareEntry(world,level);
            var actor=new ActorState {id="visitor",owner="visitor",player=true,connected=true,anatomy="pony",
                actorType="pony",health=100,pose="idle",facing=1};
            TravelRules.Apply(actor,level,room,entrance);
            world.actors.Add(actor);
            geometry.OcclusionChanged+=(_,changed,_)=>ActorBodySupport.InvalidateRoom(changed);
            geometry.MarkEntryPrepared(room);
            geometry.Reconcile(world);
            ActorBodySupport.Bind(actor,room);
            var motion=new MovementController(room);
            var field=new Remains.Presentation.ExplorationField();
            var plug=room.wallBlocks.OrderBy(b=>b.x).First();
            float cell=plug.width;
            Vector2 Tile()=>(actor.Position-new Vector2(plug.x,plug.y))/cell+new Vector2(7,19);
            void Step(Vector2 input,bool jump=false,bool held=false)
            {
                ActorPose.Advance(actor,1f/fps);
                motion.Step(actor,input,jump,1f/fps,jumpHeld:held);
                if(fps==60)ExplorationChecks.CheckViewer(field,world,actor,room,geometry.OcclusionRevision(level));
            }
            void Until(string phase,Vector2 input,Func<bool> reached)
            {
                for(int i=0;i<fps*5 && !reached();i++)Step(input);
                if(!reached())throw new InvalidOperationException($"Лабиринт {fps}: {phase}, клетка {Tile()}, вход {entrance.Arrival}, блок {plug.id}, поза {actor.pose}.");
            }

            Until("спуск",Vector2.right,()=>Tile().y<19.1f);
            var climb=Vector2.up+Vector2.left;
            for(int i=0;i<fps*2;i++)Step(climb);
            if(Mathf.Abs(actor.x-Anatomy.Movement(actor).width*.5f-plug.x-cell)>.01f)
                throw new InvalidOperationException($"Лабиринт {fps}: нет контакта с пробкой {plug.id}, клетка {Tile()}, поза {actor.pose}.");
            var block=world.wallBlocks.Single(b=>b.id==plug.WorldId(level));
            if(fps==60)CheckHandContacts(world,room,actor,block);
            if(fps==60)WallReplicationChecks.Check(world,level,block.id,()=>RoomAuthoring.Load(level,world).CreateLayout(false),actor.id);
            void Kick(int facing,params WallBlockState[] blocks)
            {
                for(int i=0;i<fps/2;i++)motion.Step(actor,Vector2.zero,false,1f/fps,lookAtX:actor.x+facing);
                var strikes=new PonyStrikes();
                var ledger=new DoorDamageAttackLedger();
                for(int attempt=1;attempt<=2;attempt++)
                {
                    if(!strikes.Begin(actor,true,room))
                        throw new InvalidOperationException($"Лабиринт {fps}: нельзя начать пинок в {Tile()}, поза {actor.pose}, присед {actor.crouched}, лестница {actor.climbing}.");
                    int contacts=0,changes=0;
                    for(int i=0;i<fps*3 && strikes.Busy(actor);i++)
                    {
                        ActorPose.Advance(actor,1f/fps);
                        strikes.Step(world,actor.owner,1f/fps,_=>false,attack=>
                        {
                            contacts++;
                            attack.sourceOwner=actor.owner;
                            string reason=ledger.Record(world.worldId,actor,attack);
                            if(reason!=null)throw new InvalidOperationException(reason);
                            if(ledger.BeginStrikeWallResolution(attack.id) &&
                                PonyStrikeRules.ApplyStrikeToBlocks(world,room,actor,attack,MeleeSweep.ContactRadius))changes++;
                        });
                    }
                    if(contacts!=2 || changes!=1 || blocks.Any(b=>b.health!=(attempt==1?10:0)))
                        throw new InvalidOperationException($"Лабиринт {fps}: пинок {attempt}, клетка {Tile()}, тело {actor.BodyPosition}, направление {actor.facing}, контакты {contacts}, изменений {changes}, остаток {string.Join(",",blocks.Select(b=>b.health))}.");
                }
                Debug.Log($"Labyrinth kick PASS {fps}, блоков {blocks.Length}: 40 → 10 → 0");
            }
            Kick(1,block);
            world=StateJson.Copy(world);
            actor=world.Find(actor.id);
            geometry.Reconcile(world);
            room=geometry.Get(level);
            ActorBodySupport.Bind(actor,room);
            motion=new MovementController(room);
            Until("войти в пролом",climb,()=>Tile().x<7.5f);
            if(!actor.crouched)throw new InvalidOperationException("В проходе пони должна ползти.");
            if(fps==60)CheckSavedPassage(world,level,actor.id,block.id);
            Until("встать за проломом",climb,()=>!actor.crouched && Tile().x<6.25f);
            Debug.Log($"Labyrinth opening PASS {fps}: {Tile()}");
            Until("пол под проходом",Vector2.zero,()=>Tile().y<14.01f);
            Until("под стенкой",Vector2.right+Vector2.down,()=>Tile().x>=4.9f);
            Until("встать перед прыжком",Vector2.up,()=>!actor.crouched);
            for(int i=0;i<fps/4;i++)Step(Vector2.zero);
            Step(Vector2.zero,true,true);
            for(int i=0;i<fps*2;i++)Step(Vector2.zero,false,true);
            Until("правый проход",Vector2.right+Vector2.down,()=>Tile().x>11.8f);
            Until("площадка над спуском",Vector2.right,()=>Tile().x>=14.8f);
            for(int i=0;i<fps;i++)Step(Vector2.zero);
            DoubleDown();
            Until("спуск с платформы",Vector2.zero,()=>Tile().y<10.1f);
            Until("пригнуться под лестницей",Vector2.down,()=>actor.crouched);
            Until("под лестницей",Vector2.right,()=>Tile().x>=25.8f);
            Until("уступ над коридором",Vector2.up+Vector2.right,()=>Tile().x>=28.3f && Tile().y>10.9f);
            Debug.Log($"Labyrinth corridor PASS {fps}: {Tile()}");
            for(int i=0;i<fps/3;i++)Step(Vector2.zero);
            Step(Vector2.right,true,true);
            for(int i=0;i<fps;i++)Step(Vector2.right,false,true);
            Until("дальний пролёт",Vector2.right,()=>Tile().x>39.8f);
            Until("верх лестницы",Vector2.up,()=>Tile().y>=20.99f);
            Debug.Log($"Labyrinth ladder PASS {fps}: {Tile()}");

            WallBlockState Nearby(int x,int y)
            {
                var cellBlock=room.wallBlocks.Single(b=>Mathf.Abs(b.x-plug.x-(x-7)*cell)<.001f &&
                    Mathf.Abs(b.y-plug.y-(y-19)*cell)<.001f);
                if(Vector2.Distance(Tile(),new Vector2(x+.5f,y+.5f))>2.2f)
                    throw new InvalidOperationException($"Блок {x},{y} далеко от {Tile()}");
                return world.wallBlocks.Single(b=>b.id==cellBlock.WorldId(level));
            }
            void BreakFloor(int x,int y)
            {
                var state=Nearby(x,y);
                var definition=WeaponCatalog.Get("energy");
                var target=new Vector2(plug.x+(x-7+.5f)*cell,plug.y+(y-19+.5f)*cell);
                int hits=0;
                actor.weapon=definition.id;
                while(!state.Destroyed && hits<20)
                {
                    WeaponPose.Aim(actor,target,room);
                    Vector2 origin=WeaponPose.Muzzle(actor);
                    if(ShotObstacles.FirstContact(room,WeaponPose.RangedAnchor(actor),origin).HasValue)
                        throw new InvalidOperationException($"Лабиринт {fps}: поза пересекает преграду в {Tile()}.");
                    Vector2 endPoint=origin+WeaponPose.Direction(actor)*definition.range;
                    var launch=new AttackEvent {id=$"labyrinth-{x}-{y}-{hits}",weapon=definition.id,attacker=actor.id,
                        sourceOwner=actor.owner,sourcePlayer=true,level=level,originX=origin.x,originY=origin.y,endX=endPoint.x,endY=endPoint.y};
                    ProjectileLaunch.PrepareOwnerLaunch(launch,definition,.5f,.5f);
                    var flight=ProjectileLaunch.Create(launch,definition);
                    world.projectiles.Add(flight);
                    var path=flight.Path();
                    float before=state.health;
                    for(int i=0;i<fps*3 && !path.Finished;i++)
                    {
                        path.Advance(1f/fps,(start,end)=>
                        {
                            var contact=ShotObstacles.FirstContact(room,start,end,out var surface);
                            if(!contact.HasValue)return null;
                            var report=new WallBlockHitMessage {world=world.worldId,attack=launch.id,block=surface.sourceWallBlockId,
                                generation=flight.generation,segmentStart=Vector2.Distance(origin,start),segmentEnd=Vector2.Distance(origin,end)};
                            bool Submit(bool paused)=>CoopSession.TryApplyWallBlockHit(world,actor,report,_=>paused,geometry.Get);
                            if(report.block!=state.id || Submit(true) || !Submit(false) || Submit(false))
                                throw new InvalidOperationException($"Лабиринт {fps}: пол {state.id}, контакт {report.block}, точка {Tile()}, прочность {before} → {state.health}.");
                            return contact;
                        });
                        flight.traveled=path.Traveled;
                    }
                    world.projectiles.Remove(flight);
                    if(state.health!=Mathf.Max(0,before-definition.wallBlockDamage))
                        throw new InvalidOperationException($"Лабиринт {fps}: не принят контакт с полом {state.id}.");
                    hits++;
                    geometry.Reconcile(world,WorldChangeKind.WallBlocks);
                    for(int i=0;i<Mathf.CeilToInt(fps*definition.cooldown);i++)Step(Vector2.zero);
                }
                if(!state.Destroyed)throw new InvalidOperationException("Не разрушен блок "+state.id);
                Debug.Log($"Labyrinth floor PASS {fps}: {x},{y}, контактов {hits}");
            }
            void DoubleDown()
            {
                var before=Tile();
                float height=actor.y;
                for(int i=0;i<fps/15;i++)Step(Vector2.down);
                for(int i=0;i<fps/10;i++)Step(Vector2.zero);
                if(Mathf.Abs(actor.y-height)>.001f)
                    throw new InvalidOperationException($"Лабиринт {fps}: первое S сняло опору в {before}.");
                Step(Vector2.down);
                if(actor.y>=height-.0001f || actor.vy>=0)
                    throw new InvalidOperationException($"Лабиринт {fps}: двойное S не начало спуск из {before}, поза {actor.pose}, vy={actor.vy}.");
                Debug.Log($"Labyrinth double S PASS {fps}: {before} → {Tile()}");
            }
            void Drop()
            {
                for(int i=0;i<fps/3;i++)Step(Vector2.zero);
                DoubleDown();
            }
            Until("шахта",Vector2.right,()=>Tile().x>=42.7f);
            Drop();
            Until("деревянный пол",Vector2.zero,()=>Tile().y<11.01f);
            BreakFloor(42,10);BreakFloor(43,10);
            Until("дно шахты",Vector2.zero,()=>Tile().y<9.01f);
            Until("под полом",Vector2.down,()=>actor.crouched);
            Until("низкий тоннель",Vector2.left,()=>Tile().x<31.2f);
            Until("спуск в нишу",Vector2.zero,()=>Tile().y<7.01f);
            Until("выход из ниши",Vector2.right+Vector2.down,()=>Tile().x>32.9f);
            Until("нижний коридор",Vector2.zero,()=>Tile().y<4.01f);
            Until("балка над нижним этажом",Vector2.left,()=>Tile().x<24.25f);
            Drop();
            Until("нижний этаж",Vector2.zero,()=>Tile().y<1.01f);
            Until("подойти к перегородке",Vector2.right,()=>Tile().x>=24.2f);
            Kick(-1,Nearby(25,1),Nearby(25,2));
            geometry.Reconcile(world,WorldChangeKind.WallBlocks);
            Until("под сейфом",Vector2.right,()=>Tile().x>36.2f);
            for(int i=0;i<fps/3;i++)Step(Vector2.zero);
            Step(Vector2.zero,true,true);
            for(int i=0;i<fps*2;i++)Step(Vector2.zero,false,true);
            var trial=world.trials[level];
            var safe=world.containers.Single(c=>c.id==trial.remaining.Keys.Single());
            var rules=GameplayRuleSet.CreateDefault();
            var inspect=new ContainerInspectionContext(world,actor,safe);
            if(trial.completed || ContainerInspectionRules.Apply(world,actor,inspect,true,rules.Loot,rules.Deposit,out _)!=ContainerInspectChange.Rejected || trial.completed)
                throw new InvalidOperationException($"Лабиринт {fps}: испытание завершилось до осмотра или во время паузы.");
            var change=ContainerInspectionRules.Apply(world,actor,inspect,false,rules.Loot,rules.Deposit,out var reason);
            if(change!=ContainerInspectChange.Changed || !safe.appearance.opened || !trial.completed)throw new InvalidOperationException($"Лабиринт {fps}: сейф {safe.Position}, игрок {Tile()}, {reason}");
            Debug.Log($"Labyrinth safe PASS {fps}: {Tile()}");
        }
    }
}
