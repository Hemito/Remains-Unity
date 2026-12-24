using System;
using Remains.Domain;
using Remains.Networking;
using Remains.Persistence;
using Remains.Serialization;

namespace Remains.Editor
{
    // One in-process receiver, using the same marked changes, chunking and recovery texts as a guest.
    internal sealed class WorldReplicaCheck
    {
        readonly WorldState world;
        readonly WorldTickComposer composer=new();
        readonly WorldTickReceiver receiver=new();
        internal WorldState Guest=>receiver.Canonical;
        internal long Sequence=>receiver.Seq;
        string Recovery=>receiver.Texts.Composition(WorldTickLists.Template(Guest)).Json;

        internal WorldReplicaCheck(WorldState host)
        {
            world=host;
            WorldChanges.Track(world);
            if(composer.Next(world,_=>true)!=null)throw new InvalidOperationException("Ожидалась начальная копия мира.");
            receiver.Reset(StateJson.Copy(world),0);
            WorldChanges.Clear(world);
        }

        // ReceiveCraft вызывает PublishProgression после успешной сделки.
        // В конце кадра восстановление включает и списки персонажей.
        internal void SendProgression(ActorState actor,string context)
        {
            if(!WorldChanges.IsMarked(world,actor))
                throw new InvalidOperationException("Не отмечено изменение персонажа "+actor.id+" "+context);
            world.revision++;
            Send(context,true);
        }

        internal void Send(string context,bool includePlayers=false)
        {
            var tick=composer.Next(world,p=>WorldChanges.IsMarked(world,p),includePlayers,
                motionMarked:p=>WorldChanges.IsMotionMarked(world,p));
            if(tick==null)throw new InvalidOperationException("Нет изменений мира, "+context);
            var result=WorldTickReceiver.Result.Pending;
            WorldTickSender.Send(WorldTickSender.Encode(tick),tick,1024,
                message=>result=receiver.Receive(message,out _));
            if(result!=WorldTickReceiver.Result.Applied || Recovery!=StateJson.ToJson(world))
                throw new InvalidOperationException($"Копия гостя расходится с хостом, {context}, тик {tick.seq}, результат {result}.");
            WorldChanges.Clear(world);
        }

        internal WorldState Restore()=>StateJson.FromJson<WorldState>(Recovery);
    }
}
