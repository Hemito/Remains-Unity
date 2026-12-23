using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Presentation
{
    internal sealed class GraveOpeningView : StoryCaptionView
    {
        internal const string Key="txt:graveMess[0]/n[0]";
        internal GraveOpeningView(Transform parent,HudElements ui):base(parent,ui,"После падения Тандерхеда",Key) {}

        internal void Refresh(CoopSession session,CampaignMeeting scene,bool visible)
        {
            if(scene==null || !visible){Hide();return;}
            int tick=session.LevelTime.HasLocal(GraveOpening.Level)?
                GraveOpening.Tick(scene,session.LevelTime.ReadSceneTime(GraveOpening.Level)):scene.tick;
            Draw(tick);
        }

        internal void Draw(int tick)=>base.Draw(GraveOpening.Darkness(tick),Caption(tick,GraveOpening.Message),string.Empty);
    }
}
