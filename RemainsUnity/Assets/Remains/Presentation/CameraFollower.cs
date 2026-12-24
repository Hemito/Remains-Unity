using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    public sealed class CameraFollower
    {
        private readonly Camera camera;
        private readonly CameraZoom zoom;
        private readonly CameraFollowMotion motion=new();
        readonly ChiefQuake quake=new();
        Vector3 lastShake;
        private bool oversizedWarning;
        private RoomLayout room;
        private string actorId,actorLevel;
        private int actorGeneration;
        private long actorLifecycle;
        private float previousHalfWidth,previousHalfHeight;
        private bool hasContext,framedSky;
        private float sceneWeight;
        private Vector2 sceneTarget;

        // A shared host can complete travel after Update, before the fog pass.
        // Do not mix the previous viewport with the new room's eyes.
        public bool Framed(ActorState actor,RoomLayout layout)=>
            hasContext && actor!=null && layout!=null && ReferenceEquals(room,layout) &&
            actorLevel==actor.level && actorId==actor.id && actorGeneration==actor.generation &&
            actorLifecycle==actor.lifecycleSequence &&
            framedSky==(actor.level=="thunder" && layout.IsOpenSkyAt(actor.Position));
        public RoomLayout Room
        {
            get=>room;
            set {if(!ReferenceEquals(room,value)) {room=value;ResetMotion();}}
        }
        public CameraFollower(Camera camera,RoomLayout room,CameraZoom zoom=null)
        {this.camera=RequireCamera(camera);this.zoom=zoom;Room=room;}
        // Explicit same-level teleports/recovery repairs must discard target history.
        // No distance/speed heuristic: fast continuous gameplay remains continuous.
        public void Pulse(float strength)=>quake.Pulse(strength);
        public void ResetMotion() {motion.Reset();hasContext=false;quake.Reset();lastShake=default;}
        public const float AnimationMargin=4;
        public Rect AnimationArea(ActorState actor)=>AnimationArea(PonyVisual.CameraBounds(actor),
            camera.orthographicSize*camera.aspect,camera.orthographicSize,camera.transform.position,
            hasContext && actorLevel==actor.level && actorId==actor.id && actorGeneration==actor.generation && actorLifecycle==actor.lifecycleSequence);
        // FrameAxis keeps the local envelope on screen. Expanding it by two half-extents covers every
        // possible framed center; retain the previous view during smooth following.
        public static Rect AnimationArea(Bounds local,float halfWidth,float halfHeight,Vector2 center,bool includePrevious)
        {
            if(!float.IsFinite(halfWidth) || !float.IsFinite(halfHeight) || halfWidth<=0 || halfHeight<=0)
                throw new System.ArgumentException($"Неверный размер области анимации камеры: {halfWidth}×{halfHeight}.");
            float left=local.min.x-2*halfWidth,right=local.max.x+2*halfWidth;
            float bottom=local.min.y-2*halfHeight,top=local.max.y+2*halfHeight;
            if(includePrevious)
            {left=Mathf.Min(left,center.x-halfWidth);right=Mathf.Max(right,center.x+halfWidth);
                bottom=Mathf.Min(bottom,center.y-halfHeight);top=Mathf.Max(top,center.y+halfHeight);}
            return Rect.MinMaxRect(left-AnimationMargin,bottom-AnimationMargin,right+AnimationMargin,top+AnimationMargin);
        }
        public static Camera RequireCamera(Camera value)
        {
            if(value==null) throw new System.InvalidOperationException("В сцене не назначена активная камера с тегом MainCamera.");
            if(!value.orthographic || !float.IsFinite(value.orthographicSize) || value.orthographicSize<=0)
                throw new System.InvalidOperationException($"Камера {value.name}: требуется ортографическая проекция с положительным конечным размером.");
            return value;
        }
        // A world cursor moves when the camera moves. Use the fixed screen displacement instead.
        public static Vector2 LookOffset(Vector2 pointer,Rect pixels,float halfWidth,float halfHeight)
        {
            if(pixels.width<=0 || pixels.height<=0 || !float.IsFinite(pointer.x) || !float.IsFinite(pointer.y))return Vector2.zero;
            var delta=pointer-pixels.center;
            return new Vector2(Mathf.Clamp(delta.x/pixels.width,-.5f,.5f)*halfWidth,
                Mathf.Clamp(delta.y/pixels.height,-.5f,.5f)*halfHeight);
        }
        public void Step(ActorState actor,float dt,Vector2? lookPointer=null,WorldState world=null,Vector2? focus=null)
        {
            Rect? sky=actor.level=="thunder" && room!=null && room.IsOpenSkyAt(actor.Position)
                ?room.BoundsAt(actor.Position):null;
            // Camera.showOn blends in/out in five original ticks. Keep the player in frame
            // even when a close gameplay zoom would put the boss beyond the edge.
            bool newContext=!hasContext || actorId!=actor.id || actorLevel!=actor.level ||
                actorGeneration!=actor.generation || actorLifecycle!=actor.lifecycleSequence;
            if(newContext || sky.HasValue)sceneWeight=0;
            if(focus.HasValue)sceneTarget=focus.Value;
            sceneWeight=Mathf.MoveTowards(sceneWeight,focus.HasValue?1:0,dt*6);
            float minimum=0;
            if(sceneWeight>0)
            {
                var delta=sceneTarget-actor.Position;
                minimum=.5f*sceneWeight*Mathf.Max((Mathf.Abs(delta.x)+5)/camera.aspect,Mathf.Abs(delta.y)+5);
            }
            zoom?.Frame(sky,minimum);
            float halfWidth=camera.orthographicSize*camera.aspect;
            if(newContext || previousHalfWidth!=halfWidth || previousHalfHeight!=camera.orthographicSize)
            {
                ResetMotion();hasContext=true;actorId=actor.id;actorLevel=actor.level;actorGeneration=actor.generation;
                actorLifecycle=actor.lifecycleSequence;previousHalfWidth=halfWidth;previousHalfHeight=camera.orthographicSize;
            }
            // Follow the movement anchor, not the sampled body: foot-fitted BodyPosition
            // steps with every walk frame and would shake the whole view on flat floor.
            // The visible pose stays framed by the body-placed envelope below.
            // Room edges do not constrain the view (user decision 2026-11-04, future fog of war).
            // A room-clamped target competed with framing the foot-fitted pose at the bottom edge.
            var target=new Vector3(actor.x,actor.y+1,-10);
            if(lookPointer.HasValue)
                target+=(Vector3)LookOffset(lookPointer.Value,camera.pixelRect,halfWidth,camera.orthographicSize);
            if(sceneWeight>0)
                target=Vector3.Lerp(target,new Vector3(sceneTarget.x,sceneTarget.y+1,-10),sceneWeight);
            // Teleports can change rooms without changing level. Start at the new anchor
            // even on a paused frame. Resizing the viewport alone keeps the old centre.
            var position=motion.Step(newContext?target:camera.transform.position-lastShake,target,dt);
            var unshaken=position;
            position+=(Vector3)quake.Sample(world,actor.level,dt);
            var bounds=PonyVisual.CameraBounds(actor);
            bool oversized=bounds.size.x>halfWidth*2-.3f || bounds.size.y>camera.orthographicSize*2-.3f;
            if(oversized && !oversizedWarning)
                Debug.LogWarning($"Поза не помещается в камеру: actor={actor.id}, bounds={bounds}, viewport={halfWidth*2}x{camera.orthographicSize*2}. Поза центрирована, требуется настройка масштаба камеры.");
            oversizedWarning=oversized;
            position.x=FrameAxis(position.x,bounds.min.x,bounds.max.x,halfWidth);
            position.y=FrameAxis(position.y,bounds.min.y,bounds.max.y,camera.orthographicSize);
            lastShake=position-new Vector3(FrameAxis(unshaken.x,bounds.min.x,bounds.max.x,halfWidth),
                FrameAxis(unshaken.y,bounds.min.y,bounds.max.y,camera.orthographicSize),position.z);
            if(sky.HasValue)
            {
                var arena=sky.Value;
                position.x=SkyAxis(position.x,arena.xMin,arena.xMax,halfWidth);
                position.y=SkyAxis(position.y,arena.yMin,arena.yMax,camera.orthographicSize);
                lastShake=default;
            }
            camera.transform.position=position;
            framedSky=sky.HasValue;
        }
        private static float SkyAxis(float value,float min,float max,float extent)=>
            max-min<=2*extent?(min+max)*.5f:Mathf.Clamp(value,min+extent,max-extent);

        // Keep the local character visible without constraining the view to room limits.
        // The complete animation envelope is compiled once with the visible meshes;
        // individual limb frames must never push the camera back and forth.
        public static float FrameAxis(float center,float minimum,float maximum,float halfSize)
        {
            const float margin=.15f;
            float lower=maximum-halfSize+margin,upper=minimum+halfSize-margin;
            return lower<=upper?Mathf.Clamp(center,lower,upper):(minimum+maximum)*.5f;
        }
    }
}
