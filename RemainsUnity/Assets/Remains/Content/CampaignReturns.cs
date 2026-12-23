using System;
using System.Collections.Generic;
using Remains.Domain;

namespace Remains.Content
{
    // CheckPoint.teleport на фиксированных картах. Сюжетные выходы обучения и
    // одноразовые точки случайных локаций имеют отдельные правила.
    internal static class CampaignReturns
    {
        // После победы новый участник начинает на палубе. При повторном входе
        // с карты он может уже добраться дальше, до пульта реактора.
        internal static TravelPoint Arrival(WorldState world,ActorState actor,TravelPoint point,string level,TravelPoint[] points)
        {
            if(level=="raiders" && point?.destination==level && CampaignRoute.IsPassage(point))
                return FactoryArrival.FallsSewerPoint(world);
            if(level=="thunder" && (world.campaign==null || !CampaignCheckpoints.CanRemember(world.campaign,level)))return null;
            return FromMap(world.campaign,actor,point,level,points)??(level=="thunder"?FactoryArrival.BoardingPoint(world):null);
        }

        internal static TravelPoint FromMap(CampaignState state,ActorState actor,TravelPoint map,string level,TravelPoint[] points)
        {
            if(map?.kind!=TravelPointKind.Map || map.level!="hub" || actor.level!="hub" ||
                !string.IsNullOrEmpty(map.arrivalPoint))return null;
            string code=CampaignCheckpoints.Current(state,actor.id,level);
            if(code==null)return null;
            foreach(var station in points)
                if(station.kind==TravelPointKind.Checkpoint && station.level==level && station.checkpointCode==code)
                    return station;
            UnityEngine.Debug.LogWarning($"Вход с карты: точка {code} игрока {actor.id} отсутствует в {level}, используем вход уровня.");
            return null;
        }

        internal static void Prepare(FactoryLevelRoot root,WorldState world)
        {
            string level=root.Prepared.Level;
            string parent=WorldFactories.ParentLevel(level);
            if(!WorldFactories.IsCampaignMap(parent) ||
                level!=parent && level!=parent+":back:1")return;
            var codes=new HashSet<string>();
            foreach(var marker in root.Objects)
            {
                var source=marker.Source;
                bool locked=source.Type=="remains:obj:checkpoint1";
                if((!locked && source.Type!="remains:obj:checkpoint") || source.Params.ContainsKey("main"))continue;
                bool hidden=source.Params.ContainsKey("hide");
                if(hidden && (locked || source.Params.ContainsKey("tele")))
                    throw new FormatException("Скрытая точка с ручным действием "+marker.Id);
                if(string.IsNullOrEmpty(source.Code) || !codes.Add(source.Code))
                    throw new InvalidOperationException($"Некорректный код контрольной точки {marker.Id}: {source.Code}.");

                var definition=root.Catalog.Definitions.Require(source.Type,marker.Id);
                float cell=(float)marker.Room.Template.Cell;
                float width=definition.ObjectSize*cell;
                float height=definition.ObjectWidth*cell;
                var station=new TravelPoint
                {
                    id=marker.Id+":activate",level=level,kind=TravelPointKind.Checkpoint,title="активировать",
                    destination=level,checkpointCode=source.Code,hiddenCheckpoint=hidden,
                    x=marker.Position.x-width*.5f,y=marker.Position.y,width=width,height=height,
                    arrivalX=marker.Position.x,arrivalY=marker.Position.y,range=1.3f,requiresOverlap=true
                };
                if(locked)
                {
                    if(source.Params.Count!=0)
                        throw new FormatException("Не разобраны параметры замка контрольной точки "+marker.Id);
                    var rolls=new FactoryContainerLoot.Stream(world.worldId+"|"+world.seed+"|"+station.id+"|checkpoint-lock-v1");
                    // AllData.checkpoint1, Interact: 1.4, low=0.2, механический замок.
                    int difficulty=LockSkillRules.RolledDifficulty(1.4,LockSkillRules.Mechanical,
                        FactoryEnemyScaling.Difficulty(level,marker.Room.Cell.Floor),rolls.Next());
                    if(rolls.Next()<.4)difficulty++;
                    if(rolls.Next()<.2)difficulty=(difficulty+1)/2;
                    difficulty=Math.Min(difficulty,24);
                    station.checkpointLock=new FactoryPanel(station.id,level,station.Bounds,PanelKind.Checkpoint,
                        difficulty,CampaignBarriers.MechanicalRank(difficulty,rolls));
                }
                station.Validate();
                root.Checkpoints.Add(marker,station);
                // В обучении действует noreturn до лагеря. Станция запоминает место,
                // но переход на следующую карту есть только у сюжетного выхода.
                if(WorldFactories.IsTraining(parent) || !source.Params.ContainsKey("tele"))continue;
                // Сохраняем ID уже существовавшего выхода у входа в локацию.
                var point=new TravelPoint
                {
                    id=marker.Room.Cell.Start?level+":entrance:hub-exit":marker.Id,
                    level=level,kind=TravelPointKind.Exit,title="На выход",
                    destination="hub",arrivalPoint="original:hub:worldMap",
                    x=station.x,y=station.y,width=station.width,height=station.height,range=station.range,
                    arrivalX=station.arrivalX,arrivalY=station.arrivalY,checkpointCode=source.Code,
                    requiresOverlap=true,holdSeconds=1
                };
                point.Validate();
                root.ReturnPoints.Add(marker,point);
            }
        }
    }
}
