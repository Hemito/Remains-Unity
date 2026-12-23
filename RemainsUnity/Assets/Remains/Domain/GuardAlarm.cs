using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // One room-wide signal per active room, including a sighting owned by a different client.
    internal sealed class GuardAlarm
    {
        readonly Dictionary<(string level,Rect room),ActorState> contacts=new();
        public void Clear()=>contacts.Clear();

        public void Report(ActorState guard,ActorState player,RoomLayout room)
        {
            if(player is not {player:true,connected:true,down:false,health:>0} || guard.down ||
                guard.level!=player.level || !GuardTelekinesis.Guard(guard) || !CampaignProgress.AlicornActive(null,guard,room))return;
            var bounds=room.BoundsAt(guard.Position);
            if(bounds.Contains(player.Position))contacts.TryAdd((guard.level,bounds),player);
        }

        public bool Relay(ActorState listener,NpcPerception policy,RoomLayout room)
        {
            if(contacts.Count==0 || !GuardTelekinesis.Guard(listener) || !string.IsNullOrEmpty(listener.target) ||
                !CampaignProgress.AlicornActive(null,listener,room) ||
                !contacts.TryGetValue((listener.level,room.BoundsAt(listener.Position)),out var player))return false;
            return policy.Alarm(listener,listener.perception,player,(from,to)=>RoomVisibility.Clear(room,from,to));
        }
    }
}
