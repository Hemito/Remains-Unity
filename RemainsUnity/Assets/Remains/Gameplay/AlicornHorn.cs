using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    // BlitAnim.wPosAlicorn and wPosAlicornBoss, the stay and fly rows.
    // The points refer to the untrimmed cell. The sprite pivot belongs to the atlas.
    internal static class AlicornHorn
    {
        static readonly Vector2[] GuardStay={new(132,14)};
        static readonly Vector2[] GuardFly={
            new(137,21),new(137,21),new(137,21),new(137,20),new(137,20),new(137,20),new(137,20),
            new(137,20),new(137,20),new(137,20),new(137,20),new(137,20),new(137,21),new(137,21)};
        static readonly Vector2[] BossStay={
            new(146,21),new(146,21),new(147,21),new(148,22),new(148,22),new(149,23),new(149,23),
            new(149,23),new(149,23),new(149,23),new(150,23),new(149,22),new(148,22),new(147,21),
            new(147,21),new(146,20),new(146,20),new(146,21),new(146,21),new(146,21)};
        static readonly Vector2[] BossFly={
            new(152,29),new(152,28),new(152,28),new(152,28),new(152,27),new(152,27),new(152,27),
            new(152,27),new(152,27),new(152,27),new(152,27),new(152,28),new(152,28),new(152,28)};

        public static Vector2 Position(ActorState actor)
        {
            var data=AtlasAnimationData.RequirePrepared(ActorTypes.Get(actor.actorType).artwork);
            var clip=data.Clip(ActorPose.Clip(actor));
            var points=(actor.actorType=="bossalicorn",clip.row) switch
            {
                (true,0)=>BossStay,(true,1)=>BossFly,(false,0)=>GuardStay,(false,1)=>GuardFly,
                _=>throw new InvalidOperationException($"Нет привязки рога {actor.actorType}, поза {clip.pose}, строка {clip.row}.")
            };
            var point=points[clip.Sample(actor)];
            return actor.BodyPosition+new Vector2((point.x-data.cellWidth*data.pivotX)*(actor.facing<0?-1:1),
                data.cellHeight*(1-data.pivotY)-point.y)/data.pixelsPerUnit;
        }
    }
}
