using System.Collections.Generic;
using System.Globalization;
using Remains.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed class VisitedFactoryButtons
    {
        private readonly WorldMapView view;
        private readonly List<int> indices=new();
        private readonly Text[] captions;
        private int page;
        private int? selected;
        private int PageSize=>view.Visited.Length;

        public VisitedFactoryButtons(WorldMapView view)
        {
            this.view=view;
            captions=new Text[PageSize];
            for(int i=0;i<PageSize;i++)
            {
                int slot=i;
                captions[i]=view.Visited[i].GetComponentInChildren<Text>(true);
                view.Visited[i].onClick.AddListener(()=>
                {
                    int offset=page*PageSize+slot;
                    if(offset<indices.Count) view.Index.text=indices[offset].ToString(CultureInfo.InvariantCulture);
                });
            }
            view.Earlier.onClick.AddListener(()=>{if(page>0) {page--;Draw();}});
            view.Later.onClick.AddListener(()=>{if((page+1)*PageSize<indices.Count) {page++;Draw();}});
        }

        public void Refresh(WorldState world,bool show,int? index)
        {
            bool visible=show && world!=null;
            if(visible && (world.worldId!=worldId || world.branchId!=branchId || !SameLevels(world)))
            {
                worldId=world.worldId;branchId=world.branchId;
                levels.Clear();indices.Clear();
                foreach(var factory in world.factories)
                {
                    levels.Add(factory.level);
                    if(WorldFactories.TryIndex(factory.level,out int number)) indices.Add(number);
                }
                indices.Sort();
                page=0;selected=null;
            }
            visible &= indices.Count>0;
            view.VisitedLabel.gameObject.SetActive(visible);
            view.Description.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,visible?246:320);
            if(!visible)
            {
                foreach(var button in view.Visited) button.gameObject.SetActive(false);
                view.Earlier.gameObject.SetActive(false);view.Later.gameObject.SetActive(false);
                selected=null;page=0;
                return;
            }
            if(index!=selected && index.HasValue)
            {
                int offset=indices.BinarySearch(index.Value);
                if(offset>=0)page=offset/PageSize;
            }
            selected=index;
            Draw();
        }

        private string worldId,branchId;
        private readonly List<string> levels=new();
        private bool SameLevels(WorldState world)
        {
            if(levels.Count!=world.factories.Count)return false;
            for(int i=0;i<levels.Count;i++)if(levels[i]!=world.factories[i].level)return false;
            return true;
        }

        private void Draw()
        {
            view.Earlier.gameObject.SetActive(indices.Count>PageSize);
            view.Later.gameObject.SetActive(indices.Count>PageSize);
            view.Earlier.interactable=page>0;
            view.Later.interactable=(page+1)*PageSize<indices.Count;
            for(int i=0;i<PageSize;i++)
            {
                int offset=page*PageSize+i;
                var button=view.Visited[i];
                button.gameObject.SetActive(offset<indices.Count);
                if(offset>=indices.Count)continue;
                int number=indices[offset];
                captions[i].text=number.ToString(CultureInfo.InvariantCulture).Replace('-','−');
                OriginalButtonStyle.SetSelected(button,number==selected);
            }
        }
    }
}
