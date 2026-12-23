using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Presentation
{
    // UnitBossNecr.setVis. Shadow takes precedence over the second-phase screen blend.
    internal sealed class NecromancerAppearance
    {
        readonly Dictionary<Sprite,Vector4> cells=new();
        readonly Material shadow,ghost;
        Material original;
        static readonly int Cell=Shader.PropertyToID("_Cell");

        public NecromancerAppearance()
        {
            var shader=GameAssets.Load<Shader>("Presentation/Necromancer");
            if(!shader || !shader.isSupported)throw new InvalidOperationException("Недоступен шейдер Presentation/Necromancer.");
            shadow=new Material(shader);
            shadow.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            ghost=new Material(shader);
            ghost.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcColor);
            ghost.SetFloat("_Ghost",1);
        }

        public void Prepare(Sprite frame)
        {
            var r=frame.textureRect;
            var t=frame.texture;
            cells[frame]=new Vector4((r.xMin+.5f)/t.width,(r.yMin+.5f)/t.height,
                (r.xMax-.5f)/t.width,(r.yMax-.5f)/t.height);
        }

        Sprite last;
        public void Draw(SpriteRenderer view,ActorState actor)
        {
            var current=view.sharedMaterial;
            if(current!=shadow && current!=ghost)original=current;
            var next=NecromancerCombat.Shadow(actor)?shadow:
                actor.creature?.secondPhase==true && !NecromancerCombat.Recovering(actor)?ghost:original;
            if(current!=next)view.sharedMaterial=next;
            if(next!=original && (last!=view.sprite || current!=next))next.SetVector(Cell,cells[view.sprite]);
            last=view.sprite;
        }

        public void Release(SpriteRenderer view)
        {
            if(view && (view.sharedMaterial==shadow || view.sharedMaterial==ghost))view.sharedMaterial=original;
            if(Application.isPlaying){UnityEngine.Object.Destroy(shadow);UnityEngine.Object.Destroy(ghost);}
            else {UnityEngine.Object.DestroyImmediate(shadow);UnityEngine.Object.DestroyImmediate(ghost);}
        }
    }
}
