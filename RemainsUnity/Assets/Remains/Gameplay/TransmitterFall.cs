using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    internal static class TransmitterFall
    {
        public static bool Step(ActorState device,RoomLayout room,MovementSettings settings,float dt)
        {
            if(device.actorType!=Transmitter.Standing || device.down || dt<=0)return false;
            var hull=Anatomy.Movement(device);
            if(device.vy==0 && ActorTerrainMotion.TouchingSupport(room,hull,device.Position))return false;
            var before=device.Position;
            float oldSpeed=device.vy;
            float delta=VerticalMotion.Step(device,false,false,dt,settings,room.GravityAt(before));
            device.Position=ActorTerrainMotion.Move(room,hull,before,Vector2.up*delta,false);
            if(delta<=0?ActorTerrainMotion.TouchingSupport(room,hull,device.Position):device.y<before.y+delta-.0001f)
                device.vy=0;
            return before!=device.Position || oldSpeed!=device.vy;
        }
    }
}
