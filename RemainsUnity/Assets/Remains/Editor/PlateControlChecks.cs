using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PlateControlChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Кнопки и проёмы. "+detail);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            VerifyRooms("bunker","sh_pogruzochnyy_dok","vertikal","sh_kamery_smertnikov");
            VerifyRooms(WorldFactories.StageLevel("canter",3),"podval","podval3","reshetki","tekhnika","tekhnika3","ubezhishche3");
            VerifyRooms(WorldFactories.StageLevel("mane",2),"ko-biblioteka");
            VerifyRooms("mbase","krlx_khab_back");
            Debug.Log("PlateControlChecks PASS");
        }

        static void VerifyRooms(string region,params string[] rooms)
        {
            var pending=rooms.Select(name=>"remains:"+WorldFactories.Land(region)+":"+name).ToHashSet();
            var catalog=FactoryCatalogAsset.ForLand(WorldFactories.Land(region));
            for(int seed=104;seed<204 && pending.Count>0;seed++)
            {
                var world=NewGameWorld.Create(seed,WorldMode.StorySkipIntro);
                MechanismPersistence.Prepare(world,()=>{});
                ContainerAppearancePersistence.Prepare(world,()=>{});
                for(int index=0;index<=WorldFactories.Stage(region);index++)
                    FactoryPreparation.CreateRegion(world,index==0?WorldFactories.BaseRegion(region):
                        WorldFactories.StageLevel(WorldFactories.BaseRegion(region),index));
                var layout=WorldFactories.Require(world,region,FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint);
                string level=region;
                if(!layout.Cells.Any(c=>pending.Contains(c.Template)))
                {
                    if(!layout.Cells.Any(c=>pending.Contains(c.Back)))continue;
                    level=new FactoryInteriors(region,layout,catalog.Templates).Rooms.First(r=>pending.Contains(r.Entrance.Back)).Level;
                }
                LevelTimeMigration.Prepare(world,new[]{level});
                FactoryContentSources.Prepare(world,level);
                try
                {
                    var room=FactoryContentSources.Require(world,level);
                    var root=room.GetComponent<FactoryLevelRoot>();
                    var batch=RoomContentBatch.Read(room,level);
                    RoomContentInstaller.Apply(world,batch);
                    foreach(var group in root.Objects.Where(p=>pending.Contains(p.Room.Template.Template) &&
                        p.Source.Type is "remains:obj:knop4" or "remains:obj:knop2").GroupBy(p=>p.Room))
                    {
                        if(!pending.Remove(group.Key.Template.Template))continue;
                        foreach(var control in group)Verify(StateJson.Copy(world),batch,root,control);
                    }
                }
                finally{FactoryContentSources.Discard(world,level);}
            }
            Check(pending.Count==0,"Нет проверки комнат "+string.Join(", ",pending));
        }

        static void Verify(WorldState world,RoomContentBatch batch,FactoryLevelRoot root,FactoryPlacedObject control)
        {
            string level=root.Prepared.Level,id=control.Id;
            var expected=root.Objects.Where(p=>p.Room==control.Room && p!=control &&
                p.Source.Params.TryGetValue("allid",out var group) && group==control.Source.Params["allid"]).ToArray();
            var button=world.mechanismButtons.Single(b=>b.id==id);
            bool swap=control.Source.Params["allact"]=="swap";
            Check(expected.Length>0 && button.doors.Count==expected.Length && expected.All(p=>button.doors.Contains(p.Id)),id);
            var security=FactoryContentSources.Security(world,level);
            bool target=control.Source.Type=="remains:obj:knop2";
            var panel=target?null:security.Panel(id);
            var untouched=world.doors.Where(d=>d.level==level && !button.doors.Contains(d.id))
                .ToDictionary(d=>d.id,d=>(d.open,d.Locked,d.switchLocked,d.revision));
            var actor=new ActorState {id="plate-test",player=true,connected=true,level=level,health=100,
                actorType="pony",progression=new CharacterProgression(),Position=new Vector2(button.x,button.y)};
            world.actors.Add(actor);
            var operations=new MechanismOperations(world);
            var replica=new MechanismReplicaChecks(world);
            void Send(int step)
            {
                replica.Send(id);
                Check(Valid(replica.Guest,step),"Состояние проёмов у гостя "+id);
            }
            var radius=MechanismCatalogAsset.Load().Button(button.definition).CreateDefinition().interactionRadius;
            bool Press(int n)=>operations.TryToggleDoors(actor,button,radius,button.revision,"mechanism:test:"+id+":"+n,10).Changed;
            bool Valid(WorldState w,int step)=>expected.All(p=>
            {
                bool initial=p.Source.Params.ContainsKey("open");
                bool open=step==0?initial:!swap || (step==1?!initial:initial);
                var door=w.FindDoor(p.Id);
                bool manual=p.Source.Type!="remains:obj:platform1" && (!target || step>0 && door.definition=="door3");
                return !door.Destroyed && door.open==open && door.Blocks!=open && door.CanInteract==manual &&
                    (step==0?!swap || door.definition is not ("door3" or "door4") || door.Locked:!door.Locked);
            }) && untouched.All(pair=>
            {
                var d=w.FindDoor(pair.Key);
                return (d.open,d.Locked,d.switchLocked,d.revision)==pair.Value;
            });
            Check(Valid(world,0),"Исходные проёмы "+id);
            if(target)
            {
                var shot=new TrialControls(world);
                var room=RoomLayout.Load(level,world);
                var center=button.trial.Bounds(button).center;
                var directions=new[]{Vector2.left,Vector2.right,Vector2.up,Vector2.down};
                var origins=directions.Select(dir=>center+dir*1.6f).ToArray();
                var clear=origins.Where(from=>ShotObstacles.Limit(room,from,center)>=1).ToArray();
                Check(clear.Length>0,"Нет линии огня "+id);
                foreach(var blocked in origins.Where(from=>ShotObstacles.Limit(room,from,center)==0))
                    Check(!shot.Flight(level,blocked,center,DamageTypes.Bullet,room,8) && Valid(world,0),
                        "Попадание через препятствие "+id);
                var muzzle=clear[0];
                Check(!shot.Flight(level,muzzle,Vector2.Lerp(muzzle,center,.5f),DamageTypes.Bullet,room,9) &&
                    Valid(world,0),"Промах "+id);
                var original=StateJson.Copy(world);
                Check(shot.Flight(level,muzzle,center,DamageTypes.Bullet,room,10) && button.pressed && Valid(world,1),
                    $"Выстрел {id} от {muzzle} к {center}, предел {ShotObstacles.Limit(room,muzzle,center)}");
                Send(1);
                if(expected.Length==1 && expected[0].Source.Type=="remains:obj:door3")
                {
                    var gate=world.FindDoor(expected[0].Id);
                    TrialSwitch.SetOpen(world,gate,false,11);
                    replica.Send(id);
                    Check(replica.Guest.FindDoor(gate.id).Blocks,"Закрытие двери у гостя "+id);
                    Check(gate.Blocks && shot.Flight(level,muzzle,center,DamageTypes.Bullet,room,12) &&
                        Valid(world,1),"Повторный выстрел после закрытия "+id);
                    Send(1);
                }
                var other=original.mechanismButtons.Single(b=>b.id==id);
                Check(new MechanismOperations(original).TryToggleDoors(original.actors.Single(a=>a.id==actor.id),other,
                    radius,0,"mechanism:test:"+id+":hand",10).Changed && Valid(original,1),"Ручное нажатие "+id);
            }
            else
            {
                Check(panel is {RequiresHold:true,kind:PanelKind.Data} && panel.Difficulty>2,"Электронный замок "+id);
                Check(!Press(0) && button.revision==0,"Обход замка "+id);
                Check(security.AttemptPanel(world,panel,new PanelState(),actor,null,true)==FactoryPanel.Result.Success,id);
                security.ReadData(world,actor,id);
                Check(Valid(world,0) && !button.pressed && Press(1) && Valid(world,1),"Первое нажатие "+id);
                Send(1);
                if(expected[0].Source.Type=="remains:obj:hatch2")
                {
                    var hatch=world.FindDoor(expected[0].Id);
                    var position=actor.Position;
                    actor.Position=hatch.Bounds.center;
                    TrialSwitch.SetOpen(world,hatch,false,11);
                    Check(hatch.open && Valid(world,1),"Закрытие занятого люка "+hatch.id);
                    actor.Position=position;
                }
                Check(Press(2) && Valid(world,2),"Возврат "+id);
                Send(2);
            }
            world.actors.Remove(actor);
            var saved=replica.Restore();
            saved.actors.RemoveAll(a=>a.id==actor.id);
            RoomContentInstaller.Apply(saved,batch);
            int steps=target && expected[0].Source.Type!="remains:obj:door3"?1:2;
            Check(Valid(saved,steps) && saved.mechanismButtons.Single(b=>b.id==id).revision==steps &&
                (target || FactorySecurity.Disabled(saved,id)),"Повторная установка "+id);
            Debug.Log($"PlateRoom PASS {control.Room.Template.Template} seed={world.seed} group={button.groupId} count={expected.Length} target={target} ticks={replica.Sequence} difficulty={panel?.Difficulty}");
        }
    }
}
