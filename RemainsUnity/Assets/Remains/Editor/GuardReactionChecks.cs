using System;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class GuardReactionChecks
    {
        public static void Run(Func<string,ActorState> guard,ActorState player,RoomLayout room)
        {
            void Check(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException("Защита синего аликорна. "+detail);
            }
            ActorState Blue()
            {
                var actor=guard("alicorn2");
                actor.creature.alicorn.special=true;
                actor.creature.alicorn.shield=100;
                return actor;
            }
            var random=new System.Random(104);
            var receiver=new DamageReceiver(new PrototypeDamageRule())
            {
                GuardReaction=new GuardReaction(id=>id==player.id?player:null,level=>room,random)
            };
            GuardBlastChecks.Run(guard("alicorn1"),player,room,receiver);
            var blue=Blue();
            var before=blue.Position;
            var hit=new AttackEvent {id="surprise",level=player.level,attacker=player.id,sourcePlayer=true,weapon="pistol",
                originX=player.x,originY=player.y,endX=blue.x,endY=blue.y};
            float health=blue.health;
            Check(receiver.Apply(blue,hit,true) && blue.creature.alicorn.reacted && blue.Position!=before &&
                blue.health==health && blue.creature.alicorn.shield==100 &&
                ActorTerrainMotion.IsClear(room,Anatomy.Movement(blue),blue.Position),"первое попадание");
            blue=StateJson.Copy(blue);
            before=blue.Position;
            Check(!receiver.Apply(blue,hit,true),"повтор пакета");
            hit.id="second";
            Check(receiver.Apply(blue,hit,true) && blue.Position==before &&
                (blue.health<health || blue.creature.alicorn.shield<100),"второй удар после загрузки");
            for(int i=0;i<5;i++)
            {
                blue=Blue();
                before=blue.Position;
                if(i==0)blue.perception.hasKnownPosition=true;
                if(i==1)blue.creature.alicorn.special=false;
                if(i==2)blue.target=player.id;
                hit.sourcePlayer=i!=3;
                Check(receiver.Apply(blue,hit,true,i==4?1f:(float?)null) && blue.Position==before &&
                    !blue.creature.alicorn.reacted,"условие "+i);
            }
            room=new RoomLayout {left=-10,right=10,bottom=0,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-10,y=0,width=20,height=10}}};
            blue=Blue();
            blue.Position=new Vector2(0,2);
            Check(receiver.Apply(blue,hit,true) && blue.creature.alicorn.reacted && blue.Position==new Vector2(0,2) &&
                blue.health==health && blue.creature.alicorn.shield==100,"нет места для выхода");
            Debug.Log("GuardReaction PASS, прямое попадание, загрузка, повтор, пять ограничений, закрытая комната.");
        }
    }
}
