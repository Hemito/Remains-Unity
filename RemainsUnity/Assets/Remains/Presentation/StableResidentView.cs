using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    internal sealed class StableResidentView : MonoBehaviour
    {
        internal const string Resource="Presentation/StableResident";
        [SerializeField,InspectorName("Облик жителя")] SpriteRenderer body;
        [SerializeField,InspectorName("Кадры жителей")] Sprite[] frames;

        [SerializeField,InspectorName("Реплика")] Text caption;
        private StableResidentSpeech.Clock clock;
        private Func<double> random;
        private bool child;
        private long until;

        private void OnEnable()
        {
            if(clock==null)return;
            LanguageChanged();
            GameLocalization.Changed+=LanguageChanged;
        }
        private void OnDisable()=>GameLocalization.Changed-=LanguageChanged;
        private void LanguageChanged()
        {
            Hide();
            caption.font=LocalizationFonts.ForLanguage(GameLocalization.CurrentLanguage);
        }
        internal void Hide()
        {
            until=0;
            caption.gameObject.SetActive(false);
        }
        internal void Observe(ActorState viewer,RoomLayout layout,long tick)
        {
            if(!isActiveAndEnabled)return;
            if(until!=0 && tick>=until)Hide();
            Vector2 point=transform.position;
            if(!clock.TrySpeak(tick,viewer.Position-point,out bool greeting))return;
            string language=GameLocalization.CurrentLanguage;
            int number=(int)(random()*StableResidentSpeech.Count(child,greeting,language));
            if(StableResidentSpeech.Filtered(child,greeting,number,language) ||
                !RoomVisibility.Clear(layout,viewer.Position+Vector2.up,point+Vector2.up))return;
            string key=StableResidentSpeech.Key(child,greeting,number);
            caption.text=CampaignText.Read(key).Replace("@lp",viewer.character);
            caption.gameObject.SetActive(true);
            until=tick+120;
        }

        internal Text CloneCaption(Transform parent)
        {
            // Clone only the world canvas. A combat line never enters exploration memory.
            var anchor=Instantiate(caption.transform.parent,parent,false);
            var label=anchor.GetComponentInChildren<Text>(true);
            if(!label || label.supportRichText || !anchor.GetComponent<Canvas>())
                throw new InvalidOperationException("Неверный шаблон реплики "+Resource);
            anchor.gameObject.layer=label.gameObject.layer=0;
            label.gameObject.SetActive(false);
            return label;
        }

        internal void Validate()
        {
            if(!caption || !caption.font || caption.supportRichText || !body || body.sharedMaterial==null || frames?.Length!=StableResidents.Frames)
                throw new InvalidOperationException("Не настроен префаб жителей Стойла Пи.");
            for(int i=0;i<frames.Length;i++)
                if(!frames[i] || frames[i].name!=$"Pi{i+1:D2}" || frames[i].bounds.size.y<1.8f || frames[i].bounds.size.y>2.1f)
                    throw new InvalidOperationException("Стойло Пи: неверный кадр "+(i+1));
        }

        internal static StableResidentSpeech Install(FactoryLevelRoot factory,WorldState world)
        {
            if(WorldFactories.ParentLevel(factory.Prepared.Level) is not ("pi" or "pi_atk"))return null;
            var residents=StableResidents.Plan(factory,WorldFactories.Find(world,"pi"));
            if(residents.Count==0)return null;
            StableResidentSpeech speech=null;
            var prefab=GameAssets.Load<StableResidentView>(Resource);
            if(!prefab)throw new InvalidOperationException("Не найден префаб "+Resource);
            prefab.Validate();
            foreach(var resident in residents)
            {
                var point=resident.marker;
                var view=Instantiate(prefab,factory.RoomInstance(point.Room),false);
                view.name=point.Id;
                view.transform.localPosition=point.Position-factory.Offset(point.Room);
                view.body.sprite=view.frames[resident.frame-1];
                view.body.flipX=resident.left;
                if(resident.silent)continue;
                view.random=FactoryRandomEncounters.VariantRandom(factory,"speech|"+point.Id);
                view.clock=new StableResidentSpeech.Clock(view.random);
                view.child=resident.frame>=28;
                if(view.isActiveAndEnabled)view.OnEnable();
                speech??=new StableResidentSpeech();
                speech.Add(view.transform.parent.GetSiblingIndex(),view);
            }
            return speech;
        }
#if UNITY_EDITOR
        internal void Configure(SpriteRenderer renderer,Sprite[] variants,Text text)
        {
            caption=text;body=renderer;frames=variants;body.sprite=frames[0];Validate();
        }
#endif
    }
}
