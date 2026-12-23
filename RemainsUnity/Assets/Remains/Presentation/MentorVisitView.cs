using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Presentation
{
    internal sealed class MentorVisitView : StoryCaptionView
    {
        internal const string Key="txt:mentorMess[0]/n[0]";
        internal MentorVisitView(Transform parent,HudElements ui):base(parent,ui,"Рассказ Наставнику",Key) {}

        internal void Refresh(CoopSession session,CampaignMeeting scene,bool visible)
        {
            if(scene==null || !visible || !session.LevelTime.HasLocal(MentorVisit.Level)){Hide();return;}
            Draw(MentorVisit.Tick(scene,session.LevelTime.ReadSceneTime(MentorVisit.Level)),session.LocalActor.character);
        }

        internal void Draw(int tick,string name)=>base.Draw(MentorVisit.Darkness(tick),Caption(tick,MentorVisit.Message),name);
    }
}
