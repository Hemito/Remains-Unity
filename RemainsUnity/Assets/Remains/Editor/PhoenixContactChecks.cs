using System;
using Remains.Content;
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

        internal static void BodyHits(WorldState world,ActorState ghoul,PhoenixPose pose,AttackEvent sent,RoomLayout room)
        {
            var pet=world.campaign.phoenix;
            var owner=world.Find(pet.friend);
            var view=new PhoenixTarget().Read(pet,room.id,pose.position);
            bool Hit(ActorState actor,AttackEvent attack)=>pose.Touch(world,actor,attack,room,pose.sequence,2);
            NpcNaturalAttack.ValidateEvent(sent,ghoul);
            float before=pet.health.fraction;
            Check(!Hit(ghoul,sent),"удар гуля обошёл общую защиту после укуса");
            PhoenixCompanion.Advance(pet,owner,PhoenixHealth.ContactDelay);
            Check(!Hit(ghoul,sent) && before==pet.health.fraction,"повтор после защиты");
            var second=StateJson.Copy(sent);
            second.id=Guid.NewGuid().ToString("N");
            Check(Hit(ghoul,second) && Mathf.Abs((before-pet.health.fraction)*50-14*(1+second.naturalAttackVariation))<.001f,
                "урон гуля по позе из сети");
            PhoenixCompanion.Advance(pet,owner,PhoenixHealth.ContactDelay);
            Check(!Hit(ghoul,second),"повтор после попадания");
            foreach(string kind in new[]{"gutsy-roboplasma","gutsy-roboplasma2","gutsy1-roboplasma2",
                "sentinel-robominigun","sentinel-robogatl"})
            {
                var robot=CreatureCatalog.Load().Require(kind).spawn.Create(new TrainingPlacement {id=kind,type=kind,facing=1},room.id);
                robot.owner=ghoul.owner;robot.target=view.id;
                var contact=NpcNaturalAttack.Touch(robot,view,0);
                Check(contact!=null && PhoenixTarget.CanAnswer(robot),"контакт "+kind);
                NpcNaturalAttack.ValidateEvent(contact,robot);
                pet.health.fraction=1;
                robot.attackTarget=view.id;robot.target=owner.id;
                Check(!Hit(robot,contact),"цель только в оружии "+kind);
                robot.target=view.id;
                var gun=StateJson.Copy(contact);gun.id=robot.attackId=Guid.NewGuid().ToString("N");
                Check(!Hit(robot,gun),"номер оружия вместо касания "+kind);
                robot.x=-5;
                Check(!Hit(robot,contact),"несовместимые позиции "+kind);
                robot.x=0;
                Check(!Hit(robot,contact),"повтор отвергнутой позиции "+kind);
                contact=NpcNaturalAttack.Touch(robot,view,0);
                Check(Hit(robot,contact) && Mathf.Abs((1-pet.health.fraction)*50-NpcNaturalAttack.Definition(kind).damage)<.001f,
                    "ровный урон без повторного броска "+kind);
                PhoenixCompanion.Advance(pet,owner,PhoenixHealth.ContactDelay);
                view.x=5;
                Check(NpcNaturalAttack.Touch(robot,view,0)==null,"касание издалека "+kind);
                view.Position=pose.position;
            }
            Check(!PhoenixTarget.CanAnswer(new ActorState {actorType="slime",health=10}),"слизь выбрала спутника");
            Debug.Log("PhoenixBodyHits PASS — гуль, пять роботов, смена цели, урон, дальность, повторы и защита.");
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
            var hub=RoomLayout.Load("hub");
            Check(hub.LevelId=="hub" && !pose.Touch(world,source,sent,hub,pose.sequence,1),"чужая планировка");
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
