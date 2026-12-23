using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class MinistryGlyphChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Знаки Мчави. "+detail);
        }

        public static void Run(WorldState source,RoomLayout room)
        {
            var prefab=GameAssets.Load<MinistryGlyphView>(MinistryGlyphView.Asset);
            Check(prefab,"префаб");
            prefab.Validate();
            Check(prefab.frames.All(f=>f.pixelsPerUnit==100 &&
                Vector2.Distance(f.pivot,new Vector2(244.9f,243.5f))<.1f),"опорная точка кадров");
            var view=UnityEngine.Object.Instantiate(prefab);
            try
            {
                view.Draw(-.01);Check(!view.image.enabled,"до сигнала");
                view.Draw(.601);Check(view.image.enabled && view.image.sprite==prefab.frames[18],"момент удара");
                view.Draw(1);Check(!view.image.enabled,"после исчезновения");
            }
            finally {UnityEngine.Object.DestroyImmediate(view.gameObject);}

            var world=StateJson.Copy(source);
            var fight=MinistryFight.At(room.id);
            var boss=world.Find(fight.Boss);
            var bounds=room.BoundsAt(boss.Position);
            var actor=new ActorState {id="runner",player=true,connected=true,level=boss.level,
                Position=bounds.center,Velocity=Vector2.right*2};
            var partner=StateJson.Copy(actor);
            partner.id="partner";
            var outsider=StateJson.Copy(actor);
            outsider.id="other";
            outsider.level=fight==MinistryFight.Story?MinistryFight.Arena:CampaignProgress.MinistryHall;
            var players=new[]{outsider,actor,partner};
            var random=new System.Random(104);
            var mind=(boss.creature??=new NpcCreatureState()).necromancer=new NecromancerCombat();
            mind.Hurt(120);
            Check(mind.curseDelay==147,"ускорение от урона");
            mind.Step(boss,actor,147f/30,random,out _,out _);
            Check(mind.curseCount==0,"ранний вызов");
            mind.Step(boss,actor,1f/30,random,out _,out _);
            Check(mind.curseCount==1 && MinistryGlyphs.Step(world,fight,players,room,10),"первый вызов "+bounds);
            Check(!MinistryGlyphs.Step(world,fight,players,room,10),"повторный вызов");
            var state=fight.Glyphs(world);
            state.Validate();
            Check(state.marks.Count is 1 or 3 && state.marks.All(m=>m.spell!="antil" && m.spell!="sacrifice"),"первая фаза");
            state.marks.Clear();
            state.Cast(actor,bounds,12,true,5,random);
            Check(state.marks.Count==5 && Math.Abs(state.marks[2].x-actor.x-1)<.01f &&
                Math.Abs(state.marks[4].start-12-16d/30)<.001,"пять знаков и упреждение "+bounds);
            state.marks.Clear();
            state.Cast(actor,bounds,15,false,3,random);
            Check(state.marks.Count==3 && Math.Abs(state.marks[2].start-15-20d/30)<.001,"три знака");
            state.marks.Clear();
            state.Cast(actor,bounds,20,false,1,random);
            var mark=state.marks.Single();
            mark.spell="pinkcloud";
            partner.Position=new Vector2(mark.x,mark.y-Anatomy.Movement(partner).height*.75f);
            outsider.Position=partner.Position;
            actor.Position=partner.Position+Vector2.right*2;
            Check(!MinistryGlyphs.Step(world,fight,players,null,20.59),"раннее попадание");
            world=StateJson.Copy(world);
            Check(MinistryGlyphs.Step(world,fight,players,null,20.61) && actor.curseDamage==null && outsider.curseDamage==null &&
                partner.curseDamage?.Count==1,"попадание и уход из радиуса");
            world=StateJson.Copy(world);
            Check(!MinistryGlyphs.Step(world,fight,players,null,20.8) && partner.curseDamage.Count==1,"повтор после загрузки");
            Check(MinistryGlyphs.Step(world,fight,players,null,21) && fight.Glyphs(world).marks.Count==0,"снятие знака");
            Debug.Log($"MinistryGlyphs PASS {room.id}, 1/3/5 знаков, 30 кадров, уход, загрузка, игрок за пределами уровня.");
        }
    }
}
