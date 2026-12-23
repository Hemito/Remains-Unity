using System;
using System.IO;
using Remains.Domain;
using Remains.Networking;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ActorJournalTickChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Передача журналов урона. "+detail);
        }

        public static void Run()
        {
            var host=new WorldState();
            var pilot=new ActorState {id="pilot",player=true,connected=true};
            var ship=new ActorState {id="ship"};
            host.actors.Add(pilot);
            host.actors.Add(ship);
            var random=new System.Random(104);
            var idBytes=new byte[16];
            for(int i=0;i<320;i++)
            {
                random.NextBytes(idBytes);
                string number=new Guid(idBytes).ToString("N");
                pilot.resolvedExplosions.Add("взрыв:🦄:"+number);
                pilot.resolvedAttacks.Add("a\\\"]\n"+number);
                ship.resolvedAttacks.Add("ракета:"+number);
            }
            var composer=new WorldTickComposer();
            Check(composer.Next(host,_=>false)==null,"Начальное состояние");
            var guest=new WorldTickReceiver();
            guest.Reset(StateJson.Copy(host),composer.Seq);
            var live=StateJson.Copy(host);
            var pending=guest.Texts.Composition(WorldTickLists.Template(host));
            string original=StateJson.ToJson(host);
            WorldTick Flush()=>composer.Next(host,_=>false);
            void Send(WorldTick tick,bool compact)
            {
                Check(tick!=null,"Потерян такт");
                tick.recovery=WorldTickLists.Template(host);
                string json=StateJson.ToJson(tick);
                byte[] bytes=WorldTickSender.Encode(tick);
                var plain=StateJson.FromJson<WorldTick>(json);
                int whole=WorldTickSender.Encode(plain).Length;
                Check(compact?bytes.Length<whole/2:bytes.Length==whole,$"Размер {bytes.Length}/{whole}, такт {tick.seq}");
                Check(StateJson.ToJson(tick)==json,"Изменён исходный такт "+tick.seq);
                WorldTick accepted=null;
                WorldTickSender.Send(bytes,tick,320,part=>
                {
                    if(guest.Receive(part,out var received)==WorldTickReceiver.Result.Applied)accepted=received;
                });
                Check(accepted!=null && StateJson.ToJson(accepted)==json,"Не восстановлен полный такт "+tick.seq);
                WorldTickApplier.Apply(live,guest.LastParsed,ValidatedStateCopy.Copy);
                string text=StateJson.ToJson(host);
                Check(StateJson.ToJson(guest.Canonical)==text && StateJson.ToJson(live)==text &&
                    guest.Texts.Composition(accepted.recovery).Json==text &&
                    composer.Composition(accepted.recovery).Json==text && pending.Json==original,
                    "Расхождение состояния или отложенной копии "+tick.seq);
                Check(!ReferenceEquals(guest.Canonical.Find(pilot.id).resolvedAttacks,live.Find(pilot.id).resolvedAttacks),
                    "Журнал разделяется с предсказанием");
            }

            // Same sequence and key but one stale ID. The first valid actor also must not be applied.
            var stale=new WorldTickReceiver();
            var wrong=StateJson.Copy(host);
            wrong.Find(ship.id).resolvedAttacks[2]="устаревший";
            stale.Reset(wrong,guest.Seq);
            string unchanged=StateJson.ToJson(wrong);
            pilot.revision++;pilot.x++;
            ship.revision++;ship.health--;
            var first=Flush();
            bool rejected=false;
            try {WorldTickSender.Send(WorldTickSender.Encode(first),first,256,part=>stale.Receive(part,out _));}
            catch(InvalidDataException) {rejected=true;}
            Check(rejected && stale.Seq==0 && StateJson.ToJson(stale.Canonical)==unchanged &&
                stale.Texts.Composition(WorldTickLists.Template(wrong)).Json==unchanged,"Чужая база журналов");
            var damaged=ActorJournalDelta.ForWire(first);
            var changes=damaged.lists.Find(list=>list.name=="actors");
            changes.texts[1]=changes.texts[1].Replace("\"attacks\":","\"attacks\":-");
            rejected=false;
            try {WorldTickSender.Send(WorldTickSender.Encode(damaged),damaged,256,part=>guest.Receive(part,out _));}
            catch(InvalidDataException) {rejected=true;}
            Check(rejected && guest.Seq==0 && StateJson.ToJson(guest.Canonical)==original &&
                guest.Texts.Composition(WorldTickLists.Template(guest.Canonical)).Json==original,"Повреждённая длина");
            Send(first,true);

            pilot.revision++;
            pilot.resolvedExplosions.Add("ещё один взрыв");
            pilot.resolvedAttacks.Add("попадание 🦄");
            ship.revision++;
            ship.resolvedAttacks.Add("снаряд");
            Send(Flush(),true);
            // Change the low surrogate at the common prefix boundary, and shorten the other list.
            pilot.revision++;
            pilot.resolvedAttacks[^1]="попадание 🦊";
            pilot.resolvedExplosions.RemoveAt(310);
            Send(Flush(),true);
            host.actors.Reverse();
            ship=host.actors[0]=StateJson.Copy(ship);
            ship.revision++;ship.x++;
            Send(Flush(),true);
            host.actors.Add(new ActorState {id="added"});
            pilot.revision++;pilot.y++;
            Send(Flush(),true);
            var reconnect=new RecoverySnapshot(guest.Texts.Composition(WorldTickLists.Template(guest.Canonical)).Json);
            guest.ResetFromSnapshot(reconnect,guest.Seq);
            pilot.x+=.125f;
            WorldTick motion=null;
            for(int i=0;i<WorldTickComposer.MotionSlots && motion==null;i++)
                motion=composer.Next(host,_=>false,false,false,part=>ReferenceEquals(part,pilot));
            Send(motion,true);
            ship.resolvedAttacks.Clear();
            ship.revision++;
            Send(Flush(),false);
            Debug.Log("ActorJournalTick PASS, движение, попадания, правка, перестановка, новый участник, восстановление, сброс и отказ при расхождении.");
        }
    }
}
