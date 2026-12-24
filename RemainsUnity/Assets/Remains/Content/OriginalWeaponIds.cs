using System;

namespace Remains.Content
{
    // The port's weapon for an original weapon and grade: the hand-made ones keep their own IDs for grade 0 (pistol is
    // p10mm, energy lasp, spear, grenade), every other is its formal item ID (FirearmAuthoring: weapon:<id>:grade:<n>).
    public static class OriginalWeaponIds
    {
        public static string HandMade(string id,int grade)=>grade==0?id switch {"p10mm"=>"pistol","lasp"=>"energy","spear"=>"spear","grenade"=>"grenade",_=>null}:null;
        // The source also exposes this handheld weapon as a stackable item.
        public static string HandMadeItem(string key)=>key=="item:grenade"?"grenade":null;
        public static string Runtime(string id,int grade)=>HandMade(id,grade)??$"weapon:{id}:grade:{grade}";

        public static string SourceId(string runtimeId)
        {
            if(string.IsNullOrEmpty(runtimeId)) return null;
            if(runtimeId=="pistol") return "p10mm";
            if(runtimeId=="energy") return "lasp";
            const string prefix="weapon:", gradeSeparator=":grade:";
            if(!runtimeId.StartsWith(prefix,StringComparison.Ordinal)) return runtimeId;
            int grade=runtimeId.LastIndexOf(gradeSeparator,StringComparison.Ordinal);
            return grade>prefix.Length ? runtimeId.Substring(prefix.Length,grade-prefix.Length) : runtimeId.Substring(prefix.Length);
        }
    }
}
