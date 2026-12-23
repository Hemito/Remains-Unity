using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PiConversationChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Беседа с жителем Стойла Пи. "+detail);
        }

        internal static void Visit(WorldState world,ActorState actor)
        {
            string level=actor.level;
            var state=world.campaign;
            var catalog=CampaignCatalog.Load();
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            var room=root.Prepared.Physics;
            var panels=FactoryContentSources.Security(world,level).Panels;
            var points=panels.Select(p=>new MechanismInteractionPoint(p)).ToArray();
            var start=actor.Position;
            int visits=0;
            string reward=level=="pi"?"item:mod_trans":"item:blackbook";
            int before=InventoryJournal.Count(actor,reward);
            foreach(var point in root.Objects.Where(p=>p.Source.Type=="remains:obj:npc"))
            {
                string npc=point.Source.Params["npc"];
                string id=PiConversations.Dialogue(level,npc);
                var panel=panels.SingleOrDefault(p=>p.id==point.Id);
                Check(id!=null && panel?.Dialogue==id && !panel.RequiresHold && CampaignCast.Portrait(npc)?.sprite,
                    level+" / "+npc+" / "+point.Id);
                Check(!PiConversations.CanStart(new CampaignState(),level,id),"Слишком рано "+id);
                actor.Position=Remains.Runtime.CharacterSelectionProbe.Approach(root,point,actor);
                FactoryContentSources.EnterCampaignArea(world,actor,levelTime:100);
                Check(!CampaignProgress.DialogueBusy(state,level),"Беседа началась от касания "+id);
                var choice=InteractionSelection.Select(world,actor,GameplayRuleSet.CreateDefault(),panel.area.center,
                    mechanismPoints:points,room:room);
                Check(choice.panel==panel,$"Выбор {npc} в {level} с {actor.Position}, цель {panel.area}, выбрано {choice.kind}");
                actor.Position+=Vector2.right*6;
                Check(!panel.BeginConversation(world,actor,room),"Разговор издалека "+id);
                actor.Position=Remains.Runtime.CharacterSelectionProbe.Approach(root,point,actor);
                Check(panel.BeginConversation(world,actor,room) && !panel.BeginConversation(world,actor,room) &&
                    CampaignProgress.Pending(state,level)==id,"Вызов "+id);
                var saved=StateJson.Copy(state);
                saved.Validate();
                Check(CampaignProgress.Finish(saved,level,id,catalog,out _) && !CampaignProgress.Finish(saved,level,id,catalog,out _),
                    "Подтверждение после загрузки "+id);
                Check(CampaignProgress.Finish(state,level,id,catalog,out int xp) && xp==0,"Завершение "+id);
                PiConversations.Grant(world,actor,id);
                Check(!panel.Available(world,actor,room) && !CampaignProgress.Finish(state,level,id,catalog,out _),"Повтор "+id);
                visits++;
            }
            actor.Position=start;
            Check(visits==(level=="pi"?5:9) && InventoryJournal.Count(actor,reward)==before+1,"Награда "+level+" / "+visits);
            var replay=StateJson.Copy(state);
            replay.Validate();
            Check(PiConversations.All.Where(x=>x.Level==level).All(x=>replay.conversations.Contains(x.Dialogue)),
                "Журнал после загрузки "+level);
            Debug.Log($"PiConversationChecks PASS {level}, бесед {visits}, получено {reward}");
        }
    }
}
