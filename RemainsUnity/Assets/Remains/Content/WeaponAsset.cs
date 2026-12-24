using Remains.Serialization;
using UnityEngine;

namespace Remains.Content
{
    [CreateAssetMenu(menuName="Remains/Оружие",fileName="Weapon")]
    public sealed class WeaponAsset : ScriptableObject
    {
        [SerializeField,InspectorName("Определение оружия")]
        private WeaponDefinition definition=new();
        [SerializeField,InspectorName("Префаб оружия")] private Remains.Presentation.WeaponView presentation;
        public Remains.Presentation.WeaponView Presentation=>presentation;
        [SerializeField,InspectorName("Анимация выстрела (необязательно)")] private WeaponShotClip shotAnimation;
        public WeaponShotClip ShotAnimation=>shotAnimation;
        // A spell has no physical weapon at rest. Its first casting frame identifies it in the inventory.
        public WeaponShotClip SpellIconSource=>definition.CastFromHorn?shotAnimation:null;
        [SerializeField,HideInInspector] private Rect spellIconUv;
        public Rect SpellIconUv=>spellIconUv;
        [SerializeField,Min(0),InspectorName("Множитель света дульной вспышки")] private float muzzleFlashGain=1;
        public float MuzzleFlashGain=>muzzleFlashGain;
        [SerializeField,InspectorName("Анимация перезарядки (необязательно)")] private WeaponReloadClip reloadAnimation;
        public WeaponReloadClip ReloadAnimation=>reloadAnimation;
        [SerializeField,InspectorName("Эффект гильзы (пусто — намеренно отсутствует)")] private CasingEffectProfile casingProfile;
        public CasingEffectProfile CasingProfile=>casingProfile;
        public void SetCasingProfile(CasingEffectProfile value)=>casingProfile=value;
        [SerializeField,InspectorName("Префаб летящей гранаты")] private SpriteRenderer grenadeFlight;
        public SpriteRenderer GrenadeFlight=>grenadeFlight;
        public void SetGrenadeFlight(SpriteRenderer value)=>grenadeFlight=value;
        public string Id=>definition.id;
        public void SetShotAnimation(WeaponShotClip value,Rect iconUv=default)
        {
            shotAnimation=value;
            spellIconUv=iconUv;
        }
        public void SetReloadAnimation(WeaponReloadClip value)=>reloadAnimation=value;
        public void SetPresentation(Remains.Presentation.WeaponView value)=>presentation=value;
        public WeaponDefinition CreateDefinition()
        {
            var result=StateJson.FromJson<WeaponDefinition>(StateJson.ToJson(definition));
            // Unity serializes absent arrays as empty arrays; both mean no authored melee motion.
            if(result.meleeMotion?.Length==0) result.meleeMotion=null;
            return result;
        }
        public void SetDefinition(WeaponDefinition value)=>definition=StateJson.FromJson<WeaponDefinition>(StateJson.ToJson(value));
        private void OnValidate()
        {
            if(!float.IsFinite(muzzleFlashGain) || muzzleFlashGain<0)
            {Debug.LogWarning($"Оружие {name}: неверный множитель света вспышки {muzzleFlashGain}.",this);muzzleFlashGain=0;}
            if(definition==null || string.IsNullOrWhiteSpace(definition.id))
            {Debug.LogWarning($"Оружие {name}: задайте стабильный ID определения.",this);return;}
            try {WeaponCatalogLoader.Validate(CreateDefinition(),"ассет "+name);}
            catch(System.IO.InvalidDataException error) {Debug.LogWarning(error.Message,this);}
            if(!ReferenceEquals(casingProfile,null))
            {
                try
                {
                    casingProfile.Validate("оружие "+definition.id);
                    if(definition.projectileSpeed<=0)throw new System.InvalidOperationException("Гильза задана не для дальнего выстрела: weapon="+definition.id);
                }
                catch(System.InvalidOperationException error){Debug.LogWarning(error.Message,this);}
            }
            if(reloadAnimation!=null)
            {
                try
                {
                    if(!definition.UsesMagazine || definition.rechargeSeconds>0 || definition.reloadSeconds<=0)
                        throw new System.InvalidOperationException($"Оружие {definition.id}: анимация перезарядки задана без магазина с ручной перезарядкой или без времени перезарядки.");
                    reloadAnimation.ValidateAgainst(presentation==null?(CatalogSpriteReference)null:presentation.RestReference);
                }
                catch(System.InvalidOperationException error) {Debug.LogWarning(error.Message,this);}
            }
        }
    }
}
