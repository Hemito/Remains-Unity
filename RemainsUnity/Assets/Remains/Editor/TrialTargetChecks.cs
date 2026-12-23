using System;
using System.Linq;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TrialTargetChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Движущиеся мишени. "+detail);
        }

        public static void Run(WorldState source,string level,RoomLayout room)
        {
            var world=StateJson.Copy(source);
            var targets=world.mechanismButtons.Where(b=>b.level==level && b.trial?.motion!=null).ToArray();
            var controls=new TrialControls(world);
            Check(targets.Length==6 && targets.Count(b=>b.trial.motion.dx!=0)==2,"Число целей");
            var gate=world.mechanismButtons.Single(b=>b.level==level && b.trial?.action=="open");
            Check(gate.doors.Count==8,"Четыре двери и четыре откидные площадки, найдено "+gate.doors.Count);
            TrialSwitch.Press(world,gate,0);
            Check(gate.doors.All(id=>world.FindDoor(id).open),"Не открылись площадки");
            const double now=55d/30;
            foreach(var button in targets)
            {
                var control=button.trial;
                var motion=control.motion;
                var start=control.Bounds(button,0);
                var center=control.Bounds(button,now).center;
                float distance=motion.dx!=0?21.6f:14.4f;
                Check(motion.wait==10 && motion.travel==90 && Mathf.Approximately((center-start.center).magnitude,distance*.5f) &&
                    Mathf.Approximately((control.Bounds(button,100d/30).center-start.center).magnitude,distance) &&
                    control.Bounds(button,200d/30).center==start.center && Math.Abs(control.duration-200d/30)<.00001,"Цикл "+button.id);
                var point=new MechanismInteractionPoint(button,start,1,_=>now);
                Check(point.TrySample(out var actual,out var time) && actual.center==center && time==now,"Наведение "+button.id);
                var visitor=new ActorState {level=level,health=100,player=true,connected=true,Position=start.center};
                Check(MechanismButtonAccess.Rejection(visitor,button,1,now)!=null,"Доступ у старой позиции");
                visitor.Position=center;
                Check(MechanismButtonAccess.Rejection(visitor,button,1,now)==null,"Доступ у цели");
                Check(!controls.Flight(level,start.center-Vector2.right*.45f,start.center+Vector2.right*.45f,
                    "bullet",room,now),"Попадание по пустому месту "+button.id);
                Check(controls.Flight(level,center-Vector2.right*.45f,center+Vector2.right*.45f,
                    "bullet",room,now) && button.pressed,"Нет контакта "+button.id+" в "+center);
            }
            Check(world.trials[level].completed && StateJson.Copy(world).trials[level].completed,"Шесть одновременных попаданий");
            Debug.Log("PASS ход шести мишеней, попадания, проверка дистанции, восемь створок и сохранение.");
        }
    }
}
