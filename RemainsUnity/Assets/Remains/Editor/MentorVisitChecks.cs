using System;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class MentorVisitChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Рассказ Наставнику. "+detail);
        }

        internal static void Run(WorldState world,ActorState player,CampaignCatalog catalog)
        {
            const string level="pi",next="dialMen2";
            var state=world.campaign;
            var scene=MentorVisit.Active(state,player);
            Check(scene is {tick:4,started:2} && CampaignProgress.DialogueBusy(state,level) &&
                !CampaignProgress.Finish(state,level,next,catalog,out _) &&
                !CampaignProgress.Finish(state,level,"dialMen1",catalog,out _),"раннее подтверждение");
            var guest=player.Copy();
            guest.id="mentor-guest";
            Check(MentorVisit.Active(state,guest)==scene,"гость в зале");
            guest.level="hub";
            Check(MentorVisit.Active(state,guest)==null,"затемнение в лагере");
            guest.level=level;
            for(int i=0;i<182;i++)
            {
                double now=2+i/30d;
                Check(!FactoryContentSources.EnterCampaignArea(world,guest,levelTime:now) &&
                    CampaignProgress.Pending(state,level)==null && MentorVisit.Tick(scene,now)==i,
                    "ожидание на такте "+i);
                if(i==90)
                {
                    var copy=StateJson.Copy(world);
                    copy.campaign.Validate();
                    var restored=MentorVisit.Active(copy.campaign,guest);
                    copy.Find(player.id).connected=false;
                    Check(!FactoryContentSources.EnterCampaignArea(copy,guest,levelTime:now) &&
                        MentorVisit.Tick(restored,now)==90 && MentorVisit.Darkness(90)==1 &&
                        Presentation.StoryCaptionView.Caption(90,MentorVisit.Message)==1,"пауза и загрузка на надписи");
                    Check(FactoryContentSources.EnterCampaignArea(copy,guest,levelTime:20) &&
                        CampaignProgress.Pending(copy.campaign,level)==next &&
                        !FactoryContentSources.EnterCampaignArea(copy,guest,levelTime:20),"продолжение гостем");
                    copy.campaign.Validate();
                }
            }
            Check(MentorVisit.Darkness(0)==0 && Mathf.Approximately(MentorVisit.Darkness(1),.03f) &&
                MentorVisit.Darkness(34)==1 && Presentation.StoryCaptionView.Caption(60,MentorVisit.Message)==0 &&
                Mathf.Approximately(Presentation.StoryCaptionView.Caption(61,MentorVisit.Message),.1f) && Presentation.StoryCaptionView.Caption(70,MentorVisit.Message)==1 &&
                MentorVisit.Darkness(120)==1 && Mathf.Approximately(MentorVisit.Darkness(121),.97f) &&
                MentorVisit.Darkness(154)==0 && MentorVisit.Darkness(181)==0 &&
                Presentation.StoryCaptionView.Caption(210,MentorVisit.Message)==1 && Presentation.StoryCaptionView.Caption(310,MentorVisit.Message)==0,"тайминг камеры и текста");

            var legacy=StateJson.Copy(state);
            legacy.meetings.Remove(level);
            legacy.Validate();
            Check(CampaignProgress.Pending(legacy,level)==next &&
                CampaignProgress.Finish(legacy,level,next,catalog,out int reward) && reward==100000,
                "старое сохранение между беседами");
            Check(FactoryContentSources.EnterCampaignArea(world,player,levelTime:2+182/30d) &&
                CampaignProgress.Pending(state,level)==next && scene.tick==5 &&
                !FactoryContentSources.EnterCampaignArea(world,guest,levelTime:25) &&
                CampaignMeeting.Local(state,player)==null && CampaignMeeting.Local(state,player,next)==scene,
                "вторая беседа и повторный вход");
            StateJson.Copy(state).Validate();
            Debug.Log("MentorVisit PASS, такты 1/61/121/181/182, пауза, продолжение гостем и старая копия.");
        }
    }
}
