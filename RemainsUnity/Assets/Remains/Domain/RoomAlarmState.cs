using System;
using Remains.Serialization;

namespace Remains.Domain
{
    [Serializable]
    public class RoomAlarmState : ExtensibleState
    {
        public double started;
        public float left,right,bottom,top;

        public void Validate()
        {
            if(!double.IsFinite(started) || started<0 || !float.IsFinite(left) || !float.IsFinite(right) ||
                !float.IsFinite(bottom) || !float.IsFinite(top) || left>=right || bottom>=top)
                throw new System.IO.InvalidDataException("Повреждены время или границы тревоги в комнате.");
        }

        // World.possiblyOut checks the current room for 300 ticks, independently of enemy aggro.
        internal bool BlocksDeparture(WorldState world,ActorState player,string level)
        {
            if(player.level!=level || player.x<left || player.x>=right ||
                player.y<bottom || player.y>=top)return false;
            var clock=world.levelTimes.Find(t=>t.level==level);
            if(clock==null)throw new InvalidOperationException("Нет часов тревоги уровня "+level);
            return clock.elapsedSeconds<started+10;
        }
    }
}
