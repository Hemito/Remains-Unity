using System;

namespace Remains.Domain
{
    [Serializable]
    public sealed class FallsAlarmState : RoomAlarmState
    {
        internal bool BlocksDeparture(WorldState world,ActorState player)=>
            BlocksDeparture(world,player,CampaignCaptives.Level);
    }
}
