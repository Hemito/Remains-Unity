using Remains.Gameplay;
using Remains.Domain;
using System.Linq;
using System.Xml.Linq;

namespace Remains.Content
{
    internal static class DescriptionVariables
    {
        // References in the 1.04 descriptions denote actions. Unity bindings can differ from AIR.
        public static string Controls(string id,string text,KeyboardBindings keys)
        {
            if(!text.Contains('@'))return text;
            string Key(PlayerBinding action)=>"["+keys.Label(action)+"]";
            return id switch
            {
                "grenader"=>text.Replace("@1",Key(PlayerBinding.Sprint)),
                "telethrow"=>text.Replace("@1",Key(PlayerBinding.Interact)),
                "selflevit"=>text.Replace("@1",Key(PlayerBinding.Jump)).Replace("@2",Key(PlayerBinding.Up))
                    .Replace("@3",Key(PlayerBinding.Left)).Replace("@4",Key(PlayerBinding.Down)).Replace("@5",Key(PlayerBinding.Right)),
                "spell_port"=>text.Replace("@1",Key(PlayerBinding.Teleport)).Replace("@2",Key(PlayerBinding.Telekinesis)),
                RatForm.Effect or "lockpick_al"=>text.Replace("@1",Key(PlayerBinding.Strike)),
                "science_al"=>text.Replace("@1",Key(PlayerBinding.Defend)),
                "tele_al"=>text.Replace("@1",Key(PlayerBinding.Sprint)),
                _=>text
            };
        }

        public static string[][] Read(XElement node) => node.Elements("textvar").Select(variation =>
            Enumerable.Range(1,5).Select(index => (string)variation.Attribute("s"+index)).ToArray()).ToArray();

        public static string Format(string[][] variants,int rank,string description)
        {
            if(variants.Length==0)return description;
            // In 1.04 a single textvar also describes the unranked and shared variants.
            var variables=variants[rank>1 && rank<=variants.Length?rank-1:0];
            for(int i=0;i<variables.Length;i++)
                if(!string.IsNullOrEmpty(variables[i]))
                    description=description.Replace("#"+(i+1),variables[i]);
            return description;
        }
    }
}
