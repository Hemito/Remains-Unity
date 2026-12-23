using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using UnityEngine;
using UnityEngine.Rendering;
using Remains.Content;

namespace Remains.Presentation
{
    // A compiled cache is shared by every pony. No asset lookup or mesh rebuild in Update.
    [RequireComponent(typeof(SortingGroup))]
    public sealed class PonyVisual : ActorVisual
    {

        [SerializeField,HideInInspector] private List<MeshFilter> filters = new();
        [SerializeField,HideInInspector] private List<MeshRenderer> renderers = new();
        [SerializeField,HideInInspector] private bool authoredStructure;
        public void UseAuthoredStructure()=>authoredStructure=true;
        private ActorState state;
        private SpriteRenderer chain;
        [SerializeField,InspectorName("Защитное заклинание")] private ActorShield shield;
        public void SetShield(ActorShield field)=>shield=field;
        private readonly HeldActorAppearance heldAppearance=new();
        private bool cloaked;
        private Color BodyTint(Color color)
        {
            var result=heldAppearance.Tint(color);
            if(cloaked)result.a*=.5f;
            return result;
        }
        public bool HeldGlowVisible=>heldAppearance.Active && hasDrawnBounds && gameObject.activeInHierarchy;
        private int memoryParts;
        private int memoryLayer;
        public override void SetMemoryLayer(int layer)
        {
            if(memoryLayer!=layer)
            {
                memoryLayer=layer;memoryParts=0;
                if(shield)ExplorationMemory.SetDetail(shield.Surface,layer);
            }
            for(;memoryParts<renderers.Count;memoryParts++)
                ExplorationMemory.SetDetail(renderers[memoryParts],layer);
        }
        public override void ApplyHeldAppearance(HeldPropColorSource colors)
        {
            if(!heldAppearance.Apply(state,colors,this) || drawnParts==null || !appearance.HasValue)return;
            for(int i=0;i<drawnParts.Length;i++)
            {
                if(PonyMagicRenderRoles.Contains(drawnParts[i]))continue;
                var tint=properties;
                if(drawnGaze!=Vector2.zero && i==pupil)
                {
                    tint=gazeBlock;
                    renderers[i].GetPropertyBlock(tint);
                }
                tint.SetColor("_Color",BodyTint(PonyAppearance.Tint(drawnParts[i].slot,appearance.Value)));
                tint.SetFloat("_Emission",heldAppearance.Active || drawnParts[i].slot=="magic"?1:0);
                renderers[i].SetPropertyBlock(tint);
            }
        }
        private string pose;
        private int frame = -1;
        private MaterialPropertyBlock properties;
        private PonyAppearanceKey? appearance;
        private WearableDrawPlan drawPlan;
        private PonyRigDrawPlan rigPlan;
        [SerializeField,HideInInspector] private Transform[] rigOuter=new Transform[17],rigInner=new Transform[17];
        private bool drawPlanDirty;
        public WearableDrawPlan CurrentDrawPlan=>drawPlan;
        private Bounds drawnBounds;
        private bool hasDrawnBounds;
        private IPonyMagicActivitySource magicSource;
        // Detached asset previews intentionally show the complete authored glow.
        // A live world always installs its confirmed source before Bind/Draw.
        private float previewMagicOpacity=1;
        private bool magicDirty=true,hornObstructed;
        private int magicRoleVersion=-1;
        private PonyRenderPart[] drawnParts;
        private readonly PonyNestedBlinkClock blink=new();
        private Vector2 drawnGaze;
        private int eyeWhite=-1,pupil=-1;
        private PonyRigDrawPlan.Frame viewpointRig;
        private MaterialPropertyBlock gazeBlock;
        private readonly PonyAmbientClock ambient=new();
        private PonyRigDrawPlan.Frame drawnRig;
        private int lastAmbientClip=-2,lastAmbientFrame=-1,lastDamage;
        private float alertRemaining;
        private PonyHeadLook headLook;
        private float? cursorY;
        private float drawnPitch;
        public void SetLookTarget(float? worldY)=>cursorY=worldY;
        public PonyFacialExpression DrawnExpression {get;private set;}
        public string DrawnIdle {get;private set;}
        public bool DrawnEyeClosed {get;private set;}
        public bool TryGetEyeCenter(out Vector2 center)
        {
            center=default;
            if(drawnParts==null || viewpointRig==null || viewpointRig.EyeNode<0 || !gameObject.activeInHierarchy)return false;
            center=rigInner[viewpointRig.EyeNode].TransformPoint(viewpointRig.EyeLocal);
            return true;
        }
        public bool UsesMagicPreview=>magicSource==null;
        public PonyMagicActivity DrawnMagicActivity {get;private set;}
        public void ConfigureMagicSource(IPonyMagicActivitySource source)
        {magicSource=source??throw new ArgumentNullException(nameof(source));magicDirty=true;}
        public void ConfigureMagicPreview(float opacity)
        {
            if(!float.IsFinite(opacity) || opacity<0 || opacity>1) throw new ArgumentOutOfRangeException(nameof(opacity));
            magicSource=null;previewMagicOpacity=opacity;hornObstructed=false;magicDirty=true;
        }
        public bool TryGetMagicRenderer(out MeshRenderer renderer)
        {
            if(drawnParts!=null) for(int i=0;i<drawnParts.Length;i++)
                if(PonyMagicRenderRoles.Contains(drawnParts[i])) {renderer=renderers[i];return true;}
            renderer=null;return false;
        }
        // Completed rendered horn pose, including authored rig, affine deformation, wardrobe and facing.
        // Preview glow has no gameplay/world emitter. The same confirmed activity controls pixels and light.
        public bool TryGetHornLightPose(out Vector2 position,out Color color,out float opacity)
        {
            position=default;color=default;opacity=0;
            if(UsesMagicPreview || !appearance.HasValue || !gameObject.activeInHierarchy || drawnParts==null || DrawnMagicActivity.Opacity<=0)return false;
            bool found=false;Bounds bounds=default;
            for(int i=0;i<drawnParts.Length;i++)
            {
                var renderer=renderers[i];
                if(!PonyMagicRenderRoles.Contains(drawnParts[i]) || !renderer.enabled || renderer.forceRenderingOff ||
                    !renderer.gameObject.activeInHierarchy || filters[i].sharedMesh==null)continue;
                if(!found){bounds=renderer.bounds;found=true;}else bounds.Encapsulate(renderer.bounds);
            }
            if(!found)return false;
            position=bounds.center;color=PonyAppearance.Tint("magic",appearance.Value);opacity=DrawnMagicActivity.Opacity;return true;
        }
        internal bool HornObstructed(RoomLayout room,Vector2 position)
        {
            Vector2 body=transform.position;
            return room!=null && !RoomVisibility.Clear(room,body+Vector2.up*(Anatomy.Movement(state).height*.5f),position);
        }
        internal void SetHornObstructed(bool obstructed)
        {
            if(hornObstructed==obstructed) return;
            hornObstructed=obstructed;magicDirty=true;
            if(appearance.HasValue) RefreshMagic(appearance.Value);
        }
        public int DrawnPartCount {get;private set;}
        public override void AppendLightOccluders(List<LightOccluder> output)
        {
            if(!gameObject.activeInHierarchy || drawnParts==null) return;
            for(int i=0;i<drawnParts.Length;i++)
            {
                var renderer=renderers[i];
                if(PonyMagicRenderRoles.Contains(drawnParts[i]) || !renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy) continue;
                var mesh=filters[i].sharedMesh;
                if(mesh==null) continue;
                output.Add(new LightOccluder(mesh,renderer.sharedMaterial.GetTexture("_MainTex"),renderer.transform.localToWorldMatrix));
            }
        }
        public override bool TryGetDrawnBounds(out Bounds bounds)
        {bounds=drawnBounds;return hasDrawnBounds && gameObject.activeInHierarchy;}
        public override string ActorId=>state?.id;
        public string DrawnClip=>pose;
        public int DrawnFrame=>frame;
        public float DrawnTime {get;private set;}
        public int DrawOrder
        {
            get => GetComponent<SortingGroup>().sortingOrder;
            set => GetComponent<SortingGroup>().sortingOrder=value;
        }

