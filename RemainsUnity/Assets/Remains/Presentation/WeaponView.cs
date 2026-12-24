using System;
using Remains.Content;
using UnityEngine;

namespace Remains.Presentation
{
    public sealed class WeaponView : MonoBehaviour
    {
        [SerializeField,InspectorName("ID графики оружия")] private string id;
        [SerializeField,InspectorName("Основной спрайт")] private SpriteRenderer artwork;
        [SerializeField,InspectorName("Дуло (для стрелкового оружия)")] private Transform muzzle;
        [SerializeField,InspectorName("Фитиль бутылки")] private Transform wick;
        // The source registration is the holding point, not the centre of the image.
        // Kept in weapon-local space so reflected/rotating artwork and its mist share one transform.
        [SerializeField,InspectorName("Рукоятка: центр дымки")] private Vector2 gripCenter;
        [SerializeField,InspectorName("Рукоятка: размер дымки, м")] private Vector2 gripSize=new(.38f,.28f);
        [SerializeField,InspectorName("Кадр покоя и исходная регистрация")] private CatalogSpriteReference restReference;
        private WeaponGripGlow gripGlow;
        private Vector3 originalMuzzle;
        private MaterialPropertyBlock properties;
        private WeaponArtworkSet approved;
        internal string RestKey=>restReference?.Key;
        public string Id=>id;
        public SpriteRenderer Artwork=>artwork;
        public Transform Muzzle=>muzzle;
        public Transform Wick=>wick;
        public Vector2 GripCenter=>gripCenter;
        public Vector2 GripSize=>gripSize;
        public WeaponGripGlow GripGlow=>gripGlow;
        public void PrepareGrip(Color color)
        {
            if(gripGlow==null)
            {
                gripGlow=gameObject.AddComponent<WeaponGripGlow>();
                gripGlow.Initialize(artwork,gripCenter,gripSize);
            }
            gripGlow.SetColor(color);
        }
        public void DrawGrip(bool visible)=>gripGlow?.Draw(visible);
        // Source geometry belongs to authoring, independently of the screen-dependent drawing resolution.
        public CatalogSpriteReference RestReference=>restReference!=null && restReference.IsConfigured?restReference:
            artwork!=null && artwork.sprite!=null?CatalogSpriteReference.FromSprite(artwork.sprite):null;
        public Sprite ResolveRestSprite()=>RestReference?.Resolve()??throw new InvalidOperationException("Нет кадра покоя оружия: "+id);
        private void Awake()
        {
            // AddComponent invokes Awake before authoring Configure; only serialized instances need resolving here.
            if(restReference!=null && restReference.IsConfigured)
            {
                EnvironmentGraphics.Changed+=PrepareArtwork;
                PrepareArtwork();
                SetFrame(restReference.Resolve());
            }
        }
        private void PrepareArtwork()
        {
            if(EnvironmentGraphics.Updated || EnvironmentGraphics.Quick)
                approved??=WeaponArtworkSet.Prepare(RestKey);
            if(lastSource!=null)SetFrame(lastSource,lastKey);
            if(!EnvironmentGraphics.Updated && !EnvironmentGraphics.Quick)ReleaseArtwork();
        }
        private void ReleaseArtwork()
        {
            approved?.Release();
            approved=null;
        }
        private void OnDestroy()
        {
            EnvironmentGraphics.Changed-=PrepareArtwork;
            ReleaseArtwork();
        }
        public void ConfigureRest(CatalogSpriteReference value)
        {
            value.Validate("Оружие "+id);restReference=value;
            if(!string.IsNullOrEmpty(value.Key)) artwork.sprite=null;
        }
        public void SetVisible(bool visible)
        {
            if(gameObject.activeSelf!=visible) gameObject.SetActive(visible);
        }
        public void SetMirrored(bool mirrored)
        {
            transform.localScale=new Vector3(1,mirrored?-1:1,1);
            artwork.flipY=false;
        }
        public void Configure(string value,SpriteRenderer renderer,Transform barrel) {id=value;artwork=renderer;muzzle=barrel;}
        public void ConfigureWick(Transform attachment)=>wick=attachment;
        public WeaponRig ReadRig()
        {
            if(artwork==null || artwork.transform!=transform || transform.localScale!=Vector3.one)
                throw new InvalidOperationException($"Оружие {id}: нужен основной спрайт на корне с единичным масштабом.");
            var source=RestReference;
            if(source==null) throw new InvalidOperationException("Нет исходной регистрации оружия: "+id);
            source.Validate("Оружие "+id);var rect=source.Rect;var pivot=source.Pivot;
            var barrel=muzzle==null || muzzle==transform?Vector3.zero:transform.InverseTransformPoint(muzzle.position);
            if(muzzle!=null && muzzle!=transform && (!float.IsFinite(barrel.x) || !float.IsFinite(barrel.y) || barrel.x<=0 || Mathf.Abs(barrel.z)>.00001f))
                throw new InvalidOperationException($"Оружие {id}: дуло должно иметь конечные координаты, X>0 и Z=0 относительно корня.");
            return new WeaponRig {id=id,rootEmitter=muzzle==transform,x=(int)rect.x,y=(int)rect.y,width=(int)rect.width,height=(int)rect.height,
                pixelsPerUnit=source.PixelsPerUnit,
                pivotX=pivot.x/rect.width,pivotY=pivot.y/rect.height,muzzleX=barrel.x,muzzleY=barrel.y};
        }
        private Sprite lastSource;
        private string lastKey;
        public void SetFrame(Sprite sprite)=>SetFrame(sprite,RestKey);
        internal void SetFrame(Sprite sprite,string key)
        {
            bool mounted=key==EnclaveGun.RestKey;
            if(mounted!=(lastKey==EnclaveGun.RestKey) && muzzle && muzzle!=transform)
            {
                if(mounted)originalMuzzle=muzzle.localPosition;
                muzzle.localPosition=mounted?new Vector3(EnclaveGun.Rig.muzzleX,EnclaveGun.Rig.muzzleY,0):originalMuzzle;
            }
            bool hidden=key==WeaponShotAnimation.Concealed;
            if(hidden || lastKey==WeaponShotAnimation.Concealed)artwork.enabled=!hidden;
            lastSource=sprite;
            lastKey=key;
            if(hidden)return;
            if(!mounted && approved!=null)sprite=approved.Select(key,sprite);
            if(artwork.sprite==sprite) return;
            properties??=new MaterialPropertyBlock();artwork.GetPropertyBlock(properties);
            properties.SetTexture("_MainTex",sprite.texture);artwork.sprite=sprite;artwork.SetPropertyBlock(properties);
        }
    }
}
