using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Presentation
{
    public sealed class DoorView : MonoBehaviour
    {
        [SerializeField,InspectorName("Определение двери")] private DoorAsset definition;
        [SerializeField,InspectorName("Изображение")] private SpriteRenderer artwork;
        private EnvironmentSprite style;
        private string closedKey,openedKey,brokenKey;
        public DoorAsset Definition=>definition;
        public SpriteRenderer Artwork=>artwork;
        public SortingGroup Sorting {get;private set;}
        public WorldVisualOrderBinding Depth {get;private set;}
        public void BindOrder(WorldVisualOrderTable orders,string id)
        {
            Sorting=GetComponent<SortingGroup>();if(Sorting==null) Sorting=gameObject.AddComponent<SortingGroup>();
            artwork.gameObject.layer=ExplorationMemory.SceneryLayer;
            artwork.sortingOrder=0;
            BindEnvironment();
            Depth=gameObject.AddComponent<WorldVisualOrderBinding>();Depth.Initialize(orders,WorldVisualKind.Door,id,Sorting);
        }
        // Bind runtime instances only. Editor configuration still authors the original sprites.
        public void BindEnvironment()
        {
            if(style!=null) throw new InvalidOperationException("Повторная привязка оформления двери "+name);
            string id=definition.Id switch
            {
                "office-window1" or "office-septum" or "office-door1" or "office-door1a" or "office-door1b" or "office-hatch1"
                    => definition.Id.Substring("office-".Length),
                "warehouse-metal-door"=>"door2",
                _=>definition.Id
            };
            string prefix="object:"+id+":";
            closedKey=prefix+"1";openedKey=prefix+"2";brokenKey=prefix+"3";
            if(!EnvironmentGraphics.Supports(closedKey) && !EnvironmentGraphics.Supports(openedKey) &&
                !EnvironmentGraphics.Supports(brokenKey)) return;
            style=gameObject.AddComponent<EnvironmentSprite>();
            style.Bind(closedKey,artwork);
        }
        public void Configure(DoorAsset asset,SpriteRenderer renderer) {definition=asset;artwork=renderer;Show(false);}
        // No local toggle or pivot correction: every state keeps its authored registration.
        public void Show(bool open)=>Show(open,false);
        public void Show(DoorState state)
        {
            if(state==null) throw new ArgumentNullException(nameof(state));
            state.Validate();
            if(definition==null || state.definition!=definition.Id) throw new InvalidOperationException($"Проём {name}: state={state.id}/{state.definition}, view={definition?.Id ?? "<null>"}.");
            Show(state.open,state.Destroyed);
        }
        public void Show(bool open,bool destroyed)
        {
            if(definition==null || artwork==null) throw new InvalidOperationException($"Проём {name}: отсутствует определение или рендерер.");
            definition.Validate();
            if(destroyed && (definition.MaxHealth<=0 || definition.Destroyed==null))
                throw new InvalidOperationException($"Проём {name}, type={definition.Id}: состояние разрушено, но определение не поддерживает разрушение.");
            artwork.sprite=destroyed?definition.Destroyed:open?definition.Opened:definition.Closed;
            style?.SetFrame(destroyed?brokenKey:open?openedKey:closedKey);
        }
    }
}
