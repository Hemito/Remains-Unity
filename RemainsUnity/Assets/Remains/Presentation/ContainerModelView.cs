using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Presentation
{
    // The logical state stays in ContainerAppearanceState. Only the local pose interpolates.
    public sealed class ContainerModelView : MonoBehaviour
    {
        private ContainerModel model;
        private SpriteRenderer source;
        private Material standard;
        private Transform root,hinge,second;
        private SpriteRenderer face,back,otherFace,otherBack;
        private bool opened,initialized,subscribed;
        private float phase;
        private Coroutine motion;

        internal static ContainerModelView Bind(SpriteRenderer renderer,string id,bool room=false,bool open=false)
        {
            if(!Application.isPlaying || !ContainerModel.Find(id,out var design))return null;
            if(renderer.TryGetComponent<ContainerModelView>(out var previous))return previous;
            var view=renderer.gameObject.AddComponent<ContainerModelView>();
            view.model=design;view.source=renderer;view.standard=renderer.sharedMaterial;
            view.closedBounds=renderer.sprite.bounds;
            view.opened=open;view.phase=open?1:0;view.initialized=room;
            if(room && !renderer.TryGetComponent<SortingGroup>(out _))
            {
                var group=renderer.gameObject.AddComponent<SortingGroup>();
                group.sortingLayerID=renderer.sortingLayerID;group.sortingOrder=renderer.sortingOrder;
            }
            if(view.isActiveAndEnabled)view.OnEnable();
            return view;
        }

        private void OnEnable()
        {
            if(!source || subscribed)return;
            EnvironmentGraphics.Changed+=Refresh;subscribed=true;Refresh();
        }
        private void OnDisable()
        {
            if(!subscribed)return;
            EnvironmentGraphics.Changed-=Refresh;subscribed=false;
            Cancel();phase=opened?1:0;
            if(root)root.gameObject.SetActive(false);
            if(source)source.sharedMaterial=standard;
        }
        private void OnDestroy()
        {
            if(root!=null || acquired)Release();
        }
        private bool acquired;
        private void Release()
        {
            if(root){root.gameObject.SetActive(false);Destroy(root.gameObject);root=null;}
            if(acquired){model.Release();acquired=false;}
        }
        private void Cancel()
        {
            if(motion!=null)StopCoroutine(motion);
            motion=null;
        }
        private void Refresh()
        {
            if((EnvironmentGraphics.Updated || EnvironmentGraphics.Quick) && !root)Build();
            bool visible=EnvironmentGraphics.Updated;
            source.sharedMaterial=visible?ContainerModel.Mask:standard;
            if(root){root.gameObject.SetActive(visible);Pose();}
            if(!visible && !EnvironmentGraphics.Quick)Release();
        }
        internal void Select(bool open,Material original)
        {
            if(original!=ContainerModel.Mask)standard=original;
            if(subscribed && EnvironmentGraphics.Updated && original!=ContainerModel.Mask)
                source.sharedMaterial=ContainerModel.Mask;
            if(initialized && open==opened)return;
            opened=open;Cancel();
            if(initialized && isActiveAndEnabled && root)motion=StartCoroutine(Move(open?1:0));
            else {phase=open?1:0;if(root)Pose();}
            initialized=true;
        }
        private IEnumerator Move(float end)
        {
            while(phase!=end)
            {
                phase=Mathf.MoveTowards(phase,end,Time.deltaTime/.43f);
                if(root)Pose();
                yield return null;
            }
            motion=null;
        }
        private Transform Node(Transform parent,string label)
        {
            var obj=new GameObject(label){layer=gameObject.layer};
            obj.transform.SetParent(parent,false);return obj.transform;
        }
        private SpriteRenderer Panel(Transform parent,string key,float x,float y,float z,float w,float h,int order)
        {
            var t=Node(parent,key);var image=t.gameObject.AddComponent<SpriteRenderer>();
            var sprite=model.Face(key);
            image.sprite=sprite;image.sharedMaterial=model.Material;
            image.sortingLayerID=source.sortingLayerID;image.sortingOrder=source.sortingOrder+order;
            t.localPosition=new Vector3(x,y,z);
            t.localScale=new Vector3(w/sprite.rect.width,h/sprite.rect.height,1);
            return image;
        }
        private void Build()
        {
            var m=model;m.Acquire();acquired=true;
            var bounds=closedBounds;
            root=Node(source.transform,m.name);
            root.localPosition=new Vector3(bounds.min.x,bounds.max.y,0);
            root.localScale=new Vector3(bounds.size.x/m.W,bounds.size.y/m.H,bounds.size.x/m.W);
            float top=m.kind=="lid"?m.axisY:0;
            Panel(root,"body",m.W/2,-(top+m.H)/2,0,m.W,m.H-top,1);
            hinge=Node(root,"Ось");
            hinge.localPosition=new Vector3(m.axisX,-m.axisY,0);
            switch(m.kind)
            {
                case "double":
                    second=Node(root,"Правая ось");
                    second.localPosition=hinge.localPosition+Vector3.right*m.span;
                    Door(hinge,1,m.span/2,"left",out face,out back);
                    Door(second,-1,m.span/2,"right",out otherFace,out otherBack);break;
                case "right":
                    hinge.localPosition+=Vector3.right*m.span;
                    Door(hinge,-1,m.span,"front",out face,out back);break;
                case "left":Door(hinge,1,m.span,"front",out face,out back);break;
                case "lid":
                    face=Panel(hinge,"front",m.W/2,m.rise/2,-m.depth,m.W,m.rise,3);
                    Panel(hinge,"inside",m.W/2,0,-m.depth/2,m.W,m.depth,2).transform.localRotation=Quaternion.Euler(-90,0,0);
                    break;
                case "ammo":
                    hinge.localPosition=new Vector3(0,-m.axisY,0);
                    Panel(hinge,"front",m.W/2,m.axisY+(m.axisX-m.rise-.12f)/2,0,m.W+.24f,m.axisX+m.rise+.12f,2);break;
                case "carton":Panel(hinge,"front",m.W/2,-m.rise/2,0,m.W,m.rise,2);break;
                case "oven":
                    hinge.localPosition+=Vector3.down*m.rise;
                    Panel(hinge,"front",m.span/2,m.rise/2,-m.depth,m.span,m.rise,3);
                    Panel(hinge,"edge",m.span/2,m.rise,-m.depth/2,m.span,m.depth,2).transform.localRotation=Quaternion.Euler(90,0,0);
                    break;
                case "flap":Panel(hinge,"front",m.span/2,-m.rise/2,0,m.span,m.rise,2);break;
                default:throw new InvalidOperationException($"Неизвестный тип модели {m.name}: {m.kind}");
            }
        }
        private Bounds closedBounds;
        private void Door(Transform axis,int side,float width,string key,out SpriteRenderer outer,out SpriteRenderer inner)
        {
            float y=-model.rise/2,d=model.depth;
            outer=Panel(axis,key,side*width/2,y,-d,width,model.rise,2);
            inner=Panel(axis,"back",side*width/2,y,0,width,model.rise,2);
            inner.flipX=key=="right";
            Panel(axis,"edge",side*width,y,-d/2,d,model.rise,3).transform.localRotation=Quaternion.Euler(0,90,0);
        }
        private void Pose()
        {
            float t=Mathf.SmoothStep(0,1,phase),a=model.angle*t;
            switch(model.kind)
            {
                case "carton":
                    float Ease(float from,float to)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(from,to,t));
                    a=Ease(.28f,.83f)*model.angle;
                    float rad=a*Mathf.Deg2Rad;
                    float lift=.48f*Ease(0,.15f)+.81f*Ease(.18f,.50f)
                        -(2.73f-model.W*Mathf.Sin(rad)-model.rise*Mathf.Cos(rad))*Ease(.58f,1);
                    hinge.localPosition=new Vector3(2.56f*Ease(.16f,.71f)-.51f*Ease(.82f,1),lift,0);
                    hinge.localRotation=Quaternion.Euler(0,0,-a);break;
                case "ammo":hinge.localRotation=Quaternion.Euler(0,0,a);break;
                case "oven":hinge.localRotation=Quaternion.Euler(-a,0,0);break;
                case "flap":hinge.localRotation=Quaternion.Euler(-a,0,0);break;
                case "lid":hinge.localRotation=Quaternion.Euler(a,0,0);face.enabled=a<90;break;
                default:
                    hinge.localRotation=Quaternion.Euler(0,model.kind=="right"?-a:a,0);
                    face.enabled=a<90;back.enabled=!face.enabled;
                    if(second){second.localRotation=Quaternion.Euler(0,-a,0);otherFace.enabled=face.enabled;otherBack.enabled=back.enabled;}
                    break;
            }
        }
    }
}
