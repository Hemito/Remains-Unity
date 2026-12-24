using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    [DefaultExecutionOrder(1000)] // Read the same completed runtime projection as weapon/item visuals.
    public sealed class AtlasActorVisual : ActorVisual
    {
        private const float InvertedLift=.8f;
        private Material skyMaterial;
        private NecromancerAppearance necromancer;
        [SerializeField,InspectorName("Бортовые установки")] private ThunderBatteryView battery;
        public void SetBattery(ThunderBatteryView value)=>battery=value;
        private void OnDestroy()
        {
            necromancer?.Release(view);
            if(skyMaterial)Destroy(skyMaterial);
        }
        static readonly int Infrared=Shader.PropertyToID("_RemainsInfrared");
        // A received snapshot replaces an unarmed creature's state with an older pose time (a sleeping creature does
        // not send its state): the same pose then rewinds. The drawn phase keeps going from where it was; a new pose
        // or a pause (time standing still) is followed exactly. Armed types keep the exact phase (weapon sockets).
        private string phasePose;private uint phaseSequence;private float lastPoseTime,phaseOffset;
        private float DrawnPoseTime(string pose)
        {
            if(ZombieRevival.Rising(state) || ActorTypes.Get(state.actorType).hasWeapon) return state.poseTime;
            if(pose!=phasePose || state.poseSequence!=phaseSequence) {phasePose=pose;phaseSequence=state.poseSequence;phaseOffset=0;}
            else if(state.poseTime<lastPoseTime-.0001f && !state.climbing) phaseOffset+=lastPoseTime-state.poseTime;
            lastPoseTime=state.poseTime;
            return state.poseTime+phaseOffset;
        }
        private bool wasInverted,wasClinging;
        // A ball that turns as it rolls (UnitRoller.animate: osn.rotation += dx × 1.5° a frame, dx in px per frame, kept in
        // the air): about its body centre, from its replicated velocity — appearance only, from a random first angle.
        [SerializeField,InspectorName("Катится (поворот по скорости)")] private bool rolls;
        public const float RollDegreesPerMetre=50f*1.5f;
        private float rollAngle=float.NaN;
        private bool banks,fish;
        private float bankAngle;
        public void ConfigureRolling(bool value)=>rolls=value;
        public bool Rolls=>rolls;
        private sealed class Clip
        {
            public Sprite[] frames;public AtlasActorClip definition;public Vector2[] verticalBounds;
            public Sprite Sample(ActorState actor,float time)
            {
                return frames[ActorPose.IsTacticallyProne(actor) || definition.UsesMotion && !actor.down?
                    definition.Sample(actor):definition.FrameIndex(time,ActorPose.StationaryClimb(actor))];
            }
        }
        private sealed class Artwork
        {public string resource;public bool facesLeft;public readonly Dictionary<string,Clip> clips=new(StringComparer.Ordinal);}
        private static readonly Dictionary<string,Artwork> cache=new(StringComparer.Ordinal);
        private ActorState state;
        private Func<ActorState,bool> inVisibleArea;
        private bool culled;
        private AlicornCloak cloak;
        public void ConfigureVisibleArea(Func<ActorState,bool> test)=>inVisibleArea=test;
        [SerializeField,InspectorName("Основной спрайт")] private SpriteRenderer view;
        [SerializeField,InspectorName("Подвижная лапа с оружием")] private SpriteRenderer arm;
        [SerializeField,InspectorName("Защитное поле")] private ActorShield shield;
        public void SetShield(ActorShield field)=>shield=field;
        public void SetArm(SpriteRenderer renderer)=>arm=renderer;
        public void SetRenderer(SpriteRenderer renderer)=>view=renderer;
        private bool generatedView;
        private HeldPropGlow heldGlow,arrivalGlow;
        private static Color ArrivalColor(float strength)=>new(170f/255,221f/255,1,strength);
        private void DrawArrival(float strength)
        {
            AlicornCloak.Apply(view,1-strength);
            if(arm)AlicornCloak.Apply(arm,1-strength);
            if(arrivalGlow==null)return;
            if(strength<=0)
            {
                arrivalGlow.Draw(false);
                var child=arrivalGlow.gameObject;
                arrivalGlow=null;
                if(Application.isPlaying)Destroy(child);else DestroyImmediate(child);
                return;
            }
            arrivalGlow.SetArrivalStrength(ArrivalColor(strength));
            arrivalGlow.Draw(view.enabled);
        }
        private string heldRejection;
        public bool HeldGlowVisible=>heldGlow!=null && heldGlow.Visible;
        public override void SetMemoryLayer(int layer)
        {
            ExplorationMemory.SetDetail(view,layer);
            if(battery)battery.Memory(layer);
            if(arm)ExplorationMemory.SetDetail(arm,layer);
            if(shield)ExplorationMemory.SetDetail(shield.Surface,layer);
        }
        public override void ApplyHeldAppearance(HeldPropColorSource colors)
        {
            bool active=state!=null && ActorHoldRules.Active(state);
            if(!active) {heldGlow?.Draw(false);heldRejection=null;return;}
            Color color=default;string reason=null;
            if(colors==null || !colors.TryResolve(state,out color,out reason))
            {
                heldGlow?.Draw(false);
                string rejection=colors==null?"Нет источника цвета держателя.":reason;
                if(heldRejection!=rejection) Debug.LogWarning($"Свечение тела {state.id}, type={state.actorType}, holder={state.hold.holder}: {rejection} Свечение пропущено.",this);
                heldRejection=rejection;return;
            }
            heldRejection=null;
            color.a=.7f;
            if(heldGlow==null)
            {
                var frames=new List<Sprite>();
                foreach(var clip in artwork.clips.Values) frames.AddRange(clip.frames);
                var child=new GameObject("Свечение удерживаемого тела");child.transform.SetParent(view.transform,false);
                heldGlow=child.AddComponent<HeldPropGlow>();heldGlow.Initialize(view,color,.08f,frames.ToArray());
                heldGlow.Renderer.forceRenderingOff=culled;
            }
            heldGlow.SetColor(color);heldGlow.SetFrame(view.sprite);heldGlow.Draw(view.enabled);
        }
        [SerializeField,HideInInspector] private bool customDeadPresentation;
        [SerializeField,HideInInspector] private bool deadFlipY;
        [SerializeField,HideInInspector] private float deadLift;
        [SerializeField,HideInInspector] private bool fitDeadToFrame;
        public void ConfigureDeadPresentation(bool flipY,float lift)
        {
            if(!float.IsFinite(lift)) throw new InvalidOperationException("Некорректное смещение изображения тела: "+name);
            customDeadPresentation=true;deadFlipY=flipY;deadLift=lift;fitDeadToFrame=true;
        }
        private Artwork artwork;
        private string artworkKey,missingPose;
        public string Resource=>artwork?.resource;
        public override string ActorId=>state?.id;
        internal bool TryGetFormLight(out Vector2 position)
        {
            position=default;
            if(!SmallForm || state==null || state.down || !gameObject.activeInHierarchy || !RatForm.Active(state))return false;
            position=state.Position+Vector2.up*(RatForm.Hull.height*.5f);
            return true;
        }
        public override bool TryGetDrawnBounds(out Bounds bounds)=>ActorArtworkBounds.TryVisibleSprite(view,out bounds);
        public override void AppendLightOccluders(List<LightOccluder> output)=>AppendSpriteOccluder(view,output);

        public override void Bind(ActorState actor)
        {
            if(state==null || state.id!=actor.id || state.actorType!=actor.actorType)
            {
                if(banks || fish)transform.rotation=Quaternion.identity;
                bankAngle=0;
            }
            state=actor;var type=ActorTypes.Get(SmallForm?"rat":actor.actorType);string key=type.artwork;
            banks=type.behavior==NpcCreatureBehaviours.Vortex;
            fish=type.behavior==NpcCreatureBehaviours.Fish;
            if(view==null) {view=gameObject.AddComponent<SpriteRenderer>();view.sortingOrder=WorldVisualOrderPolicy.ActorPartOrder;generatedView=true;}
            if(artworkKey!=key)
            {
                if(heldGlow!=null) {heldGlow.Draw(false);Destroy(heldGlow.gameObject);heldGlow=null;}
                if(string.IsNullOrEmpty(key)) throw new InvalidOperationException($"Нет атласа актёра: {actor.id}, type={actor.actorType}.");
                if(!cache.TryGetValue(key,out artwork)) {artwork=Load(key);cache.Add(key,artwork);}
                necromancer?.Release(view);
                necromancer=null;
                if(actor.actorType=="bossnecr")
                {
                    necromancer=new NecromancerAppearance();
                    foreach(var pose in artwork.clips.Values)
                        foreach(var sprite in pose.frames)necromancer.Prepare(sprite);
                }
                artworkKey=key;
            }
            if(battery)battery.Prepare();
            Draw();
            float strength=AlarmArrival.Glow(actor);
            if(strength>0 && arrivalGlow==null && view.enabled && view.sprite!=null)
            {
                // На время появления исходная поза неподвижна. Готовим один кадр при привязке.
                var child=new GameObject("Появление подкрепления");
                child.transform.SetParent(view.transform,false);
                arrivalGlow=child.AddComponent<HeldPropGlow>();
                arrivalGlow.Initialize(view,ArrivalColor(strength),.4f);
                arrivalGlow.SetArrivalStrength(ArrivalColor(strength));
                arrivalGlow.Renderer.forceRenderingOff=culled;
                arrivalGlow.Draw(true);
            }
        }
        private static Artwork Load(string key)
        {
            var saved=GameAssets.Load<AtlasSpriteAsset>(key);
            var data=AtlasAnimationData.Get(key);
            if(data==null || string.IsNullOrEmpty(data.resource) || data.clips==null || data.clips.Length==0 ||
                data.cellWidth<=0 || data.cellHeight<=0 || !float.IsFinite(data.pixelsPerUnit) || data.pixelsPerUnit<=0 ||
                !float.IsFinite(data.pivotX) || !float.IsFinite(data.pivotY) || data.pivotX<0 || data.pivotX>1 || data.pivotY<0 || data.pivotY>1)
                throw new InvalidOperationException("Некорректное описание атласа: "+key);
            var texture=saved!=null?saved.Texture:GameAssets.Load<Texture2D>(data.resource);
            if(texture==null || texture.width!=data.width || texture.height!=data.height ||
                data.width%data.cellWidth!=0 || data.height%data.cellHeight!=0)
                throw new InvalidOperationException($"Неверный размер атласа: {key}, resource={data.resource}, expected={data.width}x{data.height}.");
            var result=new Artwork {resource=data.resource,facesLeft=data.facesLeft};
            foreach(var entry in data.clips)
            {
                if(entry==null || string.IsNullOrEmpty(entry.pose) || result.clips.ContainsKey(entry.pose) || entry.row<0 ||
                    entry.row>=data.height/data.cellHeight || entry.count<1 || entry.column<0 || entry.column+entry.count>data.width/data.cellWidth ||
                    !float.IsFinite(entry.framesPerSecond) || entry.framesPerSecond<=0)
                    throw new InvalidOperationException($"Некорректный клип атласа: {key}, pose={entry?.pose}.");
                var clip=new Clip {frames=saved!=null?saved.Frames(entry.pose):new Sprite[entry.count],definition=entry};
                if(saved!=null && saved.HasOpaqueVerticalBounds) clip.verticalBounds=saved.OpaqueVerticalBounds(entry.pose);
                for(int frame=0;saved==null && frame<entry.count;frame++)
                {
                    var sprite=Sprite.Create(texture,new Rect((entry.column+frame)*data.cellWidth,data.height-(entry.row+1)*data.cellHeight,data.cellWidth,data.cellHeight),
                        new Vector2(data.pivotX,data.pivotY),data.pixelsPerUnit);
                    sprite.name=$"{entry.pose}:{frame}";clip.frames[frame]=sprite;
                }
                foreach(var sprite in clip.frames) SpriteArtworkMaterial.Prepare(sprite);
                result.clips.Add(entry.pose,clip);
            }
            return result;
        }
        private void Update()
        {
            if(state==null) return;
            using var section=Remains.Diagnostics.FrameHitchLog.Section("AtlasActorVisual.Update");
            bool hidden=inVisibleArea!=null && !inVisibleArea(state);
            if(hidden!=culled)
            {
                culled=hidden;view.forceRenderingOff=hidden;
                if(battery && hidden)battery.Draw(state,false);
                if(arm)arm.forceRenderingOff=hidden;
                if(shield)shield.Surface.forceRenderingOff=hidden;
                if(heldGlow!=null) heldGlow.Renderer.forceRenderingOff=hidden;
                if(arrivalGlow!=null) arrivalGlow.Renderer.forceRenderingOff=hidden;
            }
            if(!hidden) Draw();
        }
        public void Draw()
        {
            var canonical=state;state=ProjectState(state);
            try {DrawProjected();}
            finally {state=canonical;}
        }
        private bool flattened;
        private Vector3 originalScale;
        private void DrawProjected()
        {
            bool flatten=!state.down && ConcealedSlime.Stationary(state);
            if(flatten!=flattened)
            {
                if(flatten)originalScale=transform.localScale;
                transform.localScale=flatten?Vector3.Scale(originalScale,new Vector3(1,.5f,1)):originalScale;
                flattened=flatten;
            }
            bool hidden=ActorPresence.Hidden(state) || (!state.down &&
                (state.creature?.necromancer?.ward==NecromancerCombat.Ward.Invisible ||
                 state.creature?.alicorn?.Vanished==true && Shader.GetGlobalFloat(Infrared)==0));
            if(state.actorType=="alicorn1")
            {
                float opacity=cloak.Sample(state,Shader.GetGlobalFloat(Infrared)!=0,Time.timeAsDouble);
                AlicornCloak.Apply(view,opacity);
                if(shield)AlicornCloak.Apply(shield.Surface,opacity);
                hidden|=opacity<=0;
            }
            if(arrivalGlow!=null || AlarmArrival.Glow(state)>0)DrawArrival(AlarmArrival.Glow(state));
            if(arm && (hidden || state.down || state.health<=0 || string.IsNullOrEmpty(state.weapon)))arm.enabled=false;
            if(view.enabled==hidden) view.enabled=!hidden;
            if(shield)shield.Draw(state,!hidden,Time.timeAsDouble);
            if(battery && hidden)battery.Draw(state,false);
            if(hidden) return;
            // A creature hanging upside down (slime on a ceiling, UnitSlime.setVisPos) is drawn turned over, 0.8 m higher.
            bool inverted=state.creature?.inverted==true && !state.down;
            transform.position=state.Position+Vector2.up*(state.down?deadLift:inverted?InvertedLift:Anatomy.ProneLift(state));view.flipX=(state.facing<0)!=artwork.facesLeft;
            if(customDeadPresentation)view.flipY=state.down && deadFlipY;
            if(inverted) view.flipY=true;
            else if(wasInverted) view.flipY=customDeadPresentation && state.down && deadFlipY;
            wasInverted=inverted;
            // A spider mine clinging to a ceiling or a wall (UnitMsp.setVisPos) is drawn turned with its feet to it: at the
            // top of its body turned over, or at the wall side of it turned a quarter.
            int cling=state.down?NpcCreatureState.NoCling:state.creature?.cling??NpcCreatureState.NoCling;
            if(cling!=NpcCreatureState.NoCling)
            {
                var hull=Anatomy.Movement(state);
                transform.position=state.Position+(cling==NpcCreatureState.Ceiling?Vector2.up*hull.height:
                    new Vector2(cling==NpcCreatureState.LeftWall?-hull.width*.5f:hull.width*.5f,hull.height*.5f));
                transform.rotation=Quaternion.Euler(0,0,cling==NpcCreatureState.Ceiling?180:cling==NpcCreatureState.LeftWall?-90:90);
            }
            else if(state.actorType is Transmitter.Ceiling or Transmitter.Wall)
            {
                transform.position=state.Position+Vector2.up*.3f;
                transform.rotation=state.actorType==Transmitter.Ceiling?Quaternion.Euler(0,0,-90):Quaternion.identity;
            }
            else if(state.actorType==ScytheFlight.Type)
            {
                var turn=Quaternion.Euler(0,0,ScytheFlight.Rotation(state.poseTime));
                var centre=Vector2.up*(Anatomy.Movement(state).height*.5f);
                transform.rotation=turn;
                transform.position=state.Position+centre-(Vector2)(turn*centre);
            }
            else if(banks || fish)
            {
                // Source tilt is 2.5 degrees per horizontal pixel/frame at 30 Hz, with 1/4 smoothing.
                float desired=-state.vx*(50f/30f)*2.5f;
                // UnitFish.animate turns osn about the centre, 3° per px/tick in water, 4° on land.
                bankAngle=state.down?0:fish?state.facing*state.vy*(50f/30f)*(ActorPose.Clip(state)=="jump"?4f:3f):
                    Mathf.Lerp(bankAngle,desired,1-Mathf.Pow(.75f,Time.deltaTime*30));
                var turn=Quaternion.Euler(0,0,bankAngle);
                var centre=Vector2.up*(Anatomy.Movement(state).height*.5f);
                transform.rotation=turn;transform.position+= (Vector3)(centre-(Vector2)(turn*centre));
            }
            else if(rolls && !state.down)
            {
                if(float.IsNaN(rollAngle)) rollAngle=UnityEngine.Random.value*360;
                rollAngle=Mathf.Repeat(rollAngle-state.vx*RollDegreesPerMetre*Time.deltaTime,360);
                var turn=Quaternion.Euler(0,0,rollAngle);var centre=Vector2.up*(Anatomy.Movement(state).height*.5f);
                transform.rotation=turn;transform.position=state.Position+centre-(Vector2)(turn*centre);
            }
            else if(wasClinging || rolls) transform.rotation=Quaternion.identity;
            wasClinging=cling!=NpcCreatureState.NoCling;
            bool rising=NecromancerCombat.Recovering(state);
            bool casting=state is {actorType:"bossnecr",down:false} && state.creature?.necromancer?.phase==NecromancerCombat.Phase.Burst;
            string pose=rising?"down":casting?"attack":MachineDestruction.Pending(state)?"idle":SmallForm?RatForm.Pose(state):ActorPose.Clip(state);
            if(!artwork.clips.TryGetValue(pose,out var clip))
            {
                if(missingPose!=pose) Debug.LogWarning($"Нет позы атласа: actor={state.id}, artwork={artworkKey}, pose={pose}. Отображение пропущено.",this);
                missingPose=pose;view.enabled=false;if(shield)shield.Surface.enabled=false;if(arm)arm.enabled=false;heldGlow?.Draw(false);return;
            }
            missingPose=null;view.enabled=true;if(flatten && clip.frames.Length<2)
                throw new InvalidOperationException($"Нет второго кадра скрытой слизи: {state.id}, атлас {artworkKey}, поза {pose}.");
            float poseTime=rising?(NecromancerCombat.RevivalTicks-state.creature.necromancer.ticks)/30f:
                casting?(NecromancerCombat.BurstTicks-state.creature.necromancer.ticks)/30f:DrawnPoseTime(pose);
            var sprite=flatten?clip.frames[1]:clip.Sample(state,poseTime);
            if(MachineDestruction.Pending(state))
            {
                float remaining=(float)state.creature.breakup;
                float amplitude=MachineDestruction.Shake(remaining);
                int frame=Mathf.CeilToInt(remaining);
                transform.position=state.Position+new Vector2(Mathf.Sin(frame*77.1f),Mathf.Cos(frame*13.7f))*(amplitude*.5f);
                view.flipY=false;
            }
            else if(state.down && fitDeadToFrame)
            {
                if(clip.verticalBounds==null) throw new InvalidOperationException($"Не подготовлена опора изображения тела: actor={state.id}, atlas={artworkKey}, pose={pose}.");
                int frame=Array.IndexOf(clip.frames,sprite);
                float offset=DeadFrameOffset(clip.verticalBounds[frame],view.flipY);
                transform.position=state.Position+Vector2.up*offset;
            }
            if(arm && !state.down && state.health>0 && !string.IsNullOrEmpty(state.weapon))
            {
                arm.transform.position=AtlasWeaponSockets.Anchor(state);
                arm.transform.rotation=Quaternion.Euler(0,0,state.weaponAngle);
                arm.flipY=state.weaponFlipY;
                arm.enabled=true;
            }
            if(view.sprite!=sprite)
            {if(generatedView) SpriteArtworkMaterial.Apply(view,sprite);else view.sprite=sprite;}
            necromancer?.Draw(view,state);
            if(!skyMaterial && ThunderFlight.Of(state) is {} ship)
            {
                var sky=ship.Sky;
                skyMaterial=new Material(view.sharedMaterial);
                skyMaterial.EnableKeyword("REMAINS_SKY");
                skyMaterial.SetVector("_SkyBounds",new Vector4(sky.xMin,sky.yMin,sky.xMax,sky.yMax));
                view.sharedMaterial=skyMaterial;
                transform.localScale=new Vector3(ship.HullWidth/sprite.bounds.size.x,ship.HullHeight/sprite.bounds.size.y,1);
                if(battery)battery.Fit(skyMaterial,transform.localScale.x/ship.Scale);
            }
            if(battery)battery.Draw(state,!culled);
            if(heldGlow!=null)
            {
                heldGlow.SetFrame(sprite);
                heldGlow.Draw(ActorHoldRules.Active(state) && heldRejection==null);
            }
        }
        public static float DeadFrameOffset(Vector2 verticalBounds,bool flipped)=>flipped?verticalBounds.y:-verticalBounds.x;
    }
}
