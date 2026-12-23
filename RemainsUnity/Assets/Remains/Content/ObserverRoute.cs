using System;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // One room-local path for the host, the visible sprite and late joins.
    internal sealed class ObserverRoute
    {
        public readonly Vector2 Dock,Exit;
        public readonly bool Mirrored;
        public readonly double Duration;

        public ObserverRoute(FactoryLevelRoot root)
        {
            var point=root.Objects.SingleOrDefault(p=>p.Source.Type=="remains:obj:npc" &&
                p.Source.Params.TryGetValue("npc",out string id) && id==ObserverDeparture.Npc);
            if(point==null || !point.Source.Params.ContainsKey("fly"))
                throw new FormatException("В Ковертсайне нет летающего Наблюдателя, объект observer.");
            var template=point.Room.Template;
            Dock=point.Position-root.Offset(point.Room);
            Mirrored=point.Room.Cell.Mirror;
            // UnitNPC.command converts fly 1:21 to (2,21) from the top left.
            Exit=new Vector2(Mirrored?template.Width-2:2,template.Height-21)*(float)template.Cell;
            // Approximate cruise at Unit.maxSpeed. No per-frame integration of the Flash AI.
            Duration=Vector2.Distance(Dock,Exit)/(10*PropImpactRules.MetresPerOriginalVelocity);
            if(!(Duration>0) || !double.IsFinite(Duration))
                throw new FormatException($"Неверный путь Наблюдателя {point.Id}, от {Dock} до {Exit}.");
        }

        public Vector2 Position(ObserverDeparture flight,double now)=>
            Vector2.Lerp(Dock,Exit,(float)((now-flight.started)/Duration));
    }
}
