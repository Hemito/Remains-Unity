using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // Same authored horn as the glow. Sample its animation independently of rendering and opacity.
    public static class HornPose
    {
        public const string GlowShape="238";
        private static readonly Dictionary<string,Vector2[]> offsets=new(StringComparer.Ordinal);
        internal static void Prepare()
        {
            offsets.Clear();
            var shapes=new[]{GlowShape};
            foreach(var clip in PonyAnimationData.Library.clips)
            {
                var samples=new Vector2[clip.frames.Length];
                for(int frame=0;frame<samples.Length;frame++)
                    if(!PonyAnimationData.TryCenter(clip.id,frame,shapes,out samples[frame]))
                        throw new InvalidOperationException($"Нет привязки рога: поза={clip.id}, кадр={frame}, форма={GlowShape}.");
                offsets.Add(clip.id,samples);
            }
        }

        public static Vector2 Position(ActorState actor)
        {
            string pose=ActorPose.Clip(actor);
            int frame=PonyMotionFrames.Sample(actor,actor.poseTime);
            if(!offsets.TryGetValue(pose,out var samples) || (uint)frame>=(uint)samples.Length)
                throw new InvalidOperationException($"Неизвестная поза рога: персонаж={actor.id}, поза={pose}, кадр={frame}.");
            var offset=samples[frame];
            return actor.BodyPosition+new Vector2(offset.x*actor.facing,offset.y);
        }
    }
}
