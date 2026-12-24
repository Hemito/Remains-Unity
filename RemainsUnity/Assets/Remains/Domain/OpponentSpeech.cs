using System;

namespace Remains.Domain
{
    // Stable event numbers. Each observer resolves the variant against their own language.
    internal enum SpeechCue : byte
    {
        None=0, Idle=1, Attack=2, Fire=3, Explosion=4, Heard=5, Search=6, Clear=7,
        Mistake=8, Wounded=9, Hit=10, Death=11, Held=12, Grenade=13, LevitatedObject=14
    }

    internal static class OpponentSpeech
    {
        // Unit.vis.replic, including inherited values. Use the catalog source ID without the equipment suffix.
        internal static string Voice(string id)=>id switch
        {
            "raider1" or "raider2" or "raider3" or "raider4" or "raider5" or "raider6" or "raider7" or "raider8" or "raider9"
                or "slaver1" or "slaver2" or "slaver3" or "slaver4" or "slaver5" or "slaver6"=>"raider",
            "merc1" or "merc2" or "merc3" or "merc4" or "merc5"=>"merc",
            "ranger1" or "ranger2" or "ranger3"=>"ranger",
            "encl1" or "encl2" or "encl3" or "encl4"=>"encl",
            "protect1"=>"protect","gutsy1"=>"gutsy","bossultra" or "bossdron"=>"sentinel",
            "robobrain" or "protect" or "gutsy" or "eqd" or "sentinel"=>id,
            _=>null
        };

        // Group order in Remains.Original is local to the voice. The additional Ukrainian
        // lines are appended to their groups in the shared table, including the two flagged ones.
        internal static (int group,int count) Group(string voice,SpeechCue cue,string language)
        {
            bool uk=language=="uk";
            return (voice,cue) switch
            {
                ("raider",SpeechCue.Idle)=>(0,uk?26:25),
                ("raider",SpeechCue.Attack)=>(1,26),
                ("raider",SpeechCue.Fire)=>(2,8),
                ("raider",SpeechCue.Explosion)=>(3,8),
                ("raider",SpeechCue.Heard)=>(4,13),
                ("raider",SpeechCue.Search)=>(5,15),
                ("raider",SpeechCue.Clear)=>(6,8),
                ("raider",SpeechCue.Mistake)=>(7,7),
                ("raider",SpeechCue.Wounded)=>(8,4),
                ("raider",SpeechCue.Hit)=>(9,7),
                ("raider",SpeechCue.Death)=>(10,5),
                ("raider",SpeechCue.Held)=>(11,4),
                ("raider",SpeechCue.Grenade)=>(12,4),
                ("raider",SpeechCue.LevitatedObject)=>(13,6),
                ("merc",SpeechCue.Idle)=>(0,uk?26:25),
                ("merc",SpeechCue.Attack)=>(1,20),
                ("merc",SpeechCue.Heard)=>(2,12),
                ("merc",SpeechCue.Search)=>(3,12),
                ("merc",SpeechCue.Clear)=>(4,8),
                ("merc",SpeechCue.Mistake)=>(5,7),
                ("merc",SpeechCue.Wounded)=>(6,4),
                ("merc",SpeechCue.Hit)=>(7,8),
                ("merc",SpeechCue.Death)=>(8,8),
                ("merc",SpeechCue.Grenade)=>(9,4),
                ("merc",SpeechCue.LevitatedObject)=>(10,6),
                ("ranger",SpeechCue.Idle)=>(0,24),
                ("ranger",SpeechCue.Attack)=>(1,15),
                ("ranger",SpeechCue.Heard)=>(2,11),
                ("ranger",SpeechCue.Search)=>(3,5),
                ("ranger",SpeechCue.Clear)=>(4,5),
                ("ranger",SpeechCue.Mistake)=>(5,uk?7:6),
                ("ranger",SpeechCue.Wounded)=>(6,5),
                ("ranger",SpeechCue.Hit)=>(7,8),
                ("ranger",SpeechCue.Death)=>(8,8),
                ("encl",SpeechCue.Idle)=>(0,21),
                ("encl",SpeechCue.Attack)=>(1,14),
                ("encl",SpeechCue.Heard)=>(2,11),
                ("encl",SpeechCue.Search)=>(3,5),
                ("encl",SpeechCue.Clear)=>(4,5),
                ("encl",SpeechCue.Mistake)=>(5,6),
                ("encl",SpeechCue.Wounded)=>(6,5),
                ("encl",SpeechCue.Hit)=>(7,8),
                ("encl",SpeechCue.Death)=>(8,8),
                ("robobrain",SpeechCue.Idle)=>(0,25),
                ("robobrain",SpeechCue.Attack)=>(1,15),
                ("robobrain",SpeechCue.Heard)=>(2,4),
                ("robobrain",SpeechCue.Search)=>(3,12),
                ("robobrain",SpeechCue.Clear)=>(4,8),
                ("robobrain",SpeechCue.Hit)=>(5,7),
                ("robobrain",SpeechCue.Death)=>(6,10),
                ("robobrain",SpeechCue.Held)=>(7,4),
                ("protect",SpeechCue.Idle)=>(0,23),
                ("protect",SpeechCue.Attack)=>(1,16),
                ("protect",SpeechCue.Heard)=>(2,3),
                ("protect",SpeechCue.Search)=>(3,5),
                ("protect",SpeechCue.Clear)=>(4,7),
                ("protect",SpeechCue.Hit)=>(5,5),
                ("protect",SpeechCue.Death)=>(6,6),
                ("protect",SpeechCue.Held)=>(7,4),
                ("gutsy",SpeechCue.Idle)=>(0,20),
                ("gutsy",SpeechCue.Attack)=>(1,uk?17:16),
                ("gutsy",SpeechCue.Heard)=>(2,4),
                ("gutsy",SpeechCue.Search)=>(3,8),
                ("gutsy",SpeechCue.Clear)=>(4,uk?9:8),
                ("gutsy",SpeechCue.Hit)=>(5,uk?10:9),
                ("gutsy",SpeechCue.Death)=>(6,8),
                ("gutsy",SpeechCue.Held)=>(7,uk?5:4),
                ("eqd",SpeechCue.Attack)=>(0,9),
                ("eqd",SpeechCue.Heard)=>(1,uk?4:3),
                ("eqd",SpeechCue.Search)=>(2,6),
                ("eqd",SpeechCue.Clear)=>(3,4),
                ("eqd",SpeechCue.Hit)=>(4,5),
                ("eqd",SpeechCue.Death)=>(5,6),
                ("eqd",SpeechCue.Held)=>(6,4),
                ("sentinel",SpeechCue.Idle)=>(0,14),
                ("sentinel",SpeechCue.Attack)=>(1,17),
                ("sentinel",SpeechCue.Heard)=>(2,3),
                ("sentinel",SpeechCue.Search)=>(3,5),
                ("sentinel",SpeechCue.Clear)=>(4,5),
                ("sentinel",SpeechCue.Hit)=>(5,5),
                ("sentinel",SpeechCue.Death)=>(6,5),
                _=>(-1,0)
            };
        }

