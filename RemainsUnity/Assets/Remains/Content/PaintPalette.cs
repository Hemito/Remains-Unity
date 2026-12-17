using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;

namespace Remains.Content
{
    // An inventory entry determines the ink. Never trust a colour sent by a client.
    public sealed class PaintPalette
    {
        public string Id {get;}
        public int Rgb {get;}
        private static readonly Dictionary<string,PaintPalette> colors=new(StringComparer.Ordinal);

        private PaintPalette(ExportedItemEntry entry)
        {
            Id=entry.key;
            string value=(string)XElement.Parse(entry.rawXml).Attribute("paint");
            if(value?.Length!=8 || !value.StartsWith("0x",StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(value.Substring(2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out int rgb))
                throw new InvalidOperationException($"Некорректный цвет краски {Id}, paint={value}.");
            Rgb=rgb;
        }

        public static PaintPalette Find(string id)
        {
            if(string.IsNullOrEmpty(id) || !(id.StartsWith("p_",StringComparison.Ordinal) ||
                id.StartsWith("item:p_",StringComparison.Ordinal)))return null;
            if(colors.TryGetValue(id,out var color))return color;
            if(!ExportedContentCatalog.Load().TryItem(id,out var entry) || entry.ItemType!="paint")return null;
            if(!colors.TryGetValue(entry.key,out color))colors.Add(entry.key,color=new PaintPalette(entry));
            return colors[id]=color;
        }
    }
}
