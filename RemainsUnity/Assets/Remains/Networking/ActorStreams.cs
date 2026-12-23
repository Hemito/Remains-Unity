using System;
using System.Collections.Generic;
using System.IO;
using Mirror;
using Remains.Domain;
using Remains.Persistence;
using Remains.Serialization;

namespace Remains.Networking
{
    // A receiver without the base of a pieces message asks its sender for the actor's full text.
    public struct ActorResyncRequest : NetworkMessage {public string actor;}

    // Actor updates as pieces (ActorText): each stream (a client to the host, the host to everyone) numbers its
    // messages per actor; after the first, a message carries the template and only the cold texts that changed since
    // the previous one (a telekinesis mana tick no longer sends ~50 KB of inventory and content history).
    public sealed class ActorPiecesSender
    {
        private readonly Dictionary<string,(uint sequence,ActorStreamFrame pieces)> sent=new(StringComparer.Ordinal);
        public void Clear()=>sent.Clear();
        public void Forget(string actorId) {if(actorId!=null) sent.Remove(actorId);}
        public ActorMessage Next(ActorState actor)
        {
            if(string.IsNullOrEmpty(actor?.id)) throw new ArgumentException("Сообщение персонажа без ID.");
            var next=ActorStreamFrame.Capture(actor);
            if(!sent.TryGetValue(actor.id,out var previous)) {sent[actor.id]=(1,next);return Full(actor.id,1,next);}
            uint sequence=unchecked(previous.sequence+1);if(sequence==0) sequence=1;
            var message=next.Delta(previous.pieces);
            message.actor=actor.id;
            message.baseSequence=previous.sequence;
            message.sequence=sequence;
            sent[actor.id]=(sequence,next);
            return message;
        }
        // The last state sent for this actor again, whole (for a receiver that lacks its base).
        public bool TryFull(string actorId,out ActorMessage message)
        {
            message=default;
            if(actorId==null || !sent.TryGetValue(actorId,out var state)) return false;
            message=Full(actorId,state.sequence,state.pieces);return true;
        }
        private static ActorMessage Full(string actorId,uint sequence,ActorStreamFrame pieces)
            =>new ActorMessage {actor=actorId,sequence=sequence,json=pieces.Full()};
    }

    public sealed class ActorPiecesReceiver
    {
        private readonly Dictionary<string,(uint sequence,ActorStreamFrame pieces)> received=new(StringComparer.Ordinal);
        public void Clear()=>received.Clear();
        // The actor of a message, strictly checked (whole, or by its template and changed cold texts); false when a
        // pieces message does not continue this receiver's base: the caller asks the sender for the full text.
        public bool TryRead(ActorMessage message,out ActorState actor)
        {
            actor=null;
            if(message.json!=null)
            {
                actor=StateJson.FromJson<ActorState>(message.json);
                if(message.actor!=null)
                {
                    if(actor.id!=message.actor) throw new InvalidDataException($"Сообщение персонажа {message.actor} содержит другого персонажа {actor.id}.");
                    received[message.actor]=(message.sequence,ActorStreamFrame.Capture(actor));
                }
                return true;
            }
            if(message.actor==null || message.template==null || message.cold==null || message.cold.Length!=ActorText.Cold.Count)
                throw new InvalidDataException($"Неполное сообщение персонажа по частям: actor={message.actor}.");
            if(!received.TryGetValue(message.actor,out var previous) || previous.sequence!=message.baseSequence) return false;
            var next=previous.pieces.Apply(message,out actor);
            if(actor.id!=message.actor) throw new InvalidDataException($"Сообщение персонажа {message.actor} содержит другого персонажа {actor.id}.");
            received[message.actor]=(message.sequence,next);
            return true;
        }
    }
}
