using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class AlicornSpellChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Магия аликорнов. "+detail);
        }

        // Windows 274b. After throwing the player, the boss stopped at tick 62
        // of attack 4 when normal perception forgot the player across the hall.
        private static void CheckHiddenPhase(ActorState boss,ActorState player,RoomLayout room)
        {
            boss.Position=room.alicornArena.Value+new Vector2(30.73377f,4.4f);
            player.Position=boss.Position+new Vector2(-20.32931f,4.03647f);
            var visitors=new[]{player};
            var magic=(boss.creature??=new NpcCreatureState()).alicorn=new AlicornCombat
                {ready=true,attack=4,phase=3,ticks=62,waypoint=4};
            var random=new System.Random(104);
            Check(NpcCreatureBehaviours.AbsoluteSight(boss) && magic.Vanished,"Босс не удерживает цель при исчезновении");
            player.connected=false;
            Check(DroneCombat.Closest(boss,room,visitors)==null,"Отключившийся игрок в зале");
            player.connected=true;
            // Keep the coordinates fixed and change only the obstruction.
            var bounds=room.BoundsAt(boss.Position);
            RoomLayout Arena(params RoomSurface[] surfaces)
            {
                var layout=new RoomLayout {left=bounds.xMin,right=bounds.xMax,bottom=bounds.yMin,top=bounds.yMax,platforms=surfaces};
                RoomSurfaces.Prepare(layout);
                return layout;
            }
            var wall=Arena(new RoomSurface {x=(boss.x+player.x)*.5f,y=bounds.yMin,width=.8f,height=bounds.height});
            Check(NpcAttackRules.SeesTarget(boss,player,wall,boss.Position,.55f),"Стена приостановила таймер босса");
            bool jumped=false;
            for(int i=0;i<63;i++)
            {
                var target=DroneCombat.Closest(boss,room,visitors);
                bool engaged=target!=null && NpcAttackRules.SeesTarget(boss,target,wall,boss.Position,.55f);
                magic.Step(boss,room,engaged,1f/30,random,out jumped,target);
            }
            Check(jumped && magic.phase==1 && magic.ticks==30 && magic.emitted==3,
                $"Застряла фаза исчезновения, осталось {magic.ticks}, лезвий {magic.emitted}");
            boss.Position=player.Position+Vector2.right*20;
            boss.facing=-1;
            ActorPose.Select(boss,"jump");
            magic.phase=3;
            magic.attack=0;
            Check(CreatureSpells.Shot(boss,player,AlicornCombat.Blood,Arena())!=null &&
                CreatureSpells.Shot(boss,player,AlicornCombat.Blood,wall)==null,"Выстрел при открытом и закрытом направлении");
            player.Position=room.alicornArena.Value+Vector2.right*50;
            Check(DroneCombat.Closest(boss,room,visitors)==null,"Босс видит игрока за пределами зала");
        }

        public static void Run(WorldState source,ActorState original)
        {
            var room=FactoryContentSources.Require(source,original.level).GetComponent<FactoryLevelRoot>().Prepared.Physics;
            GameAssets.Load<Remains.Presentation.ExplosionVisual>("Presentation/BloodBlast").Validate();
            var finale=GameAssets.Load<ExplosionAnimationAsset>("Presentation/BloodBlastAnimation").CreateArtwork();
            Check(finale.frames.Length==30 && finale.framesPerSecond==30 && Anatomy.Movement("bossalicorn").height==2,
                "Параметры финального эффекта МТН");
            for(int i=0;i<finale.frames.Length;i++)
            {
                var frame=finale.frames[i];
                Check(frame.name==(i+1).ToString() && frame.pixelsPerUnit==50 &&
                    frame.rect==new Rect(i%5*742,i/5*648,742,648) &&
                    Vector2.Distance(frame.pivot,new Vector2(370.6f,324.05f))<.01f,"Кадр финального эффекта "+i);
            }
            var boss=StateJson.Copy(original);
            var origin=room.alicornArena.Value;
            var target=new ActorState {id="visitor",actorType="pony",player=true,connected=true,level=boss.level,
                health=100,Position=origin+new Vector2(19.2f,4f)};
            Check(ActorTerrainMotion.IsClear(room,Anatomy.Movement(target),target.Position),"Опора цели "+target.Position);
            CheckHiddenPhase(StateJson.Copy(boss),StateJson.Copy(target),room);
            AlicornBladeChecks.Run(source,original,target,room);
            AlicornGripChecks.Run(source,original,target,room);
            GuardAbilityChecks.Run(source,target,room);
            GuardReliefChecks.Run(source,target);
            for(int i=0;i<7;i++)
            {
                var point=AlicornCombat.Destination(origin,i);
                Check(ActorTerrainMotion.IsClear(room,Anatomy.Movement(boss),point),"Узел "+i+" "+point);
            }
            var random=new System.Random(104);
            int casts=0,teleports=0,blocked=0;
            void Exercise(ActorState actor,params string[] required)
            {
                var seen=new HashSet<string>();
                var mind=(actor.creature??=new NpcCreatureState()).alicorn=new AlicornCombat();
                actor.level=target.level;
                actor.Position=AlicornCombat.Destination(origin,1);
                for(int tick=0;tick<6000;tick++)
                {
                    if(tick==3000)
                    {
                        actor=StateJson.Copy(actor);
                        mind=actor.creature.alicorn;
                    }
                    var spell=mind.Step(actor,room,true,1f/30,random,out var moved);
                    if(moved)teleports++;
                    ActorPose.Select(actor,"jump");
                    actor.facing=target.x<actor.x?-1:1;
                    actor.poseTime+=1f/30;
                    if(spell==null)continue;
                    if(seen.Count==0)
                    {
                        target.Position=origin+new Vector2(19.2f,3.2f);
                        Check(CreatureSpells.Shot(actor,target,spell,room)==null,"Выстрел сквозь пол");
                        target.Position=origin+new Vector2(19.2f,4f);
                    }
                    var shot=CreatureSpells.Shot(actor,target,spell,room);
                    if(shot==null)
                    {
                        Check(!RoomVisibility.Clear(room,CreatureSpells.Pose(actor,spell,0).Root,target.BodyPosition+
                            Vector2.up*ActorTypes.Get(actor.actorType).perception.targetHeight),"Потерян открытый выстрел "+spell);
                        blocked++;
                        continue;
                    }
                    var definition=WeaponCatalog.Get(spell);
                    shot.sourceOwner="owner";
                    RangedShotPreparation.ValidateOwner(shot,actor,"world",definition,new SmoothWeaponRecoilRule());
                    ProjectileLaunch.PrepareOwnerLaunch(shot,definition,.5f,.5f);
                    if(seen.Add(spell))
                    {
                        var copy=StateJson.Copy(shot);
                        RangedShotPreparation.ValidateReceived(copy,"world");
                        ProjectileLaunch.Create(copy,definition);
                    }
                    casts++;
                }
                Check(seen.SetEquals(required),actor.id+" "+string.Join(",",seen));
                if(actor.actorType!="bossalicorn")Check(mind.shield>0,"Щит "+actor.id);
            }
            Exercise(boss,AlicornCombat.Blood,AlicornCombat.Blade,AlicornCombat.BloodPsy);
            Check(teleports>10 && !AlicornCombat.Allows(target,AlicornCombat.Blood),"Телепортации или тип игрока");
            foreach(string type in new[]{"alicorn1","alicorn2","alicorn3"})
            {
                var guard=StateJson.Copy(source.actors.First(a=>a.actorType==type));
                Check(!NpcCreatureBehaviours.AbsoluteSight(guard),"Охрана получила обзор босса "+type);
                guard.creature??=new NpcCreatureState();
                guard.creature.dormantUntil="ward";
                Check(!AlicornCombat.Allows(guard,AlicornCombat.Lightning),"Спящий "+type);
                guard.creature.dormantUntil=null;
                guard.creature.holdingField=true;
                Check(!AlicornCombat.Allows(guard,AlicornCombat.Lightning),"Поле "+type);
                guard.creature.holdingField=false;
                if(type=="alicorn3")Exercise(guard,AlicornCombat.Lightning,AlicornCombat.Psy);
                else Exercise(guard,AlicornCombat.Lightning);
            }
            Debug.Log($"PASS магия аликорнов. Выстрелов {casts}, закрытых направлений {blocked}, телепортаций {teleports}, 7 узлов и загрузка в середине боя.");
        }
    }
}
