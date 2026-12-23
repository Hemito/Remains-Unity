using System;
using System.IO;
using System.Linq;
using Remains.Domain;
using Remains.Networking;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class MechanismTickChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Передача кнопок механизмов. "+detail);
        }

        public static void Run()
        {
            var host=new WorldState {mechanismVersion=1};
            MechanismButtonState Add(string id,string action)
            {
                var button=new MechanismButtonState {id="test:"+id,definition="button",level="test",
                    roomId="test:room",groupId="lift",repairState=MechanismRepairStates.Ready,
                    trial=new TrialSwitch{action=action,manual=true,size=1}};
                button.Validate();
                host.mechanismButtons.Add(button);
                return button;
            }
            var on=Add("on","liftOn");
            var off=Add("off","liftOff");
            var timed=Add("timer","open");
            timed.trial.duration=5;
            var sensor=Add("area","open");
            sensor.areaWidth=sensor.areaHeight=1;
            host.doors.Add(new DoorState {id="test:gate",level="test"});
            sensor.doors.Add(host.doors[0].id);
            sensor.Validate();
            var contacts=new TrialContacts(host,null);
            contacts.AddArea(sensor);
            WorldChanges.Track(host);
            var composer=new WorldTickComposer();
            var receiver=new WorldTickReceiver();
            WorldTick Next()=>composer.Next(host,item=>WorldChanges.IsMarked(host,item),false);
            Check(Next()==null,"Первый тик не пуст.");
            var initial=StateJson.ToJson(host);
            receiver.ResetFromSnapshot(new RecoverySnapshot(initial),0);
            var frozen=receiver.Texts.Composition(WorldTickLists.Template(host));
            var live=StateJson.Copy(host);
            void Send(params MechanismButtonState[] expected)
            {
                // Appending an object changes the list structure. Existing entries require an explicit mark.
                foreach(var button in expected)
                    if(live.mechanismButtons.Any(b=>b.id==button.id))
                        Check(WorldChanges.IsMarked(host,button),"Нет отметки "+button.id);
                host.revision++;
                var tick=Next();
                bool gateChanged=WorldChanges.IsMarked(host,host.doors[0]);
                Check(tick!=null && tick.skeleton!=null && !tick.skeleton.Contains(on.id) &&
                    tick.lists.Count==(expected.Length==0?0:1)+(gateChanged?1:0),"Внеплановая пересылка кнопок.");
                if(expected.Length>0)
                {
                    var part=tick.lists.Single(l=>l.name=="mechanismButtons");
                    Check(part.name=="mechanismButtons" && part.keys.SequenceEqual(expected.Select(b=>"mechanismButtons:"+b.id)) &&
                        WorldChangeKinds.ForList(part.name)==WorldChangeKind.Skeleton,"Неверный список кнопок.");
                    string correct=part.keys[0];
                    part.keys[0]="mechanismButtons:wrong";
                    bool rejected=false;
                    try {Deliver();}
                    catch(InvalidDataException){rejected=true;}
                    Check(rejected && receiver.Seq==tick.seq-1,"Принята подмена ID.");
                    part.keys[0]=correct;
                }
                void Deliver()=>WorldTickSender.Send(WorldTickSender.Encode(tick),tick,256,
                    part=>receiver.Receive(part,out _));
                Deliver();
                WorldTickApplier.Apply(live,receiver.LastParsed,ValidatedStateCopy.Copy);
                var template=WorldTickLists.Template(host);
                string json=StateJson.ToJson(host);
                Check(receiver.Seq==tick.seq && StateJson.ToJson(receiver.Canonical)==json && StateJson.ToJson(live)==json &&
                    receiver.Texts.Composition(template).Json==json && composer.Composition(template).Json==json &&
                    frozen.Json==initial,"Разошлись миры и копия для следующего хоста на тике "+tick.seq);
                WorldChanges.ClearState(host);
            }
            Send();
            TrialSwitch.Press(host,on,1);
            Send(on);
            TrialSwitch.Press(host,off,2);
            Check(!on.pressed && off.pressed,"Парный выключатель.");
            Send(on,off);
            TrialSwitch.Press(host,timed,3);
            Send(timed);
            var saved=receiver.Texts.Composition(WorldTickLists.Template(host));
            var successor=new RecoverySnapshot(saved.Json).CreateLiveWorld();
            var restored=successor.mechanismButtons.Single(b=>b.id==timed.id);
            Check(restored.pressed && !TrialSwitch.Expire(successor,restored,7.99) &&
                TrialSwitch.Expire(successor,restored,8) && !restored.pressed && timed.pressed,
                "Таймер после передачи мира.");
            Check(TrialSwitch.Expire(host,timed,8),"Сброс кнопки по таймеру.");
            Send(timed);
            contacts.Visit(new ActorState(),new Rect(0,0,1,1));
            Check(contacts.Step(9) && sensor.pressed && host.doors[0].open,"Вход в датчик.");
            Send(sensor);
            Check(contacts.ReleaseVacated() && !sensor.pressed,"Выход из датчика.");
            Send(sensor);
            Send(Add("new","swap"));
            Check(SnapshotPartCache.Compose(host).Json==StateJson.ToJson(host),"Начальный снимок.");
            TrialSwitch.Press(host,on,12);
            Check(SnapshotPartCache.Compose(host).Json==StateJson.ToJson(host),"Обновление снимка.");
            Debug.Log("MechanismTick PASS — одиночная кнопка, парная, таймер, датчик, добавление, передача мира.");
        }
    }
}
