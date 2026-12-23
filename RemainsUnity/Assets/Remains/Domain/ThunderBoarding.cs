using System;
using System.Collections.Generic;
using System.IO;
using Remains.Serialization;

namespace Remains.Domain
{
    // All players touch the authored entrance before separating along its floor.
    internal sealed class ThunderDeck
    {
        internal readonly TravelPoint Entry,Station;
        internal ThunderDeck(TravelPoint entry,TravelPoint station)
        {
            Entry=entry;
            Station=station;
        }

        internal string Reject(RoomLayout room,ActorState pilot)
        {
            var hull=Anatomy.Movement(pilot);
            var position=Entry.Arrival;
            if(!Station.Bounds.Overlaps(new UnityEngine.Rect(position.x-hull.width*.5f,position.y,hull.width,hull.height)))
                return $"Точка {Entry.id} не касается станции {Station.id}.";
            return TravelPoint.LandingRejection(room,hull,Entry);
        }

        internal void Land(WorldState world,ActorState pilot,RoomLayout room,IReadOnlyList<ActorState> players)
        {
            TravelRules.Apply(pilot,Entry.level,room,Entry);
            CampaignCheckpoints.Select(world,pilot,Station,false);
            CharacterPlacement.Separate(world,pilot,room,players,2,preferLeft:true,preview:false);
        }
    }

    // GameData.megabossDie. Both rooms share the same level clock, including after a handoff.
    [Serializable]
    public sealed class ThunderBoarding : ExtensibleState
    {
        internal const string Level="thunder",Dialogue="dialFB5";
        internal const int Speak=30,Transfer=62;
        public enum Phase { Waiting, Talking, Pulling }
        public Phase phase;
        public double started;
        [NonSerialized] private string rejection;

        internal bool Includes(ActorState actor)=>
            actor is {level:Level,player:true,connected:true,down:false,health:>0};

        internal static ThunderBoarding Start(Phase phase,double? time)
        {
            if(time is not double now || !double.IsFinite(now) || now<0)
                throw new InvalidOperationException("Для высадки на Тандерхед нужны часы воздушной арены.");
            return new ThunderBoarding {phase=phase,started=now};
        }

        internal int Tick(double now)
        {
            if(!double.IsFinite(now))throw new InvalidOperationException("Нет времени высадки на Тандерхед.");
            return (int)Math.Clamp(Math.Floor((now-started)*30+1e-7),0,Transfer);
        }

        internal float Darkness(double now)
        {
            int tick=Tick(now);
            return phase!=Phase.Pulling?0:tick>=Transfer-1?1:(tick+1)*.016f;
        }

        internal bool Ready(double now)=>phase switch
        {
            Phase.Waiting=>Tick(now)>=Speak,
            Phase.Pulling=>Tick(now)>=Transfer,
            _=>false
        };

        // The server calls this only at a phase boundary. Validate every landing before moving anyone.
        internal bool Advance(WorldState world,IReadOnlyList<ActorState> players,double now,RoomLayout room=null,ThunderDeck deck=null)
        {
            if(world.campaign?.boarding!=this || !Ready(now))return false;
            bool present=false;
            foreach(var pilot in players)
            {
                if(!Includes(pilot))continue;
                present=true;
                if(phase==Phase.Waiting)break;
                if(room?.id!=Level || deck?.Entry.level!=Level)
                    throw new InvalidOperationException($"Нет палубы для высадки в мире {world.worldId}.");
                string error=deck.Reject(room,pilot);
                if(error!=null)
                {
                    string warning=$"Кампания {world.worldId}, высадка группы в {deck.Entry.id} отменена для {pilot.id}. {error}";
                    if(warning!=rejection)UnityEngine.Debug.LogWarning(warning);
                    rejection=warning;
                    return false;
                }
            }
            if(!present)return false;
            if(phase==Phase.Waiting)
            {
                phase=Phase.Talking;
                return true;
            }
            // The hidden checkpoint unlocks at the end of the pulling phase.
            world.campaign.boarding=null;
            foreach(var pilot in players)
            {
                if(!Includes(pilot))continue;
                deck.Land(world,pilot,room,players);
                WorldChanges.Mark(world,pilot);
            }
            return true;
        }

        internal void Validate(CampaignState state)
        {
            bool pulling=phase==Phase.Pulling;
            bool pending=state.pending.TryGetValue(Level,out var dialogue);
            if(!Enum.IsDefined(typeof(Phase),phase) || !double.IsFinite(started) || started<0 ||
                !state.Done(CampaignStorm.Battle,3) || state.conversations.Contains(Dialogue)!=pulling ||
                pending==pulling || pending && dialogue!=Dialogue)
                throw new InvalidDataException("Повреждена сцена высадки на Тандерхед.");
        }
    }
}
