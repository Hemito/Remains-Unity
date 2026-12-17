using System;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    public sealed partial class FactorySecurity
    {
        private Device[] generatorCells;
        private string generatorId;
        public Rect GeneratorArea {get;private set;}

        private void IndexGenerator(FactoryLevelRoot root)
        {
            var power=root.Objects.Single(p=>p.Source.Type=="remains:obj:generat" &&
                p.Source.Params.TryGetValue("fun",out var fun) && fun=="generator");
            generatorId=power.Id;
            var target=power.Source.Links.Single(l=>l["act"]=="on" && l["eve"]=="open")["targ"];
            var zone=root.Objects.Single(p=>p.Room==power.Room && p.Source.Id==target && p.Source.Type=="remains:obj:area");
            var r=FactoryMechanismAdapter.AreaCells(zone.Room,zone.Source);
            float cell=(float)grid.Level.Cell;
            GeneratorArea=new Rect(r.x*cell,r.y*cell,r.width*cell,r.height*cell);
            generatorCells=root.Objects.Where(p=>p.Source.Type=="remains:obj:robocell" && p.Source.Params.ContainsKey("off"))
                .Select(p=>
                {
                    var device=new Device {id=p.Id,position=p.Position};
                    device.robots=Robot(new FactoryRandomEncounters.Encounter {Point=p,Unit="robocell",
                        Danger=FactoryEnemyScaling.Difficulty(level,p.Room.Cell.Floor)},device);
                    return device;
                }).ToArray();
            if(generatorCells.Length==0)throw new FormatException($"У генератора {generatorId} нет ячеек роботов.");
        }

        internal void BindGenerator(WorldState world,TrialControls controls)
        {
            if(generatorCells==null || !generatorCells.Any(d=>NpcContentInstaller.NeedsInstall(world,d.robots)))return;
            var power=world.mechanismButtons.Single(b=>b.id==generatorId);
            controls.OnEntry(level,GeneratorArea,()=>
            {
                bool changed=false;
                foreach(var device in generatorCells)changed|=Release(world,device);
                return changed;
            },()=>power.pressed);
        }
    }
}
