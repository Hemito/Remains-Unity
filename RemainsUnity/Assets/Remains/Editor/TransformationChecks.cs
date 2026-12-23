using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Presentation;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class TransformationChecks
    {
        private static void Check(bool success,string context)
        {
            if(!success)throw new InvalidOperationException("Зелье превращения. "+context);
        }

        public static ActorState CheckDose()
        {
            var world=new WorldState();
            var actor=new ActorState {id="rat-test",player=true,connected=true,health=100,
                level="art",progression=new CharacterProgression()};
            world.actors.Add(actor);
            var item=InventoryStacks.Add(actor,ExportedContentCatalog.Load().CreateFormalItem(RatForm.Item,0,1));
            bool Drink(string id)=>ProgressionItemUse.TryCommit(world,actor,item,"skill-book:"+id,new System.Random(1));
            Check(Drink("first") && !Drink("first") && !Drink("second"),"Повторный приём");
            Check(RatForm.Dose(actor)?.seconds==30 && actor.radiation==5 &&
                InventoryJournal.Count(actor,RatForm.Item)==1,"Длительность, радиация и остаток зелья");
            Check(Stimulants.AttackBlocked(actor) && Stimulants.Scale(actor.progression,"allVulnerMult")==6 &&
                Stimulants.Scale(actor.progression,"activateTrap")==0,"Атака, уязвимость и ловушки");
            var copy=StateJson.Copy(actor);
            copy.progression.stimulants.Validate();
            Check(Anatomy.Movement(copy)==RatForm.Hull && copy.actorType=="pony","Форма после загрузки");
            return copy;
        }

        public static void CheckPartner(CampaignState progress,ActorState reader)
        {
            var world=new WorldState {worldId="campaign-partners"};
            var member=new ActorState {id="partner",connected=true,player=true,health=100,level="art"};
            CampaignStorm.EnterFort(world,member);
            Check(member.inventory.Count==0,"Выдача без кампании");
            world.campaign=StateJson.Copy(progress);
            var first=reader.Copy();
            first.level="art";
            CampaignStorm.EnterFort(world,first);
            Check(InventoryJournal.Count(first,RatForm.Item)==1,"Повторная выдача участнику разговора");
            world.actors.Add(first);
            world.actors.Add(member);
            var sender=new WorldTickComposer();
            var receiver=new WorldTickReceiver();
            Check(sender.Next(world,_=>true)==null,"Начальное состояние группы");
            receiver.Reset(StateJson.Copy(world),sender.Seq);
            var live=StateJson.Copy(world);
            CampaignStorm.EnterFort(world,member);
            Check(InventoryJournal.Count(member,RatForm.Item)==1,"Напарник без зелья");
            world.revision++;
            var tick=sender.Next(world,part=>WorldChanges.IsMarked(world,part));
            Check(tick!=null && tick.skeleton!=null,"Потерян список получателей");
            var result=WorldTickReceiver.Result.Pending;
            var bytes=WorldTickSender.Encode(tick);
            void Send()=>WorldTickSender.Send(bytes,tick,256,message=>result=receiver.Receive(message,out _));
            Send();
            Check(result==WorldTickReceiver.Result.Applied,"Пакет выдачи напарнику");
            WorldTickApplier.Apply(live,receiver.LastParsed,ValidatedStateCopy.Copy);
            Send();
            Check(result==WorldTickReceiver.Result.Ignored && StateJson.ToJson(live)==StateJson.ToJson(world),
                "Повтор пакета или расхождение инвентаря");
            var saved=receiver.Texts.Composition(WorldTickLists.Template(receiver.Canonical));
            Check(saved.Json==StateJson.ToJson(world),"Копия для продолжения кампании");
            world=StateJson.FromJson<WorldState>(saved.Json);
            member=world.Find(member.id);
            first=world.Find(first.id);
            world.campaign.Validate();
            member.inventory.Clear();
            CampaignStorm.EnterFort(world,member);
            Check(member.inventory.Count==0,"Повторная выдача после передачи предмета и загрузки");
            world.campaign.fortPotionRecipients=null;
            CampaignStorm.EnterFort(world,first);
            Check(InventoryJournal.Count(first,RatForm.Item)==1,"Зелье в старом сохранении");
        }

        public static void CheckFort(RoomLayout room)
        {
            var actor=CheckDose();
            actor.Position=new Vector2(50.8f,45.2f);
            Check(room.id==actor.level && ActorTerrainMotion.IsClear(room,RatForm.Hull,actor.Position)
                && !RatForm.TryReturn(actor,room),"Лаз в первой стене форта "+room.id+" "+actor.Position);
            var motion=new MovementController(room);
            motion.PositionRecovered+=a=>throw new InvalidOperationException("Выталкивание из лаза форта "+a.Position);
            for(int i=0;i<60 && actor.x<51.55f;i++)motion.Step(actor,Vector2.right,false,1f/60);
            Check(actor.x>=51.5f && actor.y<45.3f,"Вход в лаз "+actor.Position);
            // The passage turns up by two cells between the two low ceilings.
            float high=actor.y;
            for(int i=0;i<120 && actor.x<53.35f;i++)
            {
                motion.Step(actor,Vector2.right,i==0,1f/60,jumpHeld:true);
                high=Mathf.Max(high,actor.y);
            }
            Check(actor.x>=53.3f && RatForm.TryReturn(actor,room),"Выход из лаза "+actor.Position+", вершина "+high);
            Debug.Log("TransformationChecks Fort PASS "+actor.Position);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();
            var actor=CheckDose();
            var command=new PlayerCommand {fire=true,strike=true,interact=true,telekinesis=true,weaponShortcut="1",
                grenade=true,jump=true,movement=Vector2.right};
            command.RestrictToSmallForm();
            Check(!command.fire && command.strike && !command.interact && !command.telekinesis &&
                command.weaponShortcut==null && !command.grenade && command.jump && command.movement==Vector2.right,
                "Ограничения управления");
            var visual=ActorVisualFactory.Create(actor);
            try
            {
                visual.Bind(actor);
                Check(visual is AtlasActorVisual && visual.GetComponentInChildren<SpriteRenderer>(true)!=null,
                    "Отображение превращения");
                var lights=new HornLightSources();
                var visuals=new Dictionary<string,ActorVisual>{{actor.id,visual}};
                var output=new List<WorldLightEmission>();
                actor.Position=new Vector2(50.8f,45.2f);
                lights.Append(visuals,output);
                Check(output.Count==1 && output[0].Position==actor.Position+Vector2.up*(RatForm.Hull.height*.5f)
                    && output[0].Gain>0 && output[0].Reach==HornLightSources.Reach,"Свет в пределах лаза");
                output.Clear();
                lights.Append(visuals,output,new Rect(0,0,1,1));
                Check(output.Count==0,"Источник за кадром");
                actor.down=true;
                lights.Append(visuals,output);
                Check(output.Count==0,"Свет после поражения");
                actor.down=false;
            }
            finally {UnityEngine.Object.DestroyImmediate(visual.gameObject);}
            var room=new RoomLayout {id="art",bottom=0,top=6,left=0,right=15,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface{x=0,y=0,width=15,height=1},new RoomSurface{x=0,y=1.4f,width=5,height=3}}};
            actor.Position=new Vector2(1,1);
            Check(!RatForm.TryReturn(actor,room),"Досрочная отмена под потолком");
            actor.progression.stimulants.Advance(30,actor);
            Check(!RatForm.TryReturn(actor,room) && RatForm.Dose(actor)?.seconds==29d/30,"Таймер под потолком");
            actor=StateJson.Copy(actor);
            var motion=new MovementController(room);
            motion.PositionRecovered+=a=>throw new InvalidOperationException("Выталкивание из прохода "+a.Position);
            for(int i=0;i<240 && actor.x<6;i++)motion.Step(actor,Vector2.right,false,1f/60);
            Check(actor.x>=6 && RatForm.TryReturn(actor,room) && !RatForm.Active(actor) &&
                !Stimulants.AttackBlocked(actor) && Anatomy.Movement(actor).height>1 &&
                !RatForm.TryReturn(actor,room),"Выход из прохода "+actor.Position);
            Debug.Log("TransformationChecks PASS");
        }
    }
}
