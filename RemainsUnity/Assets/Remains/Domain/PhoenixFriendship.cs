using System;
using System.Collections.Generic;
using System.IO;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // One world quest. The perch identities survive room unloads and host recovery.
    [Serializable]
    public sealed class PhoenixFriendship
    {
        public const string Id="tamePhoenix",Greeting="dialTamePhoenix",WhistleLesson="dialTakeWhistle";
        public const string Cookie="item:radcookie",Whistle="item:whistle",Prefix="phoenix:";
        public const int Required=5;
        public List<string> fed=new();
        public string friend;
        public int whistleRevision;
        public bool recalled;
        public double cooldown;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public PhoenixCombat combat;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public PhoenixHealth health;

        internal static void Validate(CampaignCatalog data,CampaignCatalog.Quest task)
        {
            if(!task.side || task.steps.Length!=2 || task.steps[0] is not {number:1,collect:"tame_ph",count:Required} ||
                task.steps[1].number!=2 || task.xp!=10000 || task.rewards?.Length!=1 ||
                task.rewards[0] is not {key:Whistle,count:1} || !data.conversations.ContainsKey(Greeting) ||
                !data.conversations.ContainsKey(WhistleLesson) || data.phoenixPerches is not {Count:>0})
                throw new InvalidDataException("Проверьте этапы знакомства с жар-фениксом.");
            var items=ExportedContentCatalog.Load();
            items.Require(Cookie);
            items.Require(Whistle);
        }

        internal static void Validate(CampaignState state)
        {
            var progress=state.phoenix;
            progress?.combat?.Validate(progress.friend);
            progress?.health?.Validate(progress);
            bool met=state.objectives.ContainsKey(Id);
            bool full=progress?.fed?.Count==Required;
            bool done=state.completed.Contains(Id);
            if(progress!=null && (!double.IsFinite(progress.cooldown) || progress.cooldown<0 ||
                progress.cooldown>PhoenixCompanion.CallDelay || progress.whistleRevision<0 ||
                progress.recalled!=(progress.whistleRevision%2==1) ||
                !done && (progress.whistleRevision!=0 || progress.cooldown!=0)))
                throw new InvalidDataException("Повреждено состояние свистка жар-феникса.");
            if(met!=(progress!=null) || progress!=null && (progress.fed==null || progress.fed.Count>Required ||
                progress.fed.Exists(key=>string.IsNullOrEmpty(key) || !key.StartsWith(Prefix,StringComparison.Ordinal)) ||
                new HashSet<string>(progress.fed).Count!=progress.fed.Count) ||
                full!=state.Done(Id,1) || done!=state.Done(Id,2) || done!=state.conversations.Contains(Greeting) ||
                done!=!string.IsNullOrEmpty(progress?.friend) || done && !full ||
                (full && !done)!=state.pending.ContainsValue(Greeting) ||
                done!=(state.pending.ContainsValue(WhistleLesson) || state.conversations.Contains(WhistleLesson)))
                throw new InvalidDataException("Повреждён прогресс приручения жар-феникса.");
        }

        internal static bool Visible(WorldState world,FactoryPanel panel)
        {
            var state=world.campaign;
            if(state==null || state.phoenix?.fed.Count>=Required || state.phoenix?.fed.Contains(panel.id)==true)return false;
            var perch=panel.perch;
            var support=world.PerchSupport(perch.id,perch.container);
            return support!=null && !support.held && support.level==panel.level &&
                (support.Position+Vector2.up*(support.height-support.anchorHeight+.02f)-perch.feet).sqrMagnitude<.0025f;
        }

        internal static bool Feed(WorldState world,ActorState player,FactoryPanel panel,RoomLayout room,out bool accepted)
        {
            accepted=false;
            if(panel.kind!=PanelKind.Phoenix || !player.player || !panel.Available(world,player,room))return false;
            var state=world.campaign;
            if(state.phoenix==null)
            {
                state.phoenix=new PhoenixFriendship();
                state.objectives.Add(Id,new());
            }
            if(!InventoryJournal.Consume(player,Cookie,1))return true;
            accepted=true;
            player.revision++;
            WorldChanges.Mark(world,player);
            state.phoenix.fed.Add(panel.id);
            if(state.phoenix.fed.Count==Required)
            {
                state.objectives[Id].Add(1);
                state.pending.Add(panel.level,Greeting);
            }
            return true;
        }

        internal static bool Befriend(CampaignState state,string level,ActorState player,CampaignCatalog data,out int xp)
        {
            xp=0;
            if(state?.phoenix?.fed.Count!=Required || state.completed.Contains(Id) ||
                !state.pending.TryGetValue(level,out var line) || line!=Greeting ||
                !player.player || player.down || player.level!=level || !player.connected || player.health<=0)return false;
            var task=data.quests[Id];
            var gift=task.rewards[0];
            InventoryStacks.Add(player,SharedInventory.Create(gift.key,gift.count));
            player.revision++;
            state.phoenix.friend=player.id;
            PhoenixHealth.Call(state.phoenix,player);
            state.phoenix.cooldown=PhoenixCompanion.CallDelay;
            state.objectives[Id].Add(2);
            state.completed.Add(Id);
            state.conversations.Add(Greeting);
            state.pending[level]=WhistleLesson;
            xp=task.xp;
            return true;
        }
    }
}
