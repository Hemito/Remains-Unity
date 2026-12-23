using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ZombieHoverChecks
    {
        public static void Run(WorldState source,string player,string caster,RoomLayout room,string[] owners)
        {
            PonyAppearance.Prepare();
            var settings=MovementSettings.Load();
            var world=StateJson.Copy(source);
            var body=world.Find(player);
            var ghoul=world.Find(caster);
            void Check(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException($"Левитация против {ghoul.actorType}: {detail}, мана {body.mana}, позиция {body.Position}.");
            }
            void Reset(int rank)
            {
                world=StateJson.Copy(source);
                body=world.Find(player);
                ghoul=world.Find(caster);
                body.Position=new Vector2(1,1);
                body.Velocity=Vector2.zero;
                body.progression=new CharacterProgression();
                if(rank>0)body.progression.perks["selflevit"]=rank;
                body.appearance=new CharacterAppearance {version=1,magic=0x286CFF};
                body.mana=100;
            }
            bool Step(bool pressed,Vector2 input,int hz=30)=>
                ActorHoldMotion.StepPlayerPull(body,ghoul,room,settings,input,pressed,1f/hz);
            foreach(int hz in new[]{30,60,144})
            foreach(int rank in new[]{1,2})
            foreach(int direction in new[]{0,1})
            {
                Reset(rank);
                int epoch=body.holdEpoch;
                string token=body.hold.token;
                float initial=ManaHealth.Current(body.progression);
                for(int i=0;i<hz/2;i++)
                {
                    if(i==hz/3)
                    {
                        world=StateJson.Copy(world);
                        body=world.Find(player);ghoul=world.Find(caster);
                        Check(body.hold.resisting,"загрузка во время зависания");
                    }
                    Check(Step(true,Vector2.up*direction,hz)==(i==0),"повтор команды сопротивления");
                    Check(!ActorHoldRules.Reconcile(world,owners,1f/hz) && body.holdEpoch==epoch &&
                        body.hold.token==token && body.hold.resisting && body.spendingMovementMana,"захват потерян");
                }
                float spent=(rank==1?15:3)*(direction==1?5:1)*.5f;
                Check(Math.Abs(body.mana-(100-spent))<.002f &&
                    Math.Abs(ManaHealth.Current(body.progression)-(initial-spent*.2f))<.002f &&
                    Math.Abs(body.magicExertion-spent*.2f)<.002,"расход "+hz+"/"+rank+"/"+direction);
                Check(Mathf.Abs(body.x-1)<.001f && Mathf.Abs(body.y-1-1.5f*direction)<.001f,"влияние тяги во время левитации");
                var colors=new HeldPropColorSource();
                colors.Rebuild(world);
                Check(colors.TryResolve(body,out var own,out var reasonColor) && own==PonyAppearance.FromRgb(0x286CFF),"цвет своей магии "+own+" "+reasonColor);
                float mana=body.mana;
                Check(Step(false,Vector2.zero,hz) && body.x<1 && !body.hold.resisting &&
                    !body.spendingMovementMana && body.mana==mana && body.holdEpoch==epoch,"возврат тяги без нового захвата");
                Check(colors.TryResolve(body,out var enemy,out _) && enemy==new Color(1,0,.6f),"цвет магии гуля");
                Check(Step(true,Vector2.zero,hz) && body.hold.token==token,"повторное сопротивление");
                ghoul.creature.mode=null;
                Check(ActorHoldRules.Reconcile(world,owners) && body.hold==null && body.holdEpoch==epoch+1,"окончание атаки при левитации");
            }
            // Independent replay of 15 original horizontal impulses, including
            // braking after the victim was moving away from the caster.
            foreach(int hz in new[]{30,60,144})
            {
                Reset(1);
                body.Position=new Vector2(1,0);
                body.vx=2;
                float speed=body.vx,position=body.x;
                for(int i=0;i<15;i++)
                {
                    speed=speed*.8f-1.2f;
                    position+=speed/30;
                }
                for(int i=0;i<hz/2;i++)Step(false,Vector2.zero,hz);
                Check(Math.Abs(body.x-position)<.001f && Math.Abs(body.vx-speed)<.001f,
                    $"торможение при {hz} Гц, ожидается {position} со скоростью {speed}, получено {body.vx}");
            }
            foreach(string reason in new[]{"untrained","mana","room","trauma","water","stun"})
            {
                Reset(reason=="untrained"?0:1);
                if(reason=="mana")body.mana=.01f;
                if(reason=="trauma")body.progression.perks["trauma_mana"]=4;
                if(reason=="stun")body.stunRemaining=1;
                float mana=body.mana;
                var area=StateJson.Copy(room);
                RoomSurfaces.Prepare(area);
                if(reason=="room")area.levitationDisabled=true;
                if(reason=="water")area.water=RoomWater.Create(new[]{"~~~~","~~~~","~~~~","~~~~"},1);
                Check(!ActorHoldMotion.StepPlayerPull(body,ghoul,area,settings,Vector2.zero,true,1f/30) &&
                    body.x<1 && body.mana==mana && !body.spendingMovementMana && !body.hold.resisting,reason);
            }
            Reset(1);
            body.mana=.5f;
            Check(Step(true,Vector2.zero) && body.mana==0 && Step(true,Vector2.zero) &&
                !body.hold.resisting && body.vx<0,"истощение маны");
            Reset(2);
            float limit=4-Anatomy.Movement(body).width*.5f;
            body.Position=new Vector2(limit-1,1);
            for(int i=0;i<30;i++)Step(true,Vector2.right);
            Check(Mathf.Abs(body.x-limit)<.01f && body.vx==0,"упор в стену "+limit);
            Reset(1);
            var server=StateJson.Copy(body);
            Check(Step(true,Vector2.zero),"старт у владельца");
            var incoming=StateJson.Copy(body);
            SessionActorHolds.MergeResistance(server,incoming,0,room);
            Check(!server.hold.resisting,"сопротивление без расхода");
            incoming.holdEpoch--;
            SessionActorHolds.MergeResistance(server,incoming,incoming.magicExertion,room);
            Check(!server.hold.resisting,"устаревший захват");
            incoming.holdEpoch++;
            incoming.hold.token="wrong";
            SessionActorHolds.MergeResistance(server,incoming,incoming.magicExertion,room);
            Check(!server.hold.resisting,"другой токен");
            incoming.hold.token=body.hold.token;
            SessionActorHolds.MergeResistance(server,incoming,incoming.magicExertion,room);
            ManaHealth.ApplyExertion(server,incoming.magicExertion);
            SessionActorHolds.MergeResistance(server,incoming,incoming.magicExertion,room);
            ManaHealth.ApplyExertion(server,incoming.magicExertion);
            Check(server.hold.resisting && ManaHealth.Current(server.progression)==ManaHealth.Current(body.progression),"повтор у хоста");
            incoming.hold.resisting=false;
            SessionActorHolds.MergeResistance(server,incoming,incoming.magicExertion,null);
            Check(!server.hold.resisting && server.holdEpoch==body.holdEpoch,"отпускание у хоста");
            Debug.Log($"ZombieHover PASS {ghoul.actorType}, два ранга, 30/60/144 Гц, стоимость, загрузка, возврат тяги, 6 запретов.");
        }
    }
}
