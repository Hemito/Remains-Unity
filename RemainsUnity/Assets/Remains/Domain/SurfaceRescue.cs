using System;
using Remains.Serialization;

namespace Remains.Domain
{
    [Serializable]
    public sealed class SurfaceRescue : ExtensibleState
    {
        public int shots;
        public double nextShot;
        public bool landed;
        public double? descentAt;
        // UnitNPC.control adds 1 px per tick until reaching 5, at 30 ticks per second.
        public float Fall(double now)
        {
            if(!descentAt.HasValue)return 0;
            double ticks=Math.Max(0,(now-descentAt.Value)*30);
            int ramp=(int)Math.Min(4,ticks);
            return (float)((ramp*(ramp+1)/2+(ticks-ramp)*(ramp+1))*.02);
        }
        public string target;

        public void Validate(CampaignState story)
        {
            if(!story.training || !story.conversations.Contains("dialCalam1") ||
                story.conversations.Contains("dialCalam2") && !landed ||
                shots<0 || !double.IsFinite(nextShot) || nextShot<0 || landed && !descentAt.HasValue ||
                descentAt.HasValue && (!double.IsFinite(descentAt.Value) || descentAt.Value<0 || target!=null))
                throw new System.IO.InvalidDataException("Повреждено состояние встречи с Каламити.");
        }
    }
}
