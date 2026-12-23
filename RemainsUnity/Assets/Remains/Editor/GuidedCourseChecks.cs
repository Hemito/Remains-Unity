using System;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class GuidedCourseChecks
    {
        public static void Run()
        {
            WeaponCatalog.Load();
            foreach(int model in new[]{5,6})Check(model);
        }

        static void Check(int model)
        {
            var key=ThunderBattery.Gun(model);
            var definition=WeaponCatalog.Get(key);
            var attack=new AttackEvent {id="guided-test",weapon=key,attacker=CampaignFinal.ShipId,
                level="thunder",sourceOwner="owner",guidedTarget="pilot",endX=1};
            ProjectileLaunch.PrepareOwnerLaunch(attack,definition,.5f,.5f);
            var state=ProjectileLaunch.Create(attack,definition);
            var path=state.Path();
            void Require(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException($"Наведение {key}: {detail}, позиция {path.Position}, путь {path.Traveled}");
            }
            Require(state.boundedGuidance,"новый выстрел без ограничения вектора");
            var reverse=state.Path();
            reverse.Advance(10f/30,(_,_)=>null,new Vector2(-100,0));
            float back=model==5?-1.548f:5.82f;
            Require(Vector2.Distance(reverse.Position,new Vector2(back,0))<.001f,"торможение при развороте "+reverse.Position);

            var near=state.Path();
            near.Advance(1f/30,(_,_)=>null,new Vector2(-.02f,0));
            Require(Mathf.Abs(near.Position.x-(model==5?.293f:.984f))<.0005f,"цель в пикселе от старта "+near.Position);
            var first=near.Course.Capture();
            var copy=state.Copy();
            Require(ProjectileLifecycle.AcceptProgress(copy,"owner",1,1,near.Traveled,false,first) &&
                Vector2.Distance(copy.Copy().Path().Position,near.Position)<.00001f,"короткий вектор после загрузки");

            var aim=new Vector2(0,90);
            var legacy=state.Copy();
            legacy.boundedGuidance=false;
            var oldPath=legacy.Copy().Path();
            oldPath.Advance(1f/30,(_,_)=>null,aim);
            var oldStep=new Vector2(model==5?15:50,model==5?5:4).normalized*((model==5?15.65f:50.2f)/50);
            Require((oldPath.Position-oldStep).magnitude<.0001f,"изменился старый полёт");
            // Reference positions in metres, integrated at 30 Hz from the 1.04
            // launch values without network quantisation. Allow up to 0.25 pixel.
            path.Advance(1f/30,(_,_)=>null,aim);
            var expected=model==5?new Vector2(.309938f,.098979f):new Vector2(1.004f,.08f);
            Require((path.Position-expected).magnitude<.0001f,"первый такт");
            for(int i=1;i<30;i++)path.Advance(1f/30,(_,_)=>null,aim);
            var at30=model==5?new Vector2(3.703771f,14.240832f):new Vector2(17.495318f,23.524911f);
            Require(Vector2.Distance(path.Position,at30)<.005f,"боковой разворот на такте 30");
            var history=path.Course.Capture();
            Require(history.Length==30,"число поворотов за первую секунду "+history.Length);
            Require(!ProjectileLifecycle.AcceptProgress(state,"other",1,1,path.Traveled,false,history) &&
                !ProjectileLifecycle.AcceptProgress(state,"owner",1,1,path.Traveled,false) &&
                ProjectileLifecycle.AcceptProgress(state,"owner",1,1,path.Traveled,false,history),"владелец и история");
            var changed=(ushort[])history.Clone();changed[0]++;
            Require(!ProjectileLifecycle.AcceptProgress(state,"owner",1,2,path.Traveled,false,changed),"переписано начало поворота");
            var saved=StateJson.Copy(state);
            saved.owner="other";saved.generation++;saved.sequence=0;
            var restored=saved.Path();
            Require((path.Position-restored.Position).magnitude<.0001f,"сохранение");
            aim=new Vector2(-60,28);
            var from=path.Position;
            path.Advance(.4f,(_,_)=>null,aim);
            for(int i=0;i<24;i++)restored.Advance(1f/60,(_,_)=>null,aim);
            Require((path.Position-restored.Position).magnitude<.001f && path.Position.x<from.x,"смена курса 30/60 Гц");
            var at42=model==5?new Vector2(-.837931f,21.840001f):new Vector2(13.369772f,36.276413f);
            Require(Vector2.Distance(path.Position,at42)<.005f,"перенос цели на такте 42");
            Require(path.Course.Capture().Length==42 && restored.Course.Capture().Length==42,
                "лишний поворот при смене частоты кадров");
            var hit=restored.Advance(.1f,(_,_)=>.6f,aim);
            Require(hit.contact && ProjectileLifecycle.AcceptProgress(saved,"other",2,1,restored.Traveled,true,restored.Course.Capture()) &&
                (saved.Path().Position-hit.end).magnitude<.0001f,"координаты попадания");
            path.Advance(4,(_,_)=>null,aim);
            Require(path.Finished && path.Course.Capture().Length==100 && Mathf.Abs(path.Elapsed-100f/30)<.001f,"время жизни");
            Debug.Log($"GuidedCourse PASS {key}, 100 тактов, поворот вслед за целью, восстановление, попадание {hit.end}.");
        }
    }
}
