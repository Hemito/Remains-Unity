using System.Linq;
using System.Xml.Linq;

namespace Remains.Content
{
    internal static class DescriptionVariables
    {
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
