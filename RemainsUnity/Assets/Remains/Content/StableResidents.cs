using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // Location.randomUnit uses the ordinary markers in biome 10. UnitPonPon is
    // friendly, stationary and invulnerable, with no combat or loot ownership.
    internal static class StableResidents
    {
        public const int Frames=32;
        internal readonly struct Resident
        {
            public readonly FactoryPlacedObject marker;
            public readonly int frame;
            public readonly bool left,silent;
            public Resident(FactoryLevelRoot root,FactoryPlacedObject point)
            {
                marker=point;
                var args=point.Source.Params;
                var random=FactoryRandomEncounters.VariantRandom(root,point.Id);
                // The original random roll can overshoot the actual timeline of visualStabPon.osn.pon.
                frame=args.TryGetValue("tr",out string tr)?int.Parse(tr,System.Globalization.CultureInfo.InvariantCulture):
                    1+(int)(random()*Frames);
                if(frame<1 || frame>Frames)throw new FormatException($"Стойло Пи, житель {point.Id}, вариант {frame} вне шкалы 1–{Frames}.");
                left=(args.TryGetValue("turn",out var side)?side=="-1":random()<.5)^point.Room.Cell.Mirror;
                silent=args.TryGetValue("rep",out string replica) && replica=="";
            }
        }

        public static List<Resident> Plan(FactoryLevelRoot root,WorldFactory saved,
            List<FactoryRandomEncounters.Encounter> guards=null)
        {
            var result=new List<Resident>();
            if(WorldFactories.ParentLevel(root.Prepared.Level)=="pi_atk")
            {
                foreach(var point in root.Objects)
                    if(point.Source.Type=="remains:obj:stabpon")result.Add(new Resident(root,point));
                return result;
            }
            if(WorldFactories.ParentLevel(root.Prepared.Level)!="pi")return result;
            if(saved?.level!="pi")throw new InvalidOperationException("Нет сохранённого мирного Стойла Пи.");
            int difficulty=saved.PiDifficulty().Value;
            var grid=root.Prepared.Grid;
            var markers=root.Objects.Where(p=>p.Source.Type is "remains:obj:enl2" or "remains:obj:stabpon" or "remains:obj:enc1")
                .ToLookup(p=>p.Room);
            foreach(var room in grid.Rooms)
            {
                var random=FactoryRandomEncounters.Random(grid.Layout,room.Cell);
                var (counts,_)=RandomEncounterRules.Counts(difficulty,(int)(random.Unit()*3),random.Unit);
                var blocked=FactoryRandomEncounters.BlockedObjectCells(grid,room);
                var candidates=new List<FactoryPlacedObject>();
                var ceiling=new List<FactoryPlacedObject>();
                foreach(var point in markers[room].OrderBy(p=>p.Index))
                {
                    if(point.Source.Type=="remains:obj:stabpon")result.Add(new Resident(root,point));
                    else if(!blocked.Contains(FactoryRandomEncounters.FlashCell(room,point,root.Catalog.Definitions)))
                        (point.Source.Type=="remains:obj:enc1"?ceiling:candidates).Add(point);
                }
                for(int n=0;n<counts[RandomEncounterRules.Ordinary] && candidates.Count>0;n++)
                {
                    int pick=random.Range(candidates.Count);
                    result.Add(new Resident(root,candidates[pick]));
                    candidates.RemoveAt(pick);
                }
                // Location.setRandomUnits visits enl2 before enc1, on the same room stream.
                if(guards==null)continue;
                for(int n=0;n<counts[RandomEncounterRules.Ceiling] && ceiling.Count>0;n++)
                {
                    int pick=random.Range(ceiling.Count);
                    guards.Add(new FactoryRandomEncounters.Encounter {Point=ceiling[pick],Unit="turret",
                        Kind=RandomEncounterRules.Ceiling,Danger=difficulty});
                    ceiling.RemoveAt(pick);
                }
            }
            return result;
        }
    }
}
