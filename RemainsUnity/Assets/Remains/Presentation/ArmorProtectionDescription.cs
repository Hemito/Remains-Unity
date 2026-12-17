using System.Text;
using Remains.Content;
using Remains.Domain;

namespace Remains.Presentation
{
    public static class ArmorProtectionDescription
    {
        public static string For(string definition,int grade=0)
        {
            if(!ArmorProtectionCatalog.Current.TryGet(definition,out var profile)) return "";
            if(grade>0) profile=ArmorProtectionCatalog.Current.Get(ArmorProtectionCatalog.Key(definition,grade));
            var text=new StringBuilder(grade>0?"\n\n"+GameLocalization.Text("pip:level[0]/n[0]","Уровень",nameof(ArmorProtectionDescription))+" "+grade+"\n":Remains.Content.GameLocalization.UiText("source.ArmorProtectionDescription.5fbd94e18ebc1ea7", "\n\nЗащита при надевании · базовая ступень\n", "RemainsUnity/Assets/Remains/Presentation/ArmorProtectionDescription.cs"));
            text.Append(Remains.Content.GameLocalization.Format("source.ArmorProtectionDescription.ca49c8eaff8d6374", $"Поглощение физического урона: {profile.Physical:0.##}\nПоглощение энергетического урона: {profile.Energy:0.##}\n", "RemainsUnity/Assets/Remains/Presentation/ArmorProtectionDescription.cs"));
            text.Append(Remains.Content.GameLocalization.Format("source.ArmorProtectionDescription.d2db9cb19a006123", $"Шанс поглощения: {profile.Quality*100:0.#}%\n", "RemainsUnity/Assets/Remains/Presentation/ArmorProtectionDescription.cs"));
            if(profile.RadiationResistance>0)
                text.Append(GameLocalization.UiText("items.armor.radiation","Снижение дозы радиации",nameof(ArmorProtectionDescription)))
                    .Append($" · {profile.RadiationResistance*100:0.#}%\n");
            if(profile.OxygenUse<1)
                text.Append(GameLocalization.UiText("items.armor.oxygen","Снижение расхода кислорода",nameof(ArmorProtectionDescription)))
                    .Append($" · {(1-profile.OxygenUse)*100:0.#}%\n");
            foreach(var pair in profile.Resistances)
            {
                if(pair.Value==0) continue;
                text.Append(DamageTypes.Name(pair.Key)).Append(": ");
                text.Append(pair.Value>0?Remains.Content.GameLocalization.Format("source.ArmorProtectionDescription.55b739cfa2cd182a", $"сопротивление {pair.Value*100:0.#}%", "RemainsUnity/Assets/Remains/Presentation/ArmorProtectionDescription.cs"):Remains.Content.GameLocalization.Format("source.ArmorProtectionDescription.9bf2fd94c4aacf41", $"уязвимость {-pair.Value*100:0.#}%", "RemainsUnity/Assets/Remains/Presentation/ArmorProtectionDescription.cs")).Append('\n');
            }
            return text.ToString().TrimEnd();
        }
    }
}
