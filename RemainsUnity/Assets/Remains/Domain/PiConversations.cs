using System.Collections.Generic;

namespace Remains.Domain
{
    // GameData.npc, vse и NPC.check. Ранний и финальный разговоры
    // одного жителя используют разные записи в общем журнале.
    internal static class PiConversations
    {
        internal readonly struct Topic
        {
            internal readonly string Level,Npc,Dialogue,Gift;
            internal Topic(string level,string npc,string dialogue,string gift=null)
                =>(Level,Npc,Dialogue,Gift)=(level,npc,dialogue,gift);
        }
        internal static readonly Topic[] All=
        {
            new("pi","mentor","dialMen3"),
            new("pi","sc1","dialSc1","item:mod_trans"),
            new("pi","sc2","dialSc2"),
            new("pi","sc3","dialSc3"),
            new("pi","sc4","dialSc4"),
            new("grave","sc1","dialEnd_sc1"),
            new("grave","sc2","dialEnd_sc2"),
            new("grave","sc3","dialEnd_sc3"),
            new("grave","sc4","dialEnd_sc4","item:blackbook"),
            new("grave","calam_end","dialEnd_calam"),
            new("grave","velvet_end","dialEnd_velvet"),
            new("grave","observer_end","dialEnd_wat"),
            new("grave","steel_end","dialEnd_steel"),
            new("grave","askari_end","dialEnd_askari")
        };
        static readonly Dictionary<(string,string),string> contacts=new();
        static readonly Dictionary<string,Topic> topics=new();

        static PiConversations()
        {
            foreach(var topic in All)
            {
                contacts.Add((topic.Level,topic.Npc),topic.Dialogue);
                topics.Add(topic.Dialogue,topic);
            }
        }

        internal static string Dialogue(string level,string npc)=>
            contacts.TryGetValue((level,npc),out var dialogue)?dialogue:null;

        internal static bool Matches(string level,string dialogue)=>
            dialogue!=null && topics.TryGetValue(dialogue,out var topic) && topic.Level==level;

        // theend включается перед переходом на кладбище. Не добавляем пропущенные
        // dialSc в журнал прочитанного и не выдаём за них предметы задним числом.
        internal static bool AfterBattle(CampaignState state)=>state.conversations.Contains("dialFB9");

        internal static bool CanStart(CampaignState state,string level,string dialogue)=>Matches(level,dialogue) &&
            (level==MentorVisit.Level ? state.conversations.Contains(MentorVisit.Second) && !AfterBattle(state) :
                state.conversations.Contains(GraveOpening.Dialogue) && !state.conversations.Contains("dial_endgame"));

        // Только после принятого Finish, один предмет тому, кто завершил общий разговор.
        internal static void Grant(WorldState world,ActorState reader,string dialogue)
        {
            if(!topics.TryGetValue(dialogue,out var topic) || topic.Gift==null)return;
            InventoryStacks.Add(reader,SharedInventory.Create(topic.Gift,1));
            reader.revision++;
            WorldChanges.Mark(world,reader);
        }
    }
}
