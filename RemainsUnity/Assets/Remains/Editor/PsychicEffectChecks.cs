using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PsychicEffectChecks
    {
        static void Check(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException("Пси-эффекты. "+reason);
        }

        public static void Run(WorldState source,string level,RoomLayout room)
        {
            var world=StateJson.Copy(source);
            var button=world.mechanismButtons.Single(b=>b.level==level && b.trial?.disorientSeconds>0);
            var door=world.FindDoor(button.doors.Single());
            var actor=new ActorState {id="visitor",owner="visitor",health=100,player=true,connected=true,
                actorType="pony",anatomy="pony",level=level,x=button.x,y=button.y};
            world.actors.Add(actor);
            var ops=new MechanismOperations(world);
            var command="mechanism:"+Guid.NewGuid().ToString("N");
            var reach=MechanismCatalogAsset.Load().Button(button.definition).CreateDefinition().interactionRadius;
            Check(!door.open && ops.TryToggleDoors(actor,button,reach,button.revision,command,3).Changed && door.open,"Кнопка "+button.id);
            var state=actor.progression.stimulants;
            state.Validate();
            Check(state.effects.Single().seconds==30 && door.closeAt==33,"Время "+door.closeAt);
            state.Advance(10,actor);
            Check(!ops.TryToggleDoors(actor,button,reach,button.revision,command,13).Changed && state.effects.Single().seconds==20,
                "Повтор операции изменил таймер");
            actor=StateJson.Copy(actor);
            actor.progression.stimulants.Validate();
            var controls=new PsychicCommands(new System.Random(104));
            var input=new PlayerCommand {movement=Vector2.one};
            controls.Step(actor,room,ref input,1f/30,true);
            Check(input.movement==new Vector2(-1,1),"Горизонтальная инверсия после загрузки");
            actor.progression.stimulants.Advance(20,actor);
            controls.Step(actor,room,ref input,1f/30,true);
            Check(input.movement.x==-1 && actor.progression.stimulants.effects.Count==0,"Завершение инверсии");
            var prior=StateJson.Copy(actor);
            var damage=new DamageReceiver(new PrototypeDamageRule(),protection:new TypeHitProtectionRule(a=>DamageTargetContact.InRoom(a,room)));
            var attack=new AttackEvent {id="psi-1",weapon=AlicornCombat.Psy,attacker="guard",level=level};
            Check(!damage.Apply(actor,attack,false) && actor.psyHit==null,"Промах");
            Check(damage.Apply(actor,attack,true) && !damage.Apply(actor,attack,true),"Контакт и повтор");
            var local=actor.progression.stimulants.effects.Single();
            var remote=StateJson.Copy(actor);
            remote.progression=prior.progression;
            PsychicEffects.Accept(prior,remote);
            var status=remote.progression.stimulants.effects.Single();
            Check(status.id==local.id && status.seconds==local.seconds,"Сверка с хозяином");
            remote.progression.stimulants.Advance(1,remote);
            PsychicEffects.Accept(remote,StateJson.Copy(remote));
            Check(status.seconds==local.seconds-1,"Сброс эффекта при сетевом повторе");
            actor.progression=new CharacterProgression();
            actor.facing=1;
            PsychicEffects.Apply(actor,"horror");
            input=default;
            controls.Step(actor,room,ref input,1f/30,true);
            Check(input.movement.x==1 && input.sprint && Stimulants.Add(actor.progression,"mazilAdd")==25,"Ужас");
            actor.progression.stimulants.Advance(15,actor);
            PsychicEffects.Apply(actor,"vote");
            int shots=0;
            for(int i=0;i<240;i++)
            {
                input=new PlayerCommand {reload=true,strike=true};
                controls.Step(actor,room,ref input,1f/30,true);
                Check(!input.reload && !input.strike && input.hasAim,"Потеря управления");
                if(input.fire)shots++;
            }
            Check(shots>0 && shots<240,"Серии голосов");
            actor.progression.stimulants.Advance(8,actor);
            Check(actor.progression.stimulants.effects.Count==0,"Эффект после истечения");
            Debug.Log($"PASS пси-эффекты, zaput, синхронизация, инверсия 30 с и {shots} тактов принудительного огня.");
        }
    }
}
