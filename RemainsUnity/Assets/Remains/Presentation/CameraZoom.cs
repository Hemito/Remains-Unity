using System;
using UnityEngine;

namespace Remains.Presentation
{
    // One instance per local world camera. Keep the scene size as the absolute baseline.
    public sealed class CameraZoom
    {
        internal const string Key="Remains.CameraZoomPercent";
        private static readonly int[] Steps={50,60,75,85,100,115,125};
        public const int DefaultPercent=60;
        private readonly Camera camera;
        private readonly float baseline;
        private readonly Action<int> persist;
        private float airspaceBaseline,sceneMinimum;
        public int Percent {get;private set;}

        public CameraZoom(Camera camera):this(camera,PlayerPrefs.GetInt(Key,DefaultPercent),
            value=>{PlayerPrefs.SetInt(Key,value);PlayerPrefs.Save();}) {}

        public CameraZoom(Camera camera,int saved,Action<int> persist)
        {
            this.camera=CameraFollower.RequireCamera(camera);
            baseline=camera.orthographicSize;
            this.persist=persist??throw new ArgumentNullException(nameof(persist));
            if(saved==40)
            {
                saved=Steps[0];
                Debug.LogWarning($"Камера {camera.name}: прежний масштаб {Key}=40% заменён на новый предел {saved}%.",camera);
                persist(saved);
            }
            else if(Array.IndexOf(Steps,saved)<0)
            {
                Debug.LogWarning($"Камера {camera.name}: неверный {Key}={saved}, применён масштаб {DefaultPercent}%.",camera);
                saved=DefaultPercent;
            }
            Apply(saved);
        }

        public static int Shift(int percent,int direction)
        {
            int index=Array.IndexOf(Steps,percent);
            if(index<0)throw new ArgumentOutOfRangeException(nameof(percent));
            return Steps[Mathf.Clamp(index+Math.Sign(direction),0,Steps.Length-1)];
        }

        public void Cycle()
        {
            int index=Array.IndexOf(Steps,Percent);
            Save(Steps[(index+1)%Steps.Length]);
        }
        public void Save(int percent)
        {
            if(percent==Percent)return;
            if(Array.IndexOf(Steps,percent)<0)throw new ArgumentOutOfRangeException(nameof(percent));
            persist(percent);
            Apply(percent);
        }

        // Camera.setZoom(2) fits both axes of the zoom=3 arena. Retain the user's
        // normal percentage and change only its reference size while flying.
        internal void Frame(Rect? sky,float minimum=0)
        {
            float reference=sky.HasValue
                ?.5f*Mathf.Max(sky.Value.height,sky.Value.width/camera.aspect)*(DefaultPercent/100f)
                :0;
            if(airspaceBaseline==reference && sceneMinimum==minimum)return;
            sceneMinimum=minimum;
            airspaceBaseline=reference;
            Apply(Percent);
        }

        private void Apply(int percent)
        {
            Percent=percent;
            camera.orthographicSize=Mathf.Max(sceneMinimum,(airspaceBaseline>0?airspaceBaseline:baseline)*(100f/percent));
        }
    }
}
