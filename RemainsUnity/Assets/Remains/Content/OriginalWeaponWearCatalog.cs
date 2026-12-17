using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;

namespace Remains.Content
{
    public sealed class OriginalWeaponWearCatalog
    {
        private readonly ExportedContentCatalog source;
        private readonly Dictionary<(string weapon,string ammo),WeaponWear?> profiles=new();

        public OriginalWeaponWearCatalog(ExportedContentCatalog source)
        {
            this.source=source ?? throw new ArgumentNullException(nameof(source));
        }

        public WeaponWear? Find(string weapon,string ammo)
        {
            var key=(weapon,ammo);
            if(!profiles.TryGetValue(key,out var profile))
            {
                profile=Read(weapon,ammo);
                profiles.Add(key,profile);
            }
            return profile;
        }

        private WeaponWear? Read(string weapon,string ammo)
        {
            if(!source.TryItem("weapon:"+OriginalWeaponIds.SourceId(weapon),out var entry)) return null;
            var xml=XElement.Parse(entry.rawXml);
            if((int?)xml.Attribute("tip") is not (1 or 2 or 3)) return null;

            var characteristics=xml.Elements("char").ToArray();
            const string gradeMarker=":grade:";
            int marker=weapon.LastIndexOf(gradeMarker,StringComparison.Ordinal);
            int grade=marker<0?0:int.Parse(weapon.Substring(marker+gradeMarker.Length),CultureInfo.InvariantCulture);
            var gradeHealth=(int?)characteristics.ElementAtOrDefault(grade)?.Attribute("maxhp");
            int maximumHealth=gradeHealth ?? (int?)characteristics.FirstOrDefault()?.Attribute("maxhp") ?? 100;
            int ammoWear=0;
            if(!string.IsNullOrEmpty(ammo) && source.TryItem(ammo,out var ammoEntry))
                ammoWear=(int?)XElement.Parse(ammoEntry.rawXml).Attribute("det") ?? 0;
            double repairEfficiency=(double?)xml.Element("com")?.Attribute("rep") ?? 1;
            return new WeaponWear(maximumHealth,ammoWear,repairEfficiency);
        }
    }
}