        public static void Prepare()=>PonyRenderSelection.Prepare();
        public static Bounds CameraBounds(ActorState actor)=>PonyRenderSelection.CameraBounds(actor);
        public static Bounds WorldBounds(ActorState actor)=>PonyRenderSelection.WorldBounds(actor);

        public override void Bind(ActorState actor)
        {
            // A replacement snapshot of the same actor has not changed the visible
            // meshes yet. Keep their actual bounds/frame until the next DrawPose.
            if(string.IsNullOrEmpty(actor?.id) || actor.id!=state?.id)
            {appearance=null;frame=-1;hasDrawnBounds=false;DrawnPartCount=0;drawnParts=null;magicDirty=true;lastDamage=actor?.damageSequence??0;alertRemaining=0;drawnRig=null;lastAmbientClip=-2;cursorY=null;headLook=default;}
            state = actor;
            if(actor is {player:true} && !chain)chain=FetterView.Create(transform);
            if(chain)chain.enabled=false;
            if(actor!=null){blink.Bind(actor.id);PonyGaze.Prepare();}
            var prepared=actor==null?null:PonyRenderSelection.PrepareEquipment(actor);
            // Preparing a different wardrobe does not draw it. Keep the published
            // frame/mesh metadata truthful until the next actual DrawPose, while
            // ensuring a stationary pose still applies the new plan then.
            if(!ReferenceEquals(drawPlan,prepared)) {drawPlan=prepared;drawPlanDirty=true;}
            if(prepared!=null)
            {
                rigPlan=PonyRigDrawPlan.Prepare(prepared);
                PonyAmbientMotion.Prepare(rigPlan.Get("idle",0).Nodes);ambient.Bind(actor.id,PonyAmbientMotion.Bank);
            }
            if(rigOuter?.Length!=17 || rigInner?.Length!=17)throw new InvalidOperationException($"Префаб пони {name}: требуется 17 пар гнёзд куклы.");
            int capacity = drawPlan?.Capacity??0;
            if(actor!=null && capacity==0) throw new InvalidOperationException("Графика пони не подготовлена перед созданием экземпляра.");
            if(authoredStructure)
            {
                if(filters.Count==0 || filters.Count!=renderers.Count)
                    throw new InvalidOperationException($"Префаб пони {name}: повреждён сохранённый пул частей filters={filters.Count}, renderers={renderers.Count}.");
                for(int i=0;i<filters.Count;i++)
                    if(filters[i]==null || renderers[i]==null || filters[i].transform!=renderers[i].transform || !filters[i].transform.IsChildOf(transform))
                        throw new InvalidOperationException($"Префаб пони {name}: повреждена ссылка на часть {i}.");
            }
            // A valid compiled mod may exceed the stock authored pool. Provision
            // on the explicit Bind event, after validating every authored link.
            // Unselected registered profiles never affect this actor's capacity.
            while (filters.Count < capacity)
            {
                var child = new GameObject("Часть пони"); child.transform.SetParent(transform, false);
                filters.Add(child.AddComponent<MeshFilter>());
                var renderer=child.AddComponent<MeshRenderer>();renderer.enabled=false;renderers.Add(renderer);
            }
            // Node composition is provisioned on Bind, never during pose sampling.
            for(int n=0;n<rigOuter.Length;n++)if(rigOuter[n]==null)
            {
                if(authoredStructure)throw new InvalidOperationException($"Префаб пони {name}: нет сохранённого гнезда куклы {n}.");
                var outer=new GameObject("Гнездо куклы "+n).transform;outer.SetParent(transform,false);
                var inner=new GameObject("Наклон гнезда").transform;inner.SetParent(outer,false);
                rigOuter[n]=outer;rigInner[n]=inner;
            }
            for(int n=0;n<17;n++)if(rigInner[n]==null || rigInner[n].parent!=rigOuter[n] || rigOuter[n].parent!=transform)
                throw new InvalidOperationException($"Префаб пони {name}: повреждена affine-пара гнезда {n}.");
        }
        public override void SetVisible(bool visible) => gameObject.SetActive(visible);
        private void Awake()
        {
            properties = new MaterialPropertyBlock();
            DrawOrder=WorldVisualOrderPolicy.ActorPartOrder;
        }

