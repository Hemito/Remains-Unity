using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // UnitBossAlicorn.emit. Вызов принимает хост, движение и касания ведёт владелец NPC.
    [Serializable]
    public sealed class AlicornBlades
    {
        public int processed;
        public bool ring;
        public void Validate()
        {
            if(processed<0)throw new System.IO.InvalidDataException("Отрицательное число лезвий Супер-Аликорна.");
        }
        internal static bool Due(WorldState world,AlicornFight fight)
        {
            if(world.campaign==null || world.Find(fight.Boss) is not {health:>0,down:false} boss)return false;
            var state=fight.Blades(world);
            return boss.creature?.secondPhase==true && state?.ring!=true ||
                boss.creature?.alicorn?.emitted>(state?.processed??0);
        }

        internal static bool Step(WorldState world,AlicornFight fight,IReadOnlyList<ActorState> players,RoomLayout room,double now,System.Random random)
        {
            var boss=world.Find(fight.Boss);
            if(!Due(world,fight) || !CampaignProgress.AlicornActive(world.campaign,boss,room))return false;
            if(room.alicornArena is not {} origin)throw new InvalidOperationException("Нет арены для лезвий "+boss.id);
            var victim=DroneCombat.Closest(boss,room,players);
            if(victim==null)return false;
            var state=fight.Blades(world)??=new AlicornBlades();
            var spawn=CreatureCatalog.Load().Require(ScytheFlight.Type).spawn;
            if(!state.ring && boss.creature.secondPhase)
            {
                for(int i=0;i<ScytheFlight.Count;i++)Add(i,"ring:"+i);
                state.ring=true;
            }
            int due=boss.creature.alicorn?.emitted??0;
            if(due-state.processed>4)
                throw new InvalidOperationException($"Некорректная серия лезвий {boss.id}, обработано {state.processed}, поступило {due}.");
            while(state.processed<due)
            {
                // Максимальный перелёт поперёк комнаты короче четырёх секунд.
                // Четыре независимых слота переиспользуются в следующей серии.
                Add(-1,"shot:"+(state.processed%4));
                state.processed++;
            }
            return true;

            void Add(int orbit,string key)
            {
                var point=origin+new Vector2(3.2f+32*(float)random.NextDouble(),18-10*(float)random.NextDouble());
                var direction=(victim.Position-point).normalized;
                if(direction==Vector2.zero)
                {
                    Debug.LogWarning($"Лезвие {key} совпало с целью {victim.id} в {fight.Level}, выпуск вниз.");
                    direction=Vector2.down;
                }
                var entry=new ScytheFlight {orbit=orbit,victim=victim.id,bossLevel=boss.factoryEnemy?.enemyLevel??0,
                    start=now,x=point.x,y=point.y,dx=direction.x,dy=direction.y};
                var id=fight.Boss.Substring(fight.Level.Length+1)+":scythe:"+key;
                var blade=spawn.Create(new TrainingPlacement {id=id,type=ScytheFlight.Type,x=point.x,y=point.y,facing=1},fight.Level);
                blade.creature=new NpcCreatureState {scythe=entry};
                if(orbit>=0)blade.health*=8;
                entry.Move(blade,boss,room.BoundsAt(boss.Position),now,out _);
                int slot=world.ActorIndex(blade.id);
                if(slot<0)
                {
                    if(!NpcContentInstaller.Apply(world,new NpcLayout {patch=blade.id,level=fight.Level,actors=new[]{blade},loot=Array.Empty<NpcLootBinding>()}))
                        throw new InvalidOperationException("Отсутствует установленное лезвие "+blade.id);
                    blade=world.Find(blade.id);
                }
                else
                {
                    var previous=world.actors[slot];
                    if(previous.actorType!=ScytheFlight.Type || orbit>=0)
                        throw new InvalidOperationException("Повторное использование чужого слота "+blade.id);
                    blade.generation=previous.generation+1;
                    blade.lifecycleSequence=previous.lifecycleSequence+1;
                    blade.revision=previous.revision+1;
                    world.actors[slot]=blade;
                }
                WorldChanges.Mark(world,blade);
            }
        }
    }
}
