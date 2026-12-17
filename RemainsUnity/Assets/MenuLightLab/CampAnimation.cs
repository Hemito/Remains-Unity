using UnityEngine;
using Remains.Experiments;

namespace Remains.Presentation
{
    public sealed class CampAnimation
    {
        public const float FirePower = 1.25f;
        static readonly int Motion = Shader.PropertyToID("_Motion");
        static readonly int Weather = Shader.PropertyToID("_Weather");
        double weatherTime;
        double elapsed;

        public Material CreateMaterial(Material source)
        {
            var lighting = new Material(source);
            lighting.SetFloat("_Power",FirePower);
            Advance(lighting,0,true);
            return lighting;
        }

        public void Advance(Material lighting, double step, bool burning)
        {
            weatherTime = (weatherTime + step) % 24;
            lighting.SetVector(Weather,WeatherAt(weatherTime));
            if (!burning) return;
            elapsed = (elapsed + step) % FireCycle.Duration;
            lighting.SetVector(Motion,FireMotion(elapsed));
        }

        public static Vector4 WeatherAt(double seconds)
        {
            double time = seconds%24;
            bool second = time>=12;
            float age = (float)(time-(second ? 16.7 : 3.0));
            float flash = 0;
            if (age>=0 && age<1)
                flash = Mathf.SmoothStep(0,1,age/.065f)*Mathf.Exp(-4.6f*age);
            return new Vector4((float)(time%6/6),flash,second ? 670 : 952,flash*flash);
        }

        public static Vector4 FireMotion(double seconds)
        {
            double phase = FireCycle.Phase(seconds);
            int frame = (int)(seconds*FireCycle.Fps+1e-6) % FireCycle.FrameCount;
            return new Vector4(frame % FireCycle.Columns,(float)FireCycle.Sway(phase),
                (float)FireCycle.Flicker(phase),frame / FireCycle.Columns);
        }
    }
}