        // Draw only after the movement/pose contact decision for this frame.
        private void LateUpdate()
        {
            using var frameSection=Remains.Diagnostics.FrameHitchLog.Section("PonyVisual.LateUpdate");
            var canonical=state;state=ProjectState(state);
            try
            {
                if(state!=null)AdvanceNestedAnimation(Time.deltaTime);
                DrawPose(state?.poseTime??0);
            }
            finally {state=canonical;}
        }
        public void AdvanceNestedAnimation(float seconds)
        {
            if(state==null)return;
            bool awake=!ActorSessionRules.IsPassive(state) && state.health>0 && !state.down && !Waking;
            bool hiding=state.pose?.StartsWith("hide",StringComparison.Ordinal)??false;
            bool allowed=awake && !hiding;
            bool tracking=awake && state.player && !BedRest.Active(state) && !ActorHoldRules.Active(state);
            headLook.Advance(tracking?cursorY-state.y:null,hiding,seconds);
            if(lastDamage!=state.damageSequence){lastDamage=state.damageSequence;alertRemaining=.6f;}
            alertRemaining=Mathf.Max(0,alertRemaining-seconds);
            blink.Advance(seconds,allowed && !state.attackBusy && alertRemaining<=0);
            ambient.Advance(seconds,AllowsIdle());
        }
        private bool Waking=>state.player && state.pose is "down" or TunnelOpening.Rise;
        private bool AllowsIdle()=>state!=null && !ActorSessionRules.IsPassive(state) && state.health>0 && !state.down &&
            !BedRest.Active(state) && !ActorHoldRules.Active(state) && ActorPose.Clip(state)=="idle" &&
            Mathf.Abs(state.vx)<.01f && Mathf.Abs(state.vy)<.01f && !state.attackBusy && state.attackRemaining<=0;
        private PonyFacialExpression Expression(bool raw)=>raw?PonyFacialExpression.Neutral:
            state.health<=0 || state.down || ActorSessionRules.IsPassive(state)?PonyFacialExpression.Dead:
            state.attackBusy || alertRemaining>0?PonyFacialExpression.Alert:
            blink.Closed?PonyFacialExpression.Closed:PonyFacialExpression.Neutral;

