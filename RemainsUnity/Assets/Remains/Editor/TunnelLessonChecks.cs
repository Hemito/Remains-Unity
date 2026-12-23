using System;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TunnelLessonChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Обучение в тоннелях. "+detail);
        }

        internal static void Jump(WorldState world,ActorState player)
        {
            var state=world.campaign;
            var catalog=CampaignCatalog.Load();
            const string line=TunnelLesson.Jump;
            bool Step(int tick)=>FactoryContentSources.EnterCampaignArea(world,player,levelTime:tick/30d);
            bool Finish(double now)=>CampaignProgress.Finish(state,"begin",line,catalog,out _,now);
            var view=new TunnelLessonHints();
            Check(catalog.Length(line)==3 && Step(0) && !Step(0) && state.lesson!=null &&
                state.lesson.Holds(player.id) && CampaignProgress.Pending(state,"begin")==null,"Вход в beginLevit "+player.Position);
            var lesson=state.lesson;
            Check(Step(1) && lesson.Page==0 && !lesson.CanClick && !Step(60) && !Finish(2) &&
                Step(61) && lesson.Page==1 && !Step(90) && !Finish(3),"Интервалы левитации");
            var copy=StateJson.Copy(state);
            copy.Validate();
            Check(copy.lesson.Advance(copy,4) && copy.lesson.Page==2 && Step(91) && lesson.Page==2 &&
                lesson.CanClick && !Step(120) && Finish(4) && !Finish(4),"Подтверждение третьей реплики");
            var guest=player.Copy();
            guest.id="other";
            Check(CampaignProgress.TeachAirJump(guest) && !CampaignProgress.TeachAirJump(guest),"Выдача гостю");
            Check(CampaignProgress.TeachAirJump(player) && !CampaignProgress.TeachAirJump(player) &&
                view.Observe(world,player,true,out _)==TunnelLessonHints.Granted &&
                view.Observe(world,player,true,out _)==null && lesson.Holds(player.id),"Сообщение о двойном прыжке");
            var notices=new HudNotices();
            notices.ShowTrial("испытание",1);
            notices.ShowLesson("прыжок",2);
            Check(notices.DismissLesson(3) && notices.Text=="испытание","Сброс подсказки при смене сцены");
            notices.ShowLesson("прыжок",4);
            notices.Show("другое",5);
            Check(!notices.DismissLesson(6) && notices.Text=="испытание\nдругое","Сохранение обычного уведомления");
            var after=StateJson.Copy(state);
            after.Validate();
            Check(!after.lesson.Advance(after,5) && after.lesson.Advance(after,5.1) && after.lesson==null &&
                !Step(151) && Step(152) && state.lesson==null && !Finish(6),"Загрузка после выдачи способности");
            Debug.Log("TunnelLessonChecks beginLevit PASS, 2 и 1 с, третий ответ, выдача, гость, загрузка.");
        }

        internal static int Exit(WorldState world,ActorState player)
        {
            var state=world.campaign;
            var catalog=CampaignCatalog.Load();
            const string line=TunnelLesson.Exit;
            bool Step(double now)=>FactoryContentSources.EnterCampaignArea(world,player,levelTime:now);
            bool Confirm(out int amount)=>TunnelLesson.Confirm(state,player,10,catalog,out amount);
            bool Finish()=>CampaignProgress.Finish(state,"begin",line,catalog,out int amount) && amount==0;
            var view=new TunnelLessonHints();
            Check(catalog.Length(line)==5 && Step(7) && !Confirm(out _) && Step(8) &&
                state.lesson is {Page:0,CanClick:true} && !Finish() && !state.completed.Contains("toExit"),"Вход в beginUp "+player.Position);
            var old=StateJson.Copy(state);
            old.lesson=null;
            Check(CampaignProgress.Finish(old,"begin",line,catalog,out int award) && award==5000,"Старый диалог");
            var visitor=player.Copy();
            visitor.level="hub";
            Check(!TunnelLesson.Confirm(state,visitor,10,catalog,out _),"Подтверждение из лагеря");
            Check(Confirm(out int xp) && xp==5000 && state.Done("toExit",1) && state.completed.Contains("toExit") &&
                !state.conversations.Contains(line) && state.lesson is {Page:2,CanClick:false} && !Finish() &&
                !Confirm(out int extra) && extra==0,"Задание после третьей реплики");
            var saved=StateJson.Copy(state);
            saved.Validate();
            saved.conversations.Add("storyDial1");
            Check(!saved.TunnelsComplete && saved.TrainingDestination()=="begin" &&
                !TunnelLesson.Confirm(saved,player,11,catalog,out _) && saved.lesson.Advance(saved,12) &&
                CampaignProgress.Finish(saved,"begin",line,catalog,out int repeat) && repeat==0 && saved.TunnelsComplete,
                "Защита выхода и награды после загрузки");
            Check(view.Observe(world,player,true,out bool opened)==null && !opened &&
                !Step(11.99) && Step(12) && state.lesson is {Page:3,CanClick:true} && Finish() && !Finish() &&
                state.lesson==null,"Пауза 2 с до четвёртой реплики");
            Check(view.Observe(world,player,false,out _) == null &&
                view.Observe(world,player,true,out bool skills)==null && skills &&
                view.Observe(world,player,true,out skills)=="trExit" && !skills &&
                view.Observe(world,player,true,out skills)==null && !skills,"Вкладка навыков и развилка "+player.Position);
            Debug.Log("TunnelLessonChecks beginUp PASS, один этап и 5000 опыта, пауза, загрузка, навыки и развилка.");
            return xp;
        }
    }
}
