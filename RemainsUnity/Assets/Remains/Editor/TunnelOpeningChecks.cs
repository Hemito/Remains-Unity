using System;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TunnelOpeningChecks
    {
        internal static void Run(WorldState world,ActorState player,CampaignCatalog catalog)
        {
            void Check(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException("Пробуждение в тоннелях. "+detail);
            }
            const double start=43.25;
            const string line=TunnelOpening.Dialogue;
            var state=world.campaign;
            bool Step(int tick)=>FactoryContentSources.EnterCampaignArea(world,player,levelTime:start+tick/30d);
            Check(Step(0) && state.lesson?.dialogue==line,"Сцена на точке появления "+player.Position);
            var view=new TunnelLessonHints();
            Check(view.Observe(world,player,true,out _)==null && state.lesson.Holds(player.id) &&
                !CampaignProgress.Finish(state,"begin",line,catalog,out _),"Блокировка управления и досрочного пропуска");
            Check(TunnelOpening.Darkness(64)==1 && Mathf.Approximately(TunnelOpening.Darkness(89),.5f) &&
                TunnelOpening.Darkness(114)==0 && TunnelOpening.Line(64)==-1 && TunnelOpening.Line(65)==0 &&
                TunnelOpening.Line(184)==0 && TunnelOpening.Line(185)==1 && TunnelOpening.Line(304)==1 &&
                TunnelOpening.Line(305)==2,"Затемнение и три реплики");
            var guest=player.Copy();guest.id="guest";
            var damage=new DamageReceiver(new PrototypeDamageRule()){SceneProtection=a=>TunnelOpening.Protected(state,a)};
            Check(state.lesson.Holds(guest.id) && !damage.ApplyContact(guest,"opening",DamageTypes.Physical,50) &&
                guest.health==player.health,"Защита участника до возврата управления");
            Check(!Step(290) && !Step(290),"Повтор одного такта во время паузы");
            var copy=StateJson.Copy(state);
            copy.Validate();
            int tick=TunnelOpening.Tick(copy.lesson,start+290/30d);
            var shown=TunnelOpening.Project(guest,tick);
            Check(tick==290 && shown.pose=="res" && shown.poseTime==1.5f && !shown.down &&
                shown.weapon==null && guest.weapon==player.weapon && !TunnelOpening.EyesClosed(12) &&
                TunnelOpening.EyesClosed(11) && TunnelOpening.EyesClosed(22) && !TunnelOpening.EyesClosed(25),
                "Восстановление подъёма и позы гостя");
            Check(!Step(364) && Step(365) && !state.lesson.Holds(guest.id) &&
                !TunnelOpening.Protected(state,guest) && !Step(395),"Момент возврата управления");
            var resumed=StateJson.Copy(state);
            resumed.Validate();
            Check(resumed.lesson.Advance(resumed,start+396/30d) && resumed.lesson==null &&
                resumed.conversations.Contains(line) && Step(396) && !Step(397),"Возобновление и разовое завершение");
            Check(view.Observe(world,player,false,out _)==null && view.Observe(world,player,true,out _)==TunnelLessonHints.Walk &&
                view.Observe(world,player,true,out _)==null && new TunnelLessonHints().Observe(world,player,true,out _)==null &&
                TunnelLessonHints.WalkText("@1 / @2","Q","E")=="Q / E","Разовая подсказка и переназначение");
            var legacy=StateJson.Copy(state);
            legacy.conversations.Remove(line);
            legacy.pending.Add("begin",line);
            Check(CampaignProgress.Finish(legacy,"begin",line,catalog,out _),"Диалог старого сохранения");
            state.Validate();
            Debug.Log("TunnelOpening PASS, 396 тактов, гость, подъём, загрузка, управление и старое сохранение.");
        }
    }
}
