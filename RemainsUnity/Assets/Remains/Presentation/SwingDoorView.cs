using System;
using Remains.Content;
using Remains.RoomFormat;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Remains.Presentation
{
    // One cached representation per model per active location. The gameplay link and the collider
    // are untouched. The extra mesh, like the source renderer, is owned by the authored room.
    public sealed class SwingDoorModel
    {
        private readonly string artId;
        internal static bool IsTexture(string file)
        {
            const string prefix="SwingDoors/";
            if(!file.StartsWith(prefix,StringComparison.Ordinal) ||
                !(file.EndsWith("-face",StringComparison.Ordinal) || file.EndsWith("-edge",StringComparison.Ordinal)))return false;
            return SwingDoorView.Supports("remains:obj:"+file.Substring(prefix.Length,file.Length-prefix.Length-5));
        }
        internal void ApplyTextures(MaterialPropertyBlock properties)
        {
            properties.Clear();
            var face=EnvironmentGraphics.Translated("SwingDoors/"+artId+"-face");
            var edge=EnvironmentGraphics.Translated("SwingDoors/"+artId+"-edge");
            if(face)properties.SetTexture("_MainTex",face);
            if(edge)properties.SetTexture("_EdgeTex",edge);
        }
        private readonly RoomTileArtAsset tiles;
        internal GameObject Model {get;private set;}
        internal Sprite[] Frames {get;private set;}
        public SwingDoorModel(string artId,RoomTileArtAsset tiles)
        {this.artId=artId;this.tiles=tiles;Prepare();}

        public void Prepare()
        {
            if(EnvironmentGraphics.Updated || EnvironmentGraphics.Quick)
            {
                if(Model==null)
                    Model=GameAssets.Load<GameObject>("Presentation/SwingDoors/"+artId) ??
                          throw new InvalidOperationException("Нет объёмной модели двери "+artId);
            }
            else Model=null;
            if(!EnvironmentGraphics.Updated || EnvironmentGraphics.Quick)
            {
                if(Frames==null)
                {
                    Frames=new Sprite[6];
                    for(int i=0;i<Frames.Length;i++)
                        Frames[i]=tiles.Tile(TileManifest.ObjectFrameId(artId,i+1)).sprite ??
                                  throw new InvalidOperationException($"Нет кадра двери {artId}, кадр {i+1}.");
                }
            }
            else Frames=null;
        }

        // Match the apparent gap, not the ordinal of a repeated animation frame.
        private static readonly int[] clearances={0,6,25,39,80};
        internal int Frame(Vector2 turn)
        {
            int fullyOpen=artId=="indoor1"?136:132;
            float pixels=Mathf.Max(0,1.111f*(1-turn.x)-.085f*turn.y)*fullyOpen/1.026f;
            int index=5;
            float error=Mathf.Abs(fullyOpen-pixels);
            for(int i=0;i<clearances.Length;i++)
            {
                float distance=Mathf.Abs(clearances[i]-pixels);
                if(distance<error){index=i;error=distance;}
            }
            return index;
        }
    }

    public sealed class SwingDoorView : ITravelDoorView
    {
        public static bool Supports(string type)=>type is "remains:obj:indoor1" or "remains:obj:indoor2" or "remains:obj:indoor4";
        static readonly int Turn=Shader.PropertyToID("_Turn");
        private readonly SpriteRenderer source;
        private readonly Sprite closed;
        private readonly SwingDoorModel model;
        private readonly MaterialPropertyBlock properties=new();
        private MeshRenderer mesh;
        public Renderer Visible=>mesh!=null && mesh.enabled?(Renderer)mesh:source;
        public string Destination {get;}
        public float Phase {get;private set;}
        public SwingDoorView(SpriteRenderer source,SwingDoorModel model,string destination)
        {
            this.source=source;this.model=model;Destination=destination;closed=source.sprite;
            Refresh();
        }

        public void Refresh()
        {
            if(source==null)return;
            if(model.Model!=null && mesh==null)
            {
                var instance=Object.Instantiate(model.Model,source.transform,false);
                instance.layer=source.gameObject.layer;
                // The three closed drawings have a common 204px jamb, right aligned.
                var bounds=closed.bounds;
                float width=204f/closed.pixelsPerUnit;
                instance.transform.localPosition=new Vector3(bounds.max.x-width*.5f,bounds.min.y,0);
                instance.transform.localScale=new Vector3((source.flipX?-width:width)/1.44f,bounds.size.y/2.37f,1);
                mesh=instance.GetComponent<MeshRenderer>();
                mesh.sortingLayerID=source.sortingLayerID;mesh.sortingOrder=source.sortingOrder;
            }
            else if(model.Model==null)ReleaseModel();
            if(mesh!=null)
            {
                model.ApplyTextures(properties);
                mesh.enabled=EnvironmentGraphics.Updated && source.enabled;
            }
            source.forceRenderingOff=EnvironmentGraphics.Updated;
            SetPhase(Phase);
        }

        public void SetPhase(float phase)
        {
            Phase=Mathf.Clamp01(phase);
            float angle=(1-Mathf.Cos(Phase*Mathf.PI))*(Mathf.PI*.25f);
            var turn=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
            if(mesh!=null)
            {
                properties.SetVector(Turn,new Vector4(turn.x,turn.y,0,0));
                mesh.SetPropertyBlock(properties);
            }
            var frame=EnvironmentGraphics.Updated?closed:model.Frames[model.Frame(turn)];
            if(source.sprite!=frame)source.sprite=frame;
        }
        private void ReleaseModel()
        {
            if(mesh==null)return;
            mesh.enabled=false;
            if(Application.isPlaying)Object.Destroy(mesh.gameObject);else Object.DestroyImmediate(mesh.gameObject);
            mesh=null;
        }
        public void Release()
        {
            ReleaseModel();
            if(source!=null){source.forceRenderingOff=false;source.sprite=closed;}
        }
    }
}
