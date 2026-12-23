using System;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Editor
{
    internal static class AirspaceCameraChecks
    {
        internal static void Run(RoomLayout room,Rect sky,Vector2 spawn,Vector2 deck)
        {
            // 72 bytes/pixel including the flash copies. At 8x the full arena alone
            // used more than the entire scene budget. A regular room stays at 8x.
            if(LevelLightView.WindowScale(340,210,8192)!=8 ||
                LevelLightView.WindowScale(1194,692,8192)!=2 ||
                LevelLightView.WindowScale(2300,640,4096)!=1)
                throw new InvalidOperationException("Неверная плотность света при смене масштаба камеры.");
            PonyVisual.Prepare();
            var obj=new GameObject("Проверка обзора воздушной арены");
            try
            {
                var camera=obj.AddComponent<Camera>();
                camera.enabled=false;
                camera.orthographic=true;
                camera.orthographicSize=5;
                int writes=0;
                var zoom=new CameraZoom(camera,CameraZoom.DefaultPercent,_=>writes++);
                var follow=new CameraFollower(camera,room,zoom);
                var actor=new ActorState {id="pilot",actorType="pony",player=true,connected=true,level="thunder",pose="jump"};
                actor.level="pis";
                actor.Position=new Vector2(367.59f,148.1f);
                follow.Step(actor,1f/30);
                actor.level="thunder";
                actor.Position=spawn;
                if(follow.Framed(actor,room))throw new InvalidOperationException("Старое окно обзора принято до первого кадра неба.");
                foreach(float aspect in new[]{4f/3,16f/9,43f/18,32f/9})
                {
                    camera.aspect=aspect;
                    foreach(var pos in new[]{spawn,sky.center,sky.min+Vector2.one,sky.max-Vector2.one})
                    {
                        actor.Position=pos;
                        follow.Step(actor,1f/30);
                        var half=new Vector2(aspect,1)*camera.orthographicSize;
                        if(!follow.Framed(actor,room) || Vector2.Distance(camera.transform.position,sky.center)>.001f ||
                            half.x+.001f<sky.width/2 || half.y+.001f<sky.height/2 ||
                            Mathf.Abs(Mathf.Min(half.x-sky.width/2,half.y-sky.height/2))>.001f)
                            throw new InvalidOperationException($"Обзор неба {sky}, экран {aspect}, камера {camera.transform.position}, охват {half}.");
                    }
                }
                zoom.Save(100);
                follow.Step(actor,1f/30);
                if(camera.orthographicSize>=sky.height/2 || camera.orthographicSize<=5)
                    throw new InvalidOperationException("Не работает приближение в небе.");
                actor.Position=deck;
                if(follow.Framed(actor,room))throw new InvalidOperationException("Камера неба применена на палубе.");
                follow.Step(actor,1f/30);
                if(!follow.Framed(actor,room))throw new InvalidOperationException("Нет обзора палубы.");
                if(!Mathf.Approximately(camera.orthographicSize,5) || zoom.Percent!=100 || writes!=1)
                    throw new InvalidOperationException("Масштаб палубы или сохранение настройки камеры.");
                Debug.Log($"AirspaceCamera PASS {sky}, четыре формата экрана, приближение и возврат на палубу.");
            }
            finally{UnityEngine.Object.DestroyImmediate(obj);}
        }
    }
}
