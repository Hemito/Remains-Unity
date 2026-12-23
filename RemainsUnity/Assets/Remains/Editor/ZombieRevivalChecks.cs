using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ZombieRevivalChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Подъём гуля. "+detail);
        }

        public static void Run(ActorState original)
        {
            var damage=new DamageReceiver(new PrototypeDamageRule());
            var actor=StateJson.Copy(original);
            var max=actor.health;
            Check(max>0 && ZombieRevival.Eligible(actor) && AudioClipSource.Load(ZombieRevival.Sound).length>3,"профиль и звук");
            var trial=new TrialProgress {id="counter",remaining={{actor.id,"unit"},{"other","unit"}}};
            var world=new WorldState {trials=new(){{actor.level,trial}}};
            actor.creature=new NpcCreatureState();
            Check(damage.ApplyContact(actor,"knock",DamageTypes.Internal,max) && actor.health==0 &&
                ZombieRevival.Pending(actor) && !TrialProgress.RecordDefeat(world,actor,0) &&
                InventorySource.FromBody(actor)==null && Mathf.Approximately(actor.creature.revival.integrity,2*max),
                "первое падение "+actor.id);
            Check(ZombieRevival.Step(actor,5),"до сохранения");
            actor=StateJson.Copy(actor);
            Check(ZombieRevival.Step(actor,125f/30) && Mathf.Abs((float)actor.creature.revival.ticks-25)<.001f,"предупреждение");
            Check(ZombieRevival.Step(actor,6f/30) && ZombieRevival.Rising(actor),"первый кадр подъёма");
            float pose=actor.poseTime;
            ActorPose.Advance(actor,1f/30);
            Check(actor.poseTime<pose && pose>0,"обратное воспроизведение");
            ZombieRevival.Step(actor,17f/30);
            Check(actor.down && ZombieRevival.Step(actor,1f/30) && !actor.down && Mathf.Approximately(actor.health,max) &&
                !damage.ApplyContact(actor,"knock",DamageTypes.Internal,max),"повторный подъём и старое попадание");
            Check(damage.ApplyContact(actor,"second",DamageTypes.Internal,max*1.5f) && ZombieRevival.Pending(actor) &&
                Mathf.Approximately(actor.creature.revival.integrity,max*1.5f),"излишек урона");
            var aim=new AttackEvent {id="finish-shot",attacker="shooter",sourcePlayer=true,level=actor.level,weapon="pistol",
                originX=actor.x-2,originY=actor.y+.3f,endX=actor.x+2,endY=actor.y+.3f,radius=.4f};
            ActorPose.Advance(actor,2);
            Check(AttackContacts.Capture(new[]{actor},aim,true,true).Count==1 && damage.Apply(actor,aim,true) &&
                !damage.Apply(actor,aim,true) && actor.creature.revival.integrity<max*1.5f,"выстрел по телу");
            Check(damage.ApplyContact(actor,"finish",DamageTypes.Internal,2*max) && !ZombieRevival.Pending(actor) &&
                !ZombieRevival.Step(actor,20) && InventorySource.FromBody(actor)!=null &&
                TrialProgress.RecordDefeat(world,actor,0) && !TrialProgress.RecordDefeat(world,actor,0),"окончательная гибель");
            foreach(string channel in new[]{DamageTypes.Plasma,DamageTypes.Acid,DamageTypes.Cryo,DamageTypes.Astral})
            {
                actor=StateJson.Copy(original);
                Check(damage.ApplyContact(actor,channel,channel,channel==DamageTypes.Acid?max*4.1f:max*1.1f) &&
                    TrialProgress.IsDefeatedEnemy(actor) && !ZombieRevival.Pending(actor),"уничтожение "+channel);
            }
            actor=StateJson.Copy(original);
            actor.id=actor.level+":0,0:wave:1:0";
            Check(!ZombieRevival.Eligible(actor),"волна испытания");
            actor.id=CampaignProgress.Mchavi+":reinforcement:1";
            Check(!ZombieRevival.Eligible(actor),"призыв");
            Debug.Log($"ZombieRevival PASS {original.actorType}, HP {max}, 299 тактов, добивание, четыре вида разрушения.");
        }
    }
}