        public void DrawPose(float sampleTime,bool rawClip=false)
        {
            if (state == null) return;
            DrawnTime=sampleTime;
            properties ??=new MaterialPropertyBlock();
            var body=PonyRenderSelection.ArtworkPosition(state);
            transform.position = new Vector3(body.x, body.y, 0);
            transform.localScale = new Vector3(state.facing, 1, 1);
            if(chain)FetterView.Draw(chain,state);
            if(shield)shield.Draw(state,!rawClip,Time.timeAsDouble);
            string next = ActorPose.Clip(state);
            if (!PonyRenderSelection.HasClip(next))
            {
                hasDrawnBounds=false;DrawnPartCount=0;
                Debug.LogWarning($"Нет анимации {next} для {state.id}; отображение пропущено.", this);
                gameObject.SetActive(false);
                return;
            }
            var nextAppearance=PonyAppearance.Snapshot(state);
            bool stealth=state.player && Stimulants.Scale(state.progression,"stealthMult")<1;
            if(cloaked!=stealth){cloaked=stealth;frame=-1;}
            if(!appearance.HasValue || !appearance.Value.Equals(nextAppearance)) {appearance=nextAppearance;frame=-1;}
            if (pose != next) { pose = next; frame = -1; }
            if(drawPlan==null) throw new InvalidOperationException("Нет подготовленного плана пони: actor="+state.id+".");
            if((drawPlan.HasEquipment || drawPlan.HeadStyleId!=CharacterAppearance.OriginalHeadStyleId || nextAppearance.HeadStyleId!=CharacterAppearance.OriginalHeadStyleId) &&
                !drawPlan.MatchesShape(nextAppearance))
                throw new InvalidOperationException($"Внешность снаряжения изменена без подготовки: actor={state.id}, head={nextAppearance.HeadStyleId}, hair={nextAppearance.HairStyle}, eyes={nextAppearance.EyeStyle}, secondary={nextAppearance.SecondaryEnabled}. Вызовите Bind при событии смены формы.");
            // Original-head bare selections retain all 60 precompiled choices.
            // Custom head/style and equipment events prepare their plans in Bind.
            int nextFrame = !rawClip && Waking && pose=="down"?PonyAnimationData.FrameIndex(pose,0,true):
                rawClip?PonyAnimationData.FrameIndex(pose,sampleTime,ActorPose.HoldsLastFrame(state),ActorPose.StationaryClimb(state)):PonyMotionFrames.Sample(state,sampleTime);
            var expression=!rawClip && Waking && !ActorSessionRules.IsPassive(state)
                ?(pose=="down" || TunnelOpening.EyesClosed(nextFrame)
                    ?PonyFacialExpression.Closed:PonyFacialExpression.Neutral)
                :Expression(rawClip);
            bool closed=expression==PonyFacialExpression.Closed;
            var frames = drawPlan.HasEquipment?drawPlan.Frames(pose,expression):PonyRenderSelection.Frames(nextAppearance,pose,expression);
            var gaze=!rawClip && !Waking && expression==PonyFacialExpression.Neutral?new Vector2(blink.GazeX,blink.GazeY):Vector2.zero;
            if (nextFrame == frame && DrawnExpression==expression && !drawPlanDirty && magicRoleVersion==PonyMagicRenderRoles.Version)
            {
                if(gaze!=drawnGaze)ApplyGaze(gaze);
                RefreshMotion(rawClip);RefreshMagic(nextAppearance);RefreshDrawnBounds();return;
            }
            frame = nextFrame;
            DrawnEyeClosed=closed;
            DrawnExpression=expression;
            var parts = frames[frame];
            var rig=drawPlan.HasEquipment?rigPlan.Get(pose,frame,expression):PonyRenderSelection.RigFrame(nextAppearance,pose,frame,expression);
            // Expressions replace eye meshes. Use the same pose's open-eye anchor on the live rig.
            viewpointRig=expression==PonyFacialExpression.Neutral?rig:
                drawPlan.HasEquipment?rigPlan.Get(pose,frame):PonyRenderSelection.RigFrame(nextAppearance,pose,frame);
            drawnRig=rig;lastAmbientClip=-2;RefreshMotion(rawClip);
            drawnParts=parts;
            eyeWhite=pupil=-1;
            for (int i = 0; i < renderers.Count; i++)
            {
                renderers[i].enabled = i < parts.Length && parts[i].visible;
                if (i >= parts.Length) continue;
                var parent=rigInner[rig.PartNodes[i]];
                if(filters[i].transform.parent!=parent)
                {
                    filters[i].transform.SetParent(parent,false);
                    filters[i].transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);filters[i].transform.localScale=Vector3.one;
                }
                filters[i].transform.localPosition=Vector3.zero;
                filters[i].sharedMesh = parts[i].mesh;
                renderers[i].sharedMaterial = parts[i].material;
                renderers[i].sortingOrder = i + WorldVisualOrderPolicy.ActorPartOrder;
                properties.SetColor("_Color", BodyTint(PonyAppearance.Tint(parts[i].slot,nextAppearance)));
                properties.SetFloat("_Emission",parts[i].slot=="magic" || heldAppearance.Active?1:0);
                renderers[i].SetPropertyBlock(properties);
                if(expression!=PonyFacialExpression.Neutral)continue;
                if(parts[i].sourceShape=="201" && PonyNestedEyeFrames.IsEyePart(parts[i]))eyeWhite=i;
                if(parts[i].sourceShape=="202" && parts[i].sourcePath?.Contains("/zrak/")==true)
                {
                    if(eyeWhite<0 || rig.PartNodes[eyeWhite]!=rig.PartNodes[i])
                        throw new InvalidOperationException($"Нет общей опоры зрачка и белка {state.id}/{pose}/{frame}/{parts[i].sourcePath}.");
                    pupil=i;
                }
            }
            drawnGaze=Vector2.zero;
            if(gaze!=Vector2.zero)ApplyGaze(gaze);
            drawPlanDirty=false;
            magicDirty=true;RefreshMagic(nextAppearance);
            RefreshDrawnBounds();
        }
        private void ApplyGaze(Vector2 gaze)
        {
            drawnGaze=gaze;
            if(pupil<0)return;
            var part=drawnParts[pupil];
            if(gaze!=Vector2.zero)
            {
                PonyGaze.Apply(drawnParts[eyeWhite],part,gaze,filters[pupil],renderers[pupil],gazeBlock??=new MaterialPropertyBlock());
                return;
            }
            filters[pupil].sharedMesh=part.mesh;
            renderers[pupil].sharedMaterial=part.material;
            properties.SetColor("_Color",BodyTint(PonyAppearance.Tint(part.slot,appearance.Value)));
            properties.SetFloat("_Emission",heldAppearance.Active?1:0);
            renderers[pupil].SetPropertyBlock(properties);
        }
        private void RefreshMotion(bool raw)
        {
            if(drawnRig==null)return;
            int clip=!raw && AllowsIdle() && ambient.Active?ambient.ClipIndex:-1;
            int motionFrame=clip>=0?ambient.Frame:-1;
            float pitch=raw || Waking?0:headLook.Pitch;
            bool refresh=lastAmbientClip!=clip || lastAmbientFrame!=motionFrame;
            if(!refresh && pitch==drawnPitch)return;
            drawnPitch=pitch;
            lastAmbientClip=clip;lastAmbientFrame=motionFrame;
            DrawnIdle=clip<0?null:PonyAmbientMotion.Bank.Clips[clip].id;
            var moving=clip<0?null:PonyAmbientMotion.Frame(clip,motionFrame);
            if(refresh)
            {
                for(int n=0;n<drawnRig.Nodes.Length;n++)
                {
                    var node=moving==null?drawnRig.Nodes[n].transform:moving[n];
                    rigOuter[n].SetLocalPositionAndRotation(node.position,node.rotation);
                    rigOuter[n].localScale=node.scale;
                    if(n!=drawnRig.HeadNode)rigInner[n].SetLocalPositionAndRotation(Vector3.zero,node.innerRotation);
                }
            }
            int head=drawnRig.HeadNode;
            if(head>=0)
            {
                var node=moving==null?drawnRig.Nodes[head].transform:moving[head];
                PonyHeadLook.Apply(rigInner[head],node.innerRotation,pitch);
            }
        }
        private void RefreshMagic(PonyAppearanceKey tint)
        {
            var activity=magicSource==null?new PonyMagicActivity(previewMagicOpacity,PonyMagicAction.None):magicSource.Get(state);
            float previous=DrawnMagicActivity.Opacity;DrawnMagicActivity=activity;
            if(!magicDirty && magicRoleVersion==PonyMagicRenderRoles.Version && activity.Opacity==previous) return;
            magicDirty=false;magicRoleVersion=PonyMagicRenderRoles.Version;
            if(drawnParts==null) return;
            for(int i=0;i<drawnParts.Length;i++)
            {
                var part=drawnParts[i];if(!PonyMagicRenderRoles.Contains(part)) continue;
                var color=PonyAppearance.Tint(part.slot,tint);color.a*=hornObstructed?0:activity.Opacity;
                properties.SetColor("_Color",color);properties.SetFloat("_Emission",1);
                renderers[i].enabled=part.visible && activity.Opacity>0;renderers[i].SetPropertyBlock(properties);
            }
        }
        private void RefreshDrawnBounds()
        {
            hasDrawnBounds=false;DrawnPartCount=0;
            // These references were authored/captured at Bind. Renderer bounds read
            // the final mesh and Transform, respecting disabled parts and facing.
            for(int i=0;i<renderers.Count;i++)
            {
                var renderer=renderers[i];
                if(!renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy || filters[i].sharedMesh==null) continue;
                var bounds=renderer.bounds;
                if(!hasDrawnBounds) {drawnBounds=bounds;hasDrawnBounds=true;}
                else drawnBounds.Encapsulate(bounds);
                DrawnPartCount++;
            }
        }
    }
}

