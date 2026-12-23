using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Remains.Presentation
{
    internal sealed class CheckpointView
    {
        const string Folder="Presentation/Passages/";
        readonly TravelPoint exit;
        readonly Material classic;
        Material updated;
        readonly MaterialPropertyBlock block=new();
        public SpriteRenderer Image {get;}
        float elapsed;
        int frame;
        bool locked;
        CampaignCheckpoints.Phase? phase;

        public CheckpointView(Transform parent,TravelPoint exit)
        {
            this.exit=exit;
            locked=exit.checkpointLock!=null;
            var prefab=GameAssets.Load<GameObject>(Folder+"Checkpoint");
            if(!prefab || !prefab.TryGetComponent<SpriteRenderer>(out var source) || !source.sprite || !source.sharedMaterial)
                throw new InvalidOperationException("Не задана модель контрольной точки "+exit.id);
            Image=Object.Instantiate(source,parent,false);
            Image.transform.localPosition=exit.Bounds.center;
            Image.gameObject.layer=ExplorationMemory.SceneryLayer;
            classic=Image.sharedMaterial;
            Refresh();
            ApplyFrame(0);
        }

        public void Refresh()
        {
            if(!Image)return;
            if(EnvironmentGraphics.Updated || EnvironmentGraphics.Quick)
            {
                if(!updated)updated=GameAssets.Load<Material>(Folder+"CheckpointUpdated");
                if(!updated)throw new InvalidOperationException("Нет нового оформления точки возврата "+exit.id);
            }
            else updated=null;
            Image.sharedMaterial=EnvironmentGraphics.Updated?updated:classic;
        }

        public bool Step(WorldState world,ActorState actor,float dt)
        {
            if(actor.level!=exit.level || !Image)return false;
            bool sealedNow=exit.Locked(world);
            if(locked!=sealedNow)
            {
                locked=sealedNow;
                ApplyFrame(frame);
            }
            var status=CampaignCheckpoints.Status(world.campaign,actor.id,exit);
            bool activated=phase.HasValue && phase!=status && status==CampaignCheckpoints.Phase.Active;
            if(phase!=status)
            {
                // На загрузке показываем сохранённую позу. Повторный выбор
                // уже открытой точки начинает клип с метки reopen.
                int start=status switch
                {
                    CampaignCheckpoints.Phase.Closed=>0,
                    CampaignCheckpoints.Phase.Open=>25,
                    _ when !phase.HasValue=>Frames.Length-1,
                    _ when phase==CampaignCheckpoints.Phase.Open=>25,
                    _=>0
                };
                phase=status;
                elapsed=start/30f;
                ApplyFrame(start);
            }
            if(status!=CampaignCheckpoints.Phase.Active || frame==Frames.Length-1)return false;
            elapsed+=dt;
            int next=Mathf.Min(Frames.Length-1,Mathf.FloorToInt(elapsed*30));
            if(next!=frame)ApplyFrame(next);
            return activated;
        }

        void ApplyFrame(int index)
        {
            frame=index;
            Image.GetPropertyBlock(block);
            block.SetFloat("_Locked",locked?1:0);
            block.SetVector("_Motion",Frames[index].motion);
            block.SetVector("_Star",Frames[index].star);
            Image.SetPropertyBlock(block);
        }

        public void Release()
        {
            if(!Image)return;
            Image.enabled=false;
            if(Application.isPlaying)Object.Destroy(Image.gameObject);
            else Object.DestroyImmediate(Image.gameObject);
        }

        // pfeUI, клип 3150, 30 кадров/с. Tools/ArtReview/checkpoint-motion.json.
        // Центры створок, яркость, свечение и преобразование звезды. ±64 за краем маски.
        static readonly (Vector4 motion,Vector4 star)[] Frames=
        {
            (new(-16.5f,16.5f,0.30859375f,0),new(0,0,0,0)),
            (new(-16.5f,20.0f,0.30859375f,0),new(0,0,0,0)),
            (new(-16.5f,23.5f,0.30859375f,0),new(0,0,0,0)),
            (new(-18.75f,22.5f,0.30859375f,0),new(0,0,0,0)),
            (new(-21.0f,21.5f,0.30859375f,0),new(0,0,0,0)),
            (new(-20.35f,21.5f,0.30859375f,0),new(0,0,0,0)),
            (new(-19.75f,21.5f,0.30859375f,0),new(0,0,0,0)),
            (new(-19.1f,21.5f,0.30859375f,0),new(0,0,0,0)),
            (new(-18.5f,21.5f,0.30859375f,0),new(0,0,0,0)),
            (new(-19.3f,22.05f,0.30859375f,0),new(0,0,0,0)),
            (new(-20.25f,22.8f,0.30859375f,0),new(0,0,0,0)),
            (new(-21.45f,23.7f,0.30859375f,0),new(0,0,0,0)),
            (new(-22.8f,24.85f,0.30859375f,0),new(0,0,0,0)),
            (new(-24.3f,26.15f,0.30859375f,0),new(0,0,0,0)),
            (new(-26.05f,27.6f,0.30859375f,0),new(0,0,0,0)),
            (new(-27.95f,29.25f,0.30859375f,0),new(0,0,0,0)),
            (new(-30.05f,31.1f,0.30859375f,0),new(0,0,0,0)),
            (new(-32.35f,33.15f,0.30859375f,0),new(0,0,0,0)),
            (new(-34.8f,35.35f,0.30859375f,0),new(0,0,0,0)),
            (new(-37.45f,37.75f,0.30859375f,0),new(0,0,0,0)),
            (new(-40.3f,40.35f,0.30859375f,0),new(0,0,0,0)),
            (new(-43.3f,43.1f,0.30859375f,0),new(0,0,0,0)),
            (new(-46.5f,46.05f,0.30859375f,0),new(0,0,0,0)),
            (new(-49.9f,49.2f,0.30859375f,0),new(0,0,0,0)),
            (new(-53.5f,52.5f,0.30859375f,0),new(0,0,0,0)),
            (new(-64,64,0.30859375f,0),new(0,0,0,0)),
            (new(-64,64,0.30859375f,0.0f),new(0.95f,-23.95f,0.2333374f,0.2333374f)),
            (new(-64,64,0.30859375f,0.0f),new(1.0f,-23.95f,0.5296631f,0.24443054f)),
            (new(-64,64,0.30859375f,0.0f),new(1.0f,-23.95f,0.8260193f,0.25553894f)),
            (new(-64,64,0.3515625f,0.0f),new(0.95f,-23.95f,1.1223755f,0.2666626f)),
            (new(-64,64,0.39453125f,0.0f),new(0.95f,-23.95f,1.1468201f,0.38887024f)),
            (new(-64,64,0.4375f,0.0f),new(0.95f,-24.0f,1.1712952f,0.51109314f)),
            (new(-64,64,0.48046875f,0.0f),new(0.95f,-23.95f,1.1957703f,0.63331604f)),
            (new(-64,64,0.5234375f,0.0f),new(0.95f,-24.0f,1.2202454f,0.75553894f)),
            (new(-64,64,0.56640625f,0.0f),new(0.95f,-23.95f,1.2447357f,0.87776184f)),
            (new(-64,64,0.609375f,0.0f),new(0.95f,-23.9f,1.2692261f,1.0f)),
            (new(-64,64,0.65625f,0.0f),new(0.9f,-23.9f,1.1345825f,1.0f)),
            (new(-64,64,0.69921875f,0.0f),new(0.95f,-23.9f,1.0f,1.0f)),
            (new(-64,64,0.7421875f,0.296875f),new(0.95f,-23.9f,1.0f,1.0f)),
            (new(-64,64,0.78515625f,0.609375f),new(0.95f,-23.9f,1.0f,1.0f)),
            (new(-64,64,0.828125f,0.91796875f),new(0.95f,-23.9f,1.0f,1.0f)),
            (new(-64,64,0.87109375f,1.21875f),new(0.95f,-23.9f,1.0f,1.0f)),
            (new(-64,64,0.9140625f,1.5273438f),new(0.95f,-23.9f,1.0f,1.0f)),
            (new(-64,64,0.95703125f,1.8398438f),new(0.95f,-23.9f,1.0f,1.0f)),
            (new(-64,64,1.0f,2.1484375f),new(0.95f,-23.9f,1.0f,1.0f))
        };
    }
}
