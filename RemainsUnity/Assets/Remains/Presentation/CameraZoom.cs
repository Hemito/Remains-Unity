using System;
using UnityEngine;

namespace Remains.Presentation
{
    // One instance per local world camera. Keep the scene size as the absolute baseline.
    public sealed class CameraZoom
    {
        internal const string Key="Remains.CameraZoomPercent";
        private static readonly int[] Steps={75,85,100,115,125};
        public const int DefaultPercent=100;
        private readonly Camera camera;
        private readonly float baseline;
        private readonly Action<int> persist;
        public int Percent {get;private set;}

        public CameraZoom(Camera camera):this(camera,PlayerPrefs.GetInt(Key,DefaultPercent),
            value=>{PlayerPrefs.SetInt(Key,value);PlayerPrefs.Save();}) {}

        public CameraZoom(Camera camera,int saved,Action<int> persist)
        {
            this.camera=CameraFollower.RequireCamera(camera);
            baseline=camera.orthographicSize;
            this.persist=persist??throw new ArgumentNullException(nameof(persist));
            if(Array.IndexOf(Steps,saved)<0)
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

        private void Apply(int percent)
        {
            Percent=percent;
            camera.orthographicSize=baseline*(100f/percent);
        }
    }
}
