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
        const int SourceHz=30;
        const float PixelsPerMetre=SourceHz/PropImpactRules.MetresPerOriginalVelocity;
        const double HoverStep=.243;
        readonly float[] progress;
        public double Duration=>(progress.Length-1)/(double)SourceHz;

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
            float distance=Vector2.Distance(Dock,Exit)*PixelsPerMetre;
            if(!(distance>0) || !float.IsFinite(distance))
                throw new FormatException($"Неверный путь Наблюдателя {point.Id}, от {Dock} до {Exit}.");
            progress=BuildFlight(distance);
        }

        // Unit.forces damps the previous velocity BEFORE UnitNPC.control applies thrust.
        // On this horizontal path the small vertical oscillation takes the second
        // 10 px step over the damping threshold. Bake distance once for both peers.
        static float[] BuildFlight(float distance)
        {
            var samples=new System.Collections.Generic.List<float>(96){0};
            float speed=0,travelled=0;
            while(distance-travelled>=5)
            {
                if(speed>=10)speed*=.7f;
                speed=distance-travelled<40?speed*.85f:speed+5;
                travelled+=speed;
                if(samples.Count>=1000 || speed<1)
                    throw new FormatException($"Наблюдатель не достигает выхода, пройдено {travelled} из {distance} пикселей.");
                samples.Add(Mathf.Min(1,travelled/distance));
            }
            samples.Add(1);
            return samples.ToArray();
        }

        // Integral of the vertical 0.5 px cosine impulse. Level time keeps the
        // phase continuous from hovering to take-off, including after a rejoin.
        public Vector2 Position(ObserverDeparture flight,double now)
        {
            float t=0;
            if(flight!=null)
            {
                double frame=(now-flight.started)*SourceHz;
                if(frame>=progress.Length-1)return Exit;
                if(frame>0)
                {
                    int i=(int)frame;
                    t=Mathf.Lerp(progress[i],progress[i+1],(float)(frame-i));
                }
            }
            var p=Vector2.Lerp(Dock,Exit,t);
            double sway=.25*(Math.Sin((now*SourceHz+.5)*HoverStep)/Math.Sin(.5*HoverStep)-1);
            p.y-=(float)sway/PixelsPerMetre*Mathf.Clamp01((1-t)*32);
            return p;
        }
    }
}
