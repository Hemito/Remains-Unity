using System;
using UnityEngine;
using UnityEngine.UI;
using Remains.Content;
using Remains.Domain;

namespace Remains.Presentation
{
    public sealed class SessionHudView : MonoBehaviour
    {
        [InspectorName("Локация и участники")] public Text Status;
        [InspectorName("Открыть инвентарь")] public Button Inventory;
        [InspectorName("Открыть меню")] public Button Menu;
        public static int CountPlayers(System.Collections.Generic.IReadOnlyList<ActorState> members)
        {
            int count=0;
            for(int i=0;i<members.Count;i++)if(members[i].player && members[i].connected)count++;
            return count;
        }
        private static string LocationName(string level)
        {
            const string context="RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs";
            if(level=="hub")return GameLocalization.UiText("source.PrototypeHud.70b8b44383ce58d2","Хаб",context);
            string parent=WorldFactories.ParentLevel(level);
            if(WorldFactories.IsRegion(parent))return WorldMapPanel.RegionName(parent);
            if(WorldFactories.TryIndex(parent,out int index))
                return index==0?GameLocalization.UiText("source.PrototypeHud.370a5e5ed684c358","Завод 0",context):
                    WorldMapPanel.FactoryName(index);
            Debug.LogWarning($"HUD: нет названия локации level={level}, parent={parent}. Показан ID.");
            return level;
        }
        public void ShowLocation(string level,int players,string trialTitle,string counter)
        {
            Status.resizeTextForBestFit=true;
            Status.resizeTextMaxSize=Status.fontSize;
            Status.text=trialTitle!=null?trialTitle+" · "+counter:
                GameLocalization.Format("source.PrototypeHud.f2c1783cc15c49a3",$"{LocationName(level)} · игроков: {players}",
                    "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs");
        }
        public void Validate()
        {
            if(Status==null || Inventory==null || Menu==null)
                throw new InvalidOperationException("Панель сессии: не назначены текст состояния или кнопки.");
            foreach(var button in new[]{Inventory,Menu})
                if(button.GetComponent<Image>()?.sprite==null)
                    throw new InvalidOperationException($"Панель сессии: у кнопки {button.name} отсутствует сохранённая графика.");
        }
        public static SessionHudView Create(Transform parent)
        {
            var prefab=GameAssets.Load<SessionHudView>("Presentation/SessionHud");
            if(prefab==null) throw new InvalidOperationException("Нет префаба панели сессии Presentation/SessionHud.");
            prefab.Validate();return Instantiate(prefab,parent,false);
        }
    }
}
