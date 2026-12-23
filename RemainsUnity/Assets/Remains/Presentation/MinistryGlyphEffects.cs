using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Presentation
{
    // Only the authoritative campaign marks drive these views. No hits are emitted by the animation.
    public sealed class MinistryGlyphEffects : MonoBehaviour
    {
        string level;
        sealed class Entry
        {
            public string id;
            public double start;
            public MinistryGlyphView view;
            public WorldVisualOrderBinding binding;
        }
        readonly List<Entry> active=new();
        CoopSession session;
        MinistryGlyphView prefab;
        WorldVisualOrderTable orders;
        string worldId;

        public void Initialize(CoopSession value,WorldVisualOrderTable orderTable)
        {
            session=value;
            orders=orderTable??throw new ArgumentNullException(nameof(orderTable));
            session.Changed+=Refresh;
        }

        void Refresh()
        {
            var world=session.World;
            string current=session.LocalActor?.level;
            var fight=MinistryFight.At(current);
            var state=fight!=null && world?.campaign!=null &&
                (fight==MinistryFight.Story || world.trials?.ContainsKey(current)==true)?fight.Glyphs(world):null;
            for(int i=active.Count-1;i>=0;i--)
            {
                var old=active[i];
                if(state!=null && current==level && worldId==world.worldId && state.marks.Exists(m=>m.id==old.id && m.start==old.start))continue;
                old.binding.Unbind();
                Destroy(old.view.gameObject);
                active.RemoveAt(i);
            }
            if(state==null || state.marks.Count==0)return;
            worldId=world.worldId;level=current;
            if(!prefab)
            {
                prefab=GameAssets.Load<MinistryGlyphView>(MinistryGlyphView.Asset);
                if(!prefab)throw new InvalidOperationException("Не найден знак Мчави "+MinistryGlyphView.Asset);
                prefab.Validate();
            }
            foreach(var mark in state.marks)
            {
                if(active.Exists(e=>e.id==mark.id))continue;
                var view=Instantiate(prefab,transform);
                view.image.enabled=false;
                view.transform.position=new Vector3(mark.x,mark.y,0);
                var binding=view.gameObject.AddComponent<WorldVisualOrderBinding>();
                binding.Initialize(orders,WorldVisualKind.Effect,mark.id,null,view.image,level);
                active.Add(new Entry{id=mark.id,start=mark.start,view=view,binding=binding});
            }
        }

        void Update()
        {
            if(active.Count==0 || !session.LevelTime.HasLocal(level))return;
            double now=session.LevelTime.ReadLocal(level);
            foreach(var entry in active)entry.view.Draw(now-entry.start);
        }

        void OnDestroy(){if(session)session.Changed-=Refresh;}
    }
}
