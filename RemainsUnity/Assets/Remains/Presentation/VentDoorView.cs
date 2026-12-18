using System;
using Remains.Content;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Presentation
{
    internal interface ITravelDoorView
    {
        Renderer Visible {get;}
        string Destination {get;}
        float Phase {get;}
        void SetPhase(float phase);
        void Refresh();
        void Release();
    }

    // The rolling shutter has five distinct positions and no hinge. Both styles use the same phase.
    internal sealed class VentDoorView : ITravelDoorView
    {
        private readonly SpriteRenderer source;
        private readonly EnvironmentSprite style;
        private readonly (string key,Sprite sprite)[] frames=new (string,Sprite)[5];
        public Renderer Visible=>source;
        public string Destination {get;}
        public float Phase {get;private set;}

        public VentDoorView(SpriteRenderer source,RoomTileArtAsset tiles,string destination)
        {
            this.source=source;
            Destination=destination;
            for(int i=0;i<frames.Length;i++)
            {
                string key=TileManifest.ObjectFrameId("indoor3",i+1);
                frames[i]=(key,tiles.Tile(key).sprite??throw new InvalidOperationException("Нет кадра клапана "+key));
            }
            // Travel previews can bind an authored room before FactoryLevelView has initialized it.
            style=source.GetComponent<EnvironmentSprite>();
            if(!style)
            {
                style=source.gameObject.AddComponent<EnvironmentSprite>();
                style.Bind(frames[0].key,source);
            }
            Refresh();
        }

        public void SetPhase(float phase)
        {
            Phase=Mathf.Clamp01(phase);
            Refresh();
        }

        public void Refresh()
        {
            if(!source)return;
            var frame=frames[Mathf.RoundToInt(Phase*(frames.Length-1))];
            if(source.sprite==frame.sprite)return;
            source.sprite=frame.sprite;
            style.SetFrame(frame.key);
        }

        public void Release()=>SetPhase(0);
    }
}
