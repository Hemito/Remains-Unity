using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    // Actor selection already limits the work to the viewer's active window. Only live
    // events allocate a label. Recycle the labels when their actors leave this window.
    internal sealed class OpponentCaptions : IDisposable
    {
        sealed class Slot
        {
            public string actor;
            public NpcSpeechState stamp;
            public Text text;
            public Transform anchor;
            public bool allowed;
        }
        readonly Transform root;
        readonly StableResidentView prefab;
        readonly List<Slot> slots=new();
        readonly Func<ActorState,RoomLayout,Vector2> eye;
        int used;
        Font font;
        Vector2? origin;

        internal OpponentCaptions(Transform root,Func<ActorState,RoomLayout,Vector2> eye)
        {
            this.root=root;
            this.eye=eye;
            prefab=GameAssets.Load<StableResidentView>(StableResidentView.Resource);
            if(!prefab)throw new InvalidOperationException("Не найден шаблон реплик "+StableResidentView.Resource);
            LanguageChanged();
            GameLocalization.Changed+=LanguageChanged;
        }

        public void Dispose()=>GameLocalization.Changed-=LanguageChanged;
        void LanguageChanged()
        {
            font=LocalizationFonts.ForLanguage(GameLocalization.CurrentLanguage);
            foreach(var slot in slots)slot.actor=null;
        }

        internal static bool Visible(ActorState actor,ActorState viewer,RoomLayout room,Vector2 eye)
        {
            if(viewer.level!=actor.level || actor.player || ActorPresence.Hidden(actor) || NpcPost.PreplacedBody(actor))return false;
            Vector2 point=actor.BodyPosition+Vector2.up*(actor.down?.28f:1f);
            return RoomVisibility.Clear(room,eye,point);
        }

        internal void Begin(){used=0;origin=null;}
        internal void Show(ActorState actor,ActorState viewer,RoomLayout room)
        {
            origin??=eye(viewer,room);
            if(!Visible(actor,viewer,room,origin.Value))return;
            if(used==slots.Count)
            {
                Text label=prefab.CloneCaption(root);
                slots.Add(new Slot {text=label,anchor=label.transform.parent});
            }
            var slot=slots[used++];
            var stamp=actor.perception.speech;
            if(slot.actor!=actor.id || slot.stamp.at!=stamp.at || slot.stamp.variation!=stamp.variation || slot.stamp.cue!=stamp.cue)
            {
                slot.actor=actor.id;
                slot.stamp=stamp;
                string source=NpcSpeechClock.Source(actor.actorType);
                string key=stamp.Key(NpcSpeechClock.Voice(actor,source),GameLocalization.CurrentLanguage);
                slot.allowed=key!=null;
                slot.text.font=font;
                if(slot.allowed)slot.text.text=OpponentSpeech.Format(CampaignText.Read(key),source,viewer.character);
            }
            if(slot.allowed)slot.anchor.position=actor.BodyPosition+Vector2.up*(actor.down?.85f:2.2f);
            if(slot.text.gameObject.activeSelf!=slot.allowed)slot.text.gameObject.SetActive(slot.allowed);
        }

        internal void End()
        {
            for(int i=used;i<slots.Count;i++)
            {
                var slot=slots[i];
                if(slot.text.gameObject.activeSelf)slot.text.gameObject.SetActive(false);
            }
        }

        internal void Clear(){Begin();End();foreach(var slot in slots)slot.actor=null;}
        internal string Shown(string actor)
        {
            for(int i=0;i<used;i++)
                if(slots[i].actor==actor && slots[i].allowed && slots[i].text.isActiveAndEnabled)return slots[i].text.text;
            return null;
        }
    }
}
