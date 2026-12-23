using System;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    internal static class CampaignOrderAreas
    {
        public static void Bind(FactoryLevelRoot root,WorldState world,TrialControls controls)
        {
            string level=root.Prepared.Level;
            string trial=world.trials[level].id;
            if(trial is "ant_breeding" or "bloat_breeding")
            {
                HuntAreas.Bind(root,world,controls);
                return;
            }
            if(trial!="data" || world.campaign.Done(CampaignOrders.DataQuest,1))return;
            const string id=CampaignOrders.DataQuest;
            var task=CampaignCatalog.Load().quests[id];
            foreach(var p in root.Objects.Where(o=>o.Source.Type=="remains:obj:area"))
            foreach(var link in p.Source.Links)
            {
                if(!link.TryGetValue("val",out string quest) || quest!=id)continue;
                if(link["act"]!="stage" || link["eve"]!="over" || link["n"]!="1" || task.visit!=trial)
                    throw new FormatException("Неизвестный сценарий хранилища "+p.Id);
                BindEntry(root,p,world,controls,id,actor=>
                {
                    var state=world.campaign;
                    if(state.Done(id,1))return false;
                    if(!state.objectives.ContainsKey(id) && !CampaignOrders.Accept(state,actor,id,task,"order-advance:"+id))
                    {
                        Debug.LogWarning($"Не удалось выдать схему {id} участнику {actor.id} в {level} при входе в {p.Id}.");
                        return false;
                    }
                    state.objectives[id].Add(1);
                    return true;
                });
                return;
            }
            throw new FormatException("Нет входной зоны поручения "+id+" в "+level);
        }

        internal static void BindEntry(FactoryLevelRoot root,FactoryPlacedObject placement,WorldState world,
            TrialControls controls,string order,Func<ActorState,bool> enter)
        {
            float cell=(float)root.Prepared.Grid.Level.Cell;
            var rect=FactoryMechanismAdapter.AreaCells(placement.Room,placement.Source);
            var bounds=new Rect(root.Offset(placement.Room)+(Vector2)rect.min*cell,(Vector2)rect.size*cell);
            controls.OnVisitorEntry(root.Prepared.Level,bounds,actor=>
            {
                bool advance=!world.campaign.objectives.ContainsKey(order);
                bool changed=enter(actor);
                if(advance && world.campaign.objectives.ContainsKey(order))
                {
                    actor.revision++;
                    WorldChanges.Mark(world,actor);
                }
                return changed;
            });
        }
    }
}
