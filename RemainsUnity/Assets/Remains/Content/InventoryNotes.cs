using System.Collections.Generic;
using System.Text;

namespace Remains.Content
{
    // One entry per physical note. The journal only shows documents actually held by this player.
    public static class InventoryNotes
    {
        private static readonly Dictionary<string,(string text,int pages)> sources=new()
        {
            ["item:sl_note1"]=("slNote1",1),["item:sl_note2"]=("slNote2",6),
            ["item:merc_note1"]=("mercNote1",1),["item:lp_item"]=("roomLPbook",2),
            [ProgressionCatalog.Diary]=("diaryText",7)
        };

        public static string Key(string id)=>id switch
        {
            "sl_note1" or "sl_note2" or "merc_note1" or "lp_item"=>"item:"+id,
            "diary"=>ProgressionCatalog.Diary,
            _=>id!=null && sources.ContainsKey(id)?id:null
        };

        public static IEnumerable<string> Pages(string id)
        {
            var entry=sources[id];
            for(int i=0;i<entry.pages;i++) yield return $"txt:{entry.text}[0]/n[0]/r[{i}]";
        }

        public static string Read(string id)
        {
            var result=new StringBuilder();
            foreach(string page in Pages(id))
            {
                if(result.Length>0)result.Append("\n\n");
                result.Append(GameLocalization.DialogueVariant(GameLocalization.Text(page,"",nameof(InventoryNotes))).Trim());
            }
            return result.ToString();
        }
    }
}
