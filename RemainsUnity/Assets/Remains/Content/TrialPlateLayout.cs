using System;
using System.Collections.Generic;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    internal static class TrialPlateLayout
    {
        static readonly string[] profiles={"lshot","hunt","assr","dartgun","flamer"};

        static string Group(FactoryPlacedObject point) =>
            point.Source.Params.TryGetValue("allid",out var id) && !string.IsNullOrEmpty(id)?id:
            throw new FormatException($"У механизма {point.Id} нет группы.");

        internal static (string weapon,int direction) Gun(FactoryLevelRoot root,FactoryPlacedObject point)
        {
            var parameters=point.Source.Params;
            int variant=parameters.TryGetValue("tr",out var tr)?int.Parse(tr):0;
            if(variant==0)variant=1+(int)(FactoryRandomEncounters.VariantRandom(root,point.Id)()*profiles.Length);
            if(variant<1 || variant>profiles.Length)throw new FormatException($"У пушки {point.Id} неизвестный вариант {variant}.");
            int turn=parameters.TryGetValue("turn",out var value)?int.Parse(value):1;
            return ($"weapon:{profiles[variant-1]}:grade:0",point.Room.Cell.Mirror?-turn:turn);
        }

        public static void Bind(FactoryLevelRoot root,WorldState world,TrialControls controls)
        {
            string level=root.Prepared.Level;
            var groups=new Dictionary<string,List<TrialPlateGun>>(StringComparer.Ordinal);
            foreach(var point in root.Objects)
            {
                if(point.Source.Type!="remains:obj:damshot")continue;
                string group=Group(point);
                var (profile,direction)=Gun(root,point);
                float scale=(float)point.Room.Template.Cell/40;
                var emitter=new TrialEmitter {id=point.Id,profile=profile,
                    x=point.Position.x,y=point.Position.y+35*scale,direction=direction};
                emitter.Validate(group);
                int rank=FactoryEnemyScaling.Roll(world.seed,point.Id,point.Room.Cell.Floor,FactoryEnemyScaling.Charge,30).enemyLevel;
                var gun=new TrialPlateGun(level,world.trials[level],emitter,rank);
                if(!groups.TryGetValue(group,out var receivers))groups.Add(group,receivers=new());
                receivers.Add(gun);
                controls.AddGun(level,gun);
            }
            foreach(var point in root.Objects)
            {
                if(point.Source.Type!="remains:obj:trplate")continue;
                string group=Group(point);
                if(!groups.TryGetValue(group,out var receivers))
                    throw new FormatException($"Нет пушки для плиты {point.Id}, группа {group}.");
                float cell=(float)point.Room.Template.Cell;
                var line=new Rect(point.Position.x-cell*.5f,point.Position.y+cell/40,cell,0);
                controls.OnContact(level,point.Source.Id,line,now=>
                {
                    foreach(var gun in receivers)gun.Trigger();
                },actor=>ActorTerrainMotion.Supported(root.Prepared.Physics,Anatomy.Movement(actor),actor.Position));
            }
        }
    }
}
