using System;
using Remains.Content;
using Remains.Networking;
using UnityEngine;

namespace Remains.Presentation
{
    public sealed class VortexSparks : MonoBehaviour
    {
        public const string Key="Presentation/Effects/vortex-sparks";
        private CoopSession session;
        private WorldVisualOrderTable orders;
        private ParticleSystem prefab;

        public void Initialize(CoopSession value,WorldVisualOrderTable table)
        {
            session=value;orders=table;
            prefab=GameAssets.Load<ParticleSystem>(Key);
            if(prefab==null || prefab.GetComponent<ParticleSystemRenderer>()?.sharedMaterial==null)
                throw new InvalidOperationException("Вертушка: отсутствуют частицы или материал "+Key);
            session.VortexContact+=Play;
        }
        public static Quaternion Rotation(int side)=>Quaternion.Euler(0,0,side>0?135:-45);
        private void Play(VortexContactMessage hit)
        {
            if(session.Pause.IsPaused(hit.level))return;
            var sparks=Instantiate(prefab,hit.point,Rotation(hit.side),transform);
            sparks.gameObject.AddComponent<WorldVisualOrderBinding>().Initialize(orders,WorldVisualKind.Effect,
                "vortex:"+hit.token,null,sparks.GetComponent<ParticleSystemRenderer>(),hit.level);
            sparks.Play();
        }
        private void OnDestroy(){if(session!=null)session.VortexContact-=Play;}
    }
}
