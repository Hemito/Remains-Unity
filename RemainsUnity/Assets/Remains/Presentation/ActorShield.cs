using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    // UnitBossAlicorn.die plays 2..12 once. UnitAlicorn/UnitBossUltra stop on frame 20 until depleted.
    public sealed class ActorShield : MonoBehaviour
    {
        [SerializeField,InspectorName("Поле")] private SpriteRenderer surface;
        [SerializeField,InspectorName("Анимация поля")] private ShieldFrames clip;
        public SpriteRenderer Surface=>surface;
        public ShieldFrames Clip=>clip;
        private string owner;
        private bool raised;
        private double start;
        public void Configure(SpriteRenderer renderer,ShieldFrames frames)
        {
            surface=renderer;
            clip=frames;
            surface.enabled=false;
            surface.sprite=clip[0];
        }

        public void Draw(ActorState actor,bool visible,double now)
        {
            bool breaking=actor.actorType=="bossalicorn";
            bool intact=breaking ? actor.creature?.secondPhase!=true :
                actor.player ? CampaignSuit.Active(actor) && actor.shieldHealth>0 :
                actor.creature?.ultra?.shield>0 || actor.creature?.alicorn?.shield>0;
            if(owner!=actor.id)
            {
                owner=actor.id;
                raised=false;
                start=double.NegativeInfinity;
            }
            if(raised!=intact)
            {
                raised=intact;
                start=now;
            }
            int last=clip.Count-1;
            int elapsed=(int)System.Math.Clamp((now-start)*30,0,last);
            int index=breaking?(intact?0:System.Math.Min(1+elapsed,last)):elapsed;
            bool show=visible && !actor.down && actor.health>0 && (intact || breaking && index<last);
            if(surface.enabled!=show)surface.enabled=show;
            if(show && surface.sprite!=clip[index])surface.sprite=clip[index];
        }
    }
}
