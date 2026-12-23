using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // UnitBossNecr.castCurse, MagSymbol.step, Obj.getRasst2. Positions are fixed at cast time.
    [Serializable]
    public sealed class MinistryGlyphs
    {
        public const int Frames=30;
        static readonly string[] Spells={"stupor","weak","pinkcloud","relat","fetter","sacrifice","sacrifice","antil","antil"};
        [Serializable]
        public sealed class Mark
        {
            public string id,spell;
            public float x,y;
            public double start;
            public bool resolved;
        }
        public List<Mark> marks=new();
        public int processed;
        public void Validate()
        {
            if(processed<=0 || marks==null) throw new System.IO.InvalidDataException("Отсутствуют знаки Мчави.");
            var ids=new HashSet<string>();
            foreach(var m in marks)
                if(m==null || string.IsNullOrEmpty(m.id) || !ids.Add(m.id) || !double.IsFinite(m.start) || m.start<0 ||
                    !float.IsFinite(m.x) || !float.IsFinite(m.y) || Array.IndexOf(Spells,m.spell)<0)
                    throw new System.IO.InvalidDataException($"Повреждён знак Мчави {m?.id}, эффект {m?.spell}.");
        }

        internal static bool Casting(WorldState world,MinistryFight fight)=>
            world.Find(fight.Boss) is {down:false,health:>0} boss &&
            boss.creature?.necromancer?.curseCount>(fight.Glyphs(world)?.processed??0) &&
            NecromancerCombat.Active(world.campaign,boss);

        static bool Eligible(ActorState player,string level)=>player is {player:true,connected:true,down:false,health:>0} && player.level==level;

        internal static bool Step(WorldState world,MinistryFight fight,IReadOnlyList<ActorState> players,RoomLayout room,double now)
        {
            var state=fight.Glyphs(world);
            bool changed=false;
            if(room!=null && Casting(world,fight))
            {
                var boss=world.Find(fight.Boss);
                var bounds=room.BoundsAt(boss.Position);
                ActorState target=null;
                for(int i=0;i<players.Count;i++)
                {
                    var player=players[i];
                    if(!Eligible(player,fight.Level) || !bounds.Contains(player.Position)) continue;
                    target??=player;
                    if(player.id==boss.target){target=player;break;}
                }
                state=fight.Glyphs(world)??=new MinistryGlyphs();
                state.processed=boss.creature.necromancer.curseCount;
                if(target!=null)
                {
                    var random=new System.Random(unchecked(world.seed*397+state.processed));
                    int count=boss.creature.secondPhase && random.NextDouble()<.25?5:random.NextDouble()<.25?3:1;
                    state.Cast(target,bounds,now,boss.creature.secondPhase,count,random);
                }
                changed=true;
            }
            if(state==null) return false;
            for(int i=0;i<state.marks.Count;)
            {
                var m=state.marks[i];
                if(!m.resolved && now>=m.start+18d/30)
                {
                    m.resolved=changed=true;
                    for(int j=0;j<players.Count;j++)
                    {
                        var actor=players[j];
                        if(!Eligible(actor,fight.Level)) continue;
                        var point=actor.Position+Vector2.up*(Anatomy.Movement(actor).height*.75f);
                        if((point-new Vector2(m.x,m.y)).sqrMagnitude>=4) continue;
                        CurseEffects.Apply(actor,m.spell);
                        actor.revision++;
                        WorldChanges.Mark(world,actor);
                    }
                }
                if(now<m.start+Frames/30d){i++;continue;}
                state.marks.RemoveAt(i);
                changed=true;
            }
            return changed;
        }

        internal void Cast(ActorState target,Rect bounds,double now,bool second,int count,System.Random random)
        {
            var center=target.Position+target.Velocity*.5f+Vector2.up*(Anatomy.Movement(target).height*.5f);
            int sign=Mathf.FloorToInt(target.x*50)%2==0?1:-1;
            for(int i=0;i<count;i++)
            {
                int delay=i*(count==5?4:10);
                var point=center;
                if(count==5)point.x+=(delay-8)*.4f*sign;
                else
                {
                    point.x+=(float)random.NextDouble()-.5f;
                    point.y+=((float)random.NextDouble()-.5f)*.6f;
                    if(count==3)
                    {
                        point.x+=(float)random.NextDouble()*4-2;
                        point.y+=(float)random.NextDouble()*2-1;
                    }
                }
                marks.Add(new Mark {id=$"{target.level}:mchavi:{processed}:{i}",start=now+delay/30d,
                    x=Mathf.Clamp(point.x,bounds.xMin+2,bounds.xMax-2),
                    y=Mathf.Clamp(point.y,bounds.yMin+2,bounds.yMax-2),
                    spell=Spells[random.Next(second?9:5)]});
            }
        }
    }
}
