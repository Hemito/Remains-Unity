using System;
using System.Collections.Generic;
using Remains.Domain;
using UnityEngine;
namespace Remains.Content
{
    [Serializable] public sealed class TrainingPlacement {public string id,type;public float x,y;public int facing;public bool relocateExisting;}
    [Serializable] public sealed class TrainingLayout {public string patch,level;public TrainingPlacement[] actors,containers;}
    public static class HubTrainingContent
    {
        public const string Patch="base:hub-training-4";
        // The playable hub flattens the training room positioned at X=38.4.
        // Its interior spans local X=0.8..37.6 and Y=0..20.
        private static readonly Rect RangeBounds=Rect.MinMaxRect(39.2f,0,76f,20);
        public static bool IsAtRange(ActorState actor,WorldState world)
            => actor!=null && actor.level=="hub" && WorldRooms.Definition(world,actor.level)=="base:hub" &&
                RangeBounds.Contains(actor.Position);
        public static bool NeedsInstall(WorldState world)=>!world.contentPatches.Contains(Patch);
        public static TrainingLayout ReadLayout()=>RoomTrainingContent.Read(RoomAuthoring.Load("hub"),Patch,"hub");
        public static void Install(WorldState world)
        {
            if(!NeedsInstall(world)) return;
            var layout=ReadLayout();
            TrainingContentInstaller.Apply(world,layout);
        }
    }
}
