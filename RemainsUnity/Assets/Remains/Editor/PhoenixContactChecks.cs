using System;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PhoenixContactChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Контакт жар-феникса: "+detail);
        }

        internal static void Run(WorldState world,ActorState source,PhoenixPose pose,AttackEvent sent,RoomLayout room)
        {
            NpcNaturalAttack.ValidateEvent(sent,source);
            var pet=world.campaign.phoenix;
            var owner=world.Find(pet.friend);
            float initial=pet.health.fraction;
            Check(NpcNaturalAttack.Contacts(world,sent,room).Count==0 && world.actors.Count==2,"появился второй персонаж");
            bool Hit()=>pose.Touch(world,source,sent,room,pose.sequence,1);
            var view=new PhoenixTarget().Read(pet,room.id,pose.position);
            Check(Anatomy.Movement(view).height==PhoenixFlight.Size,"размер цели");
            var policy=new NpcPerception(Remains.Content.ActorTypes.Get(source.actorType).perception);
            Check(!policy.CanSee(source,view,(_,_)=>true) && !policy.TrackPhoenix(source,view,(_,_)=>false,null,1),
                "случайная цель или видимость сквозь стену");
            Check(!pose.Touch(world,source,sent,room,pose.sequence-1,1),"другая поза");
            pet.recalled=true;Check(!Hit(),"отзыв");pet.recalled=false;
            pet.whistleRevision+=2;Check(!Hit(),"повторный вызов");pet.whistleRevision-=2;
            pet.health.deaths++;Check(!Hit(),"другая жизнь");pet.health.deaths--;
            source.orders=NpcOrders.PlayerFaction;Check(!Hit(),"союзник");source.orders=0;
            string target=sent.naturalAttackTarget;
            sent.naturalAttackTarget=owner.id;Check(!Hit(),"укус направлен на хозяина");sent.naturalAttackTarget=target;
            Check(pet.health.fraction==initial && Hit(),"первый укус");
            float damage=(initial-pet.health.fraction)*50;
            Check(damage>=3.199f && damage<=4.801f && Mathf.Abs(damage-4*(1+sent.naturalAttackVariation))<.001f,
                "разброс урона радтаракана");
            var hp=pet.health=StateJson.Copy(pet.health);
            hp.Validate(pet);
            Check(hp.contactRemaining>0,"защита после загрузки");
            void Next() {source.attackId=sent.id=Guid.NewGuid().ToString("N");sent.naturalAttackVariation=0;}
            string first=sent.id;
            Next();
            PhoenixCompanion.Advance(pet,owner,19d/30);
            Check(!Hit(),"два укуса за 19 кадров");
            PhoenixCompanion.Advance(pet,owner,1.01d/30);
            Check(!Hit(),"повтор отклонённого укуса");
            source.attackId=sent.id=first;
            Check(!Hit(),"повтор попадания");
            Next();
            FireRules.IgniteActor(source,0,2,1);
            Check(!Hit(),"горит нападающий");
            source.burnLevel=null;
            Next();
            var far=pose;far.position+=Vector2.right*.2f;
            Check(!far.Touch(world,source,sent,room,far.sequence,1) && !Hit(),"повтор промаха");
            Next();
            var wall=new RoomLayout {id=room.id,platforms=new[]{
                new RoomSurface {x=sent.Origin.x+.01f,y=sent.Origin.y-1,width=.05f,height=2}}};
            Check(!pose.Touch(world,source,sent,wall,pose.sequence,1),"сквозь стену");
            Next();
            Check(Hit() && Mathf.Abs((initial-hp.fraction)*50-damage-4*(1+sent.naturalAttackVariation))<.001f,"второй укус после 20 кадров");
            Debug.Log("PhoenixContact PASS: ответ на огонь, выбор цели, поза, стена, отзыв, смена жизни, защита и повторы.");
        }
    }
}
