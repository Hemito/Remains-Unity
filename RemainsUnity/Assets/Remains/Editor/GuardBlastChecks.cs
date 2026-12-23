using System;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class GuardBlastChecks
    {
        internal static void Run(ActorState purple,ActorState player,RoomLayout room,DamageReceiver receiver)
        {
            void Check(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException("Волна охраны МТН. "+detail);
            }
            var clip=GameAssets.Load<ExplosionAnimationAsset>("Presentation/MagicBlastAnimation").CreateArtwork();
            GameAssets.Load<Remains.Presentation.ExplosionVisual>("Presentation/MagicBlast").Validate();
            Check(clip.frames.Length==15 && clip.framesPerSecond==30 && AudioClipSource.Load("Original/Audio/blast").samples>0,
                "звук или длина анимации");
            foreach(var frame in clip.frames)
                Check(frame.rect.size==Vector2.one*800 && frame.pixelsPerUnit==50,"геометрия кадра");
            var hit=new AttackEvent {id="counter-test",level=player.level,attacker=player.id,sourcePlayer=true,weapon="pistol",
                originX=player.x,originY=player.y,endX=purple.x,endY=purple.y,speed=10};
            purple.creature.alicorn.special=true;
            var ranged=purple.Copy();
            Check(receiver.Apply(ranged,hit,true) && !ranged.creature.alicorn.reacted,"выстрел вызвал волну");
            hit.weapon="crowbar";
            float before=purple.health;
            Check(receiver.Apply(purple,hit,true) && purple.health<before && purple.creature.alicorn.reacted &&
                purple.creature.alicorn.blastContact==hit.id,"первый удар не прошёл");
            var pending=new NpcHitDelivery.Pending {level=purple.level,attack=hit.id};
            Check(!pending.TakeBlast(purple),"подмена удара");
            pending.melee=true;
            Check(pending.TakeBlast(purple) && !pending.TakeBlast(purple),"повтор подтверждения");
            var bounds=room.BoundsAt(purple.Position);
            var a=player.Copy();
            a.climbing=true;
            var stale=a.Copy();
            var b=player.Copy();
            b.id="other";
            b.x=purple.x+6;
            var absent=b.Copy();
            absent.level="hub";
            Check(!GuardBlast.Apply(purple,absent,bounds,hit.id),"другая локация");
            absent=b.Copy();
            absent.x=purple.x+10.1f;
            Check(!GuardBlast.Apply(purple,absent,bounds,hit.id),"дальность");
            Check(!GuardBlast.Apply(purple,b,new Rect(0,0,0,0),hit.id),"другая комната");
            Check(GuardBlast.Apply(purple,a,bounds,hit.id) && GuardBlast.Apply(purple,b,bounds,hit.id) &&
                a.vx<0 && b.vx>0 && a.vy>0 && !a.climbing && a.Velocity.magnitude<=24.001f &&
                b.Velocity.magnitude<a.Velocity.magnitude && a.health==player.health &&
                a.stunRemaining>=0 && a.stunRemaining<=39f/30 && a.throwEpoch>0,"группа, скорость и оглушение");
            var received=StateJson.Copy(a);
            ActorHoldRules.PreserveNewerTarget(stale,received);
            Check(stale.Velocity==a.Velocity && stale.throwEpoch==a.throwEpoch && stale.stunRemaining==a.stunRemaining,
                "поздняя позиция владельца");
            purple.creature.alicorn.blastContact=null;
            purple=StateJson.Copy(purple);
            hit.id="counter-test-2";
            Check(receiver.Apply(purple,hit,true) && purple.creature.alicorn.blastContact==null,"повтор после загрузки");
            Debug.Log($"GuardBlast PASS, две цели, урон охране, скорости {a.vx:F2} и {b.vx:F2}, повтор и загрузка.");
        }
    }
}
