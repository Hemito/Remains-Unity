using UnityEngine;

namespace Remains.Domain
{
    // AllData.transmitter, UnitTransmitter.control and Obj.getRasst2. 50 source pixels per metre.
    internal static class Transmitter
    {
        public const string Standing="transmitter",Wall="transmitter-wall",Ceiling="transmitter-ceiling";
        public const float Strength=20;
        public const string IntroLevel="canter",IntroZone="trig_canterBegin2",Intro="dialCanter4";
        public const int FocusPage=1;
        public static bool IsDevice(string type)=>type is Standing or Wall or Ceiling;
        public static float Intensity(float distance,float radius)=>Mathf.Clamp01(2*(1-distance/radius));
        public static float Damage(ActorState device,ActorState player,Rect room)=>Strength*Signal(device,player,room,8);
        public static float Signal(ActorState device,ActorState player,Rect room,float radius)
        {
            if(device==null || !IsDevice(device.actorType) || device.level!=player.level ||
                device.down || device.health<=0 || device.stunRemaining>0 || !room.Contains(device.Position) || !room.Contains(player.Position) ||
                player.down || player.health<=0)return 0;
            return Intensity(Distance(device,player),radius);
        }
        public static Vector2 Origin(ActorState device)=>device.Position+Vector2.up*.2f;
        public static float Distance(ActorState device,ActorState player)=>
            Vector2.Distance(Origin(device),player.Position+Vector2.up*(Anatomy.Movement(player).height*.75f));
    }
}