        // Res.repText suppresses a marked draw without selecting a replacement.
        internal static bool Filtered(string voice,SpeechCue cue,int index,string language)
        {
            bool eastern=language is "ru" or "uk" or "pl";
            bool chinese=language is "zh-Hans" or "zh-Hant";
            if(voice=="merc")return cue switch
            {
                SpeechCue.Idle=>language=="uk"?index==25:language!="ru" && index==17,
                SpeechCue.LevitatedObject=>!chinese && !eastern && index==3,
                _=>false
            };
            if(voice=="gutsy")return language=="pl" && cue==SpeechCue.Search && index==4;
            if(voice!="raider")return false;
            if(cue==SpeechCue.LevitatedObject)return index is 4 or 5;
            if(chinese)return false;
            return cue switch
            {
                SpeechCue.Idle=>eastern ? index is 7 or 8 or >=11 and <=15 or 17 || language=="uk" && index==25 : index==15,
                SpeechCue.Attack=>eastern ? index is 10 or 11 or 18 or 24 || language=="uk" && index==9 : index is 19 or 24,
                SpeechCue.Heard=>index is 5 or 8,
                SpeechCue.Search=>index is 3 or 9,
                SpeechCue.Clear=>eastern ? index is 1 or 2 : index is 0 or 2 or 6,
                SpeechCue.Wounded or SpeechCue.Death=>language!="ja" && index==1,
                SpeechCue.Hit or SpeechCue.Held=>index==0,
                SpeechCue.Grenade=>eastern && index==3,
                _=>false
            };
        }

        internal static string Key(string voice,int group,int index)=>$"replic[0]/rep:{voice}[{group}]/r[{index}]";

        internal static string Format(string text,string id,string viewer)
        {
            int start=text.IndexOf('#');
            if(start>=0)
            {
                int bar=text.IndexOf('|',start+1),end=text.IndexOf('#',start+1);
                if(bar<=start || end<=bar)throw new FormatException("Неверная разметка пола в реплике "+id);
                bool female=id is "raider1" or "raider2" or "raider5" or "raider6" or "raider9" or "slaver1" or "slaver3" or "merc1" or "merc4";
                string variant=female?text.Substring(bar+1,end-bar-1):text.Substring(start+1,bar-start-1);
                text=text.Substring(0,start)+variant+text.Substring(end+1);
            }
            return text.Replace("@lp",viewer);
        }
    }
}
