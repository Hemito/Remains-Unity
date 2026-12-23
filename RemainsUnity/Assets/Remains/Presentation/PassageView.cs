using System;
using Remains.Content;
using UnityEngine;

namespace Remains.Presentation
{
    // Keep the room's authored renderer, including its enabled state (trial finish), pivot and outline.
    internal sealed class PassageView : ITravelDoorView
    {
        const string Folder="Presentation/Passages/";
        private readonly SpriteRenderer source;
        private readonly Material original;
        private readonly string design;
        private Material sliding;
        public Renderer Visible=>source;
        public string Destination {get;}
        public float Phase {get;private set;}

        public PassageView(SpriteRenderer source,string design,string destination)
        {
            this.source=source;
            this.design=design;
            Destination=destination;
            original=source.sharedMaterial;
            Refresh();
        }

        public void SetPhase(float phase)
        {
            Phase=Mathf.Clamp01(phase);
            if(sliding)sliding.SetFloat("_Opening",design=="doorout"?1:Phase);
        }

        public void Refresh()
        {
            if(!source)return;
            if(!EnvironmentGraphics.Updated && !EnvironmentGraphics.Quick){Release();return;}
            if(!sliding)
            {
                var shader=GameAssets.Load<Shader>(Folder+"Passage");
                var sheet=GameAssets.Load<Texture2D>(Folder+design);
                if(!shader || !sheet || sheet.width!=1280 || sheet.height!=1920)
                    throw new InvalidOperationException("Нет шейдера или полотна перехода 1280 × 1920: "+Folder+design);
                var artwork=new EnvironmentArtwork(design,new Rect(0,0,1,1));
                sliding=new Material(shader){name="Переход "+design};
                sliding.SetTexture("_Sheet",sheet);
                sliding.SetVector("_Region",artwork.Transform(source.sprite));
                SetPhase(Phase);
            }
            source.sharedMaterial=EnvironmentGraphics.Updated?sliding:original;
        }

        public void Release()
        {
            if(!sliding)return;
            if(source && source.sharedMaterial==sliding)source.sharedMaterial=original;
            if(Application.isPlaying)UnityEngine.Object.Destroy(sliding);
            else UnityEngine.Object.DestroyImmediate(sliding);
            sliding=null;
        }
    }
}
