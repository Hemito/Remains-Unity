using System;
using System.Linq;
using Remains.Domain;

namespace Remains.Content
{
    // Land.gotoXY selects the player marker of the destination room. Unity keeps both rooms loaded.
    internal sealed class CouncilRooms
    {
        readonly RoomLayout layout;
        readonly TravelPoint hall,village;

        internal CouncilRooms(FactoryLevelRoot root)
        {
            layout=root.Prepared.Physics;
            var trigger=root.Objects.Single(p=>p.Source.Type=="remains:obj:area" &&
                p.Source.Params.TryGetValue("scr",out string script) && script=="sovietStory");
            var askari=root.Objects.Single(p=>p.Source.Type=="remains:obj:npc" &&
                p.Source.Params.TryGetValue("npc",out string npc) && npc=="askari2");
            hall=Marker(root,trigger);
            village=Marker(root,askari);
            // The authored player marker occupies two cells beside the one-cell trigger.
            float cell=(float)trigger.Room.Template.Cell;
            if(ReferenceEquals(trigger.Room,askari.Room) ||
                Math.Abs(hall.arrivalX-trigger.Position.x)>1.51f*cell || Math.Abs(hall.arrivalY-trigger.Position.y)>.01f)
                throw new FormatException($"Зона совета {trigger.Id} не совпадает с точкой {hall.id} в {hall.Arrival}.");
        }

        static TravelPoint Marker(FactoryLevelRoot root,FactoryPlacedObject source)
        {
            var marker=root.Objects.SingleOrDefault(p=>ReferenceEquals(p.Room,source.Room) && p.Source.Type=="remains:obj:player")
                ?? throw new FormatException($"Нет точки игрока в комнате {source.Room.Template.Template}, объект {source.Id}.");
            return new TravelPoint {level=CouncilVisit.Level,id=marker.Id,arrivalX=marker.Position.x,arrivalY=marker.Position.y};
        }

        internal bool Advance(WorldState world,CouncilVisit visit,double? now)
        {
            if(visit.phase==CouncilVisit.Phase.Talking)return false;
            if(now is not double clock)throw new InvalidOperationException("Не заданы часы совета общины.");
            int tick=visit.Tick(clock);
            switch(visit.phase)
            {
                case CouncilVisit.Phase.Leaving when tick>=CouncilVisit.Transfer:
                    Move(world,visit,true);
                    visit.phase=CouncilVisit.Phase.Entering;
                    visit.started=clock;
                    return true;
                case CouncilVisit.Phase.Entering when tick>=CouncilVisit.Speak:
                    visit.phase=CouncilVisit.Phase.Talking;
                    return true;
                case CouncilVisit.Phase.Returning when tick>=CouncilVisit.Return:
                    Move(world,visit,false);
                    world.campaign.council=null;
                    return true;
                default:return false;
            }
        }

        void CheckLanding(string id,MovementHull hull,TravelPoint target)
        {
            var reason=TravelPoint.LandingRejection(layout,hull,target);
            if(reason!=null)throw new InvalidOperationException($"Совет общины, {id}, точка {target.id} в {target.Arrival}. {reason}");
        }

        void Move(WorldState world,CouncilVisit visit,bool entering)
        {
            var target=entering?hall:village;
            // Validate both landings before moving the first participant. A disconnected
            // character already in the hall must also be returned to the village.
            foreach(var id in visit.members)
            {
                if(world.Find(id) is not {player:true,level:CouncilVisit.Level} member)continue;
                var hull=Anatomy.Movement(member);
                if(entering)CheckLanding(id,hull,hall);
                CheckLanding(id,hull,village);
            }
            // In the hall the nearest speakers flank the marker at ±3.2 m.
            // Centre the party in the gap. A solo visitor keeps the exact source marker.
            int count=visit.members.Count;
            float spacing=count<=1?2:Math.Clamp(4.2f/(count-1),1.1f,2.1f);
            for(int i=0;i<count;i++)
            {
                if(world.Find(visit.members[i]) is not {player:true,level:CouncilVisit.Level} member)continue;
                TravelRules.Apply(member,CouncilVisit.Level,layout,target);
                var seat=target.Arrival+UnityEngine.Vector2.right*((i-(count-1)*.5f)*spacing);
                var hull=Anatomy.Movement(member);
                if(layout.BoundsAt(target.Arrival).Contains(seat) && ActorTerrainMotion.IsClear(layout,hull,seat) &&
                    ActorTerrainMotion.SupportedByStaticSurface(layout,hull,seat))member.Position=seat;
                else UnityEngine.Debug.LogWarning($"Совет общины, {member.id}, нет места в {seat} у {target.id}. Поиск от точки {target.Arrival}.");
                CharacterPlacement.Separate(world,member,layout,world.actors,spacing,preferLeft:i<count/2,preview:false);
                WorldChanges.Mark(world,member);
            }
        }
    }
}
