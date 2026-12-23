using System;
using System.Collections.Generic;
using System.IO;
using Remains.Domain;
using Remains.Persistence;
using Remains.Serialization;

namespace Remains.Networking
{
    // Private stream base. Gameplay may mutate either the original or the decoded actor.
    // Keep immutable IDs, never the actor's mutable lists. Only full sync serializes both logs.
    internal sealed class ActorStreamFrame
    {
        private readonly string template;
        private readonly string[] cold;
        private readonly string[] attacks,explosions;

        private ActorStreamFrame(string template,string[] cold,ActorState actor)
        {
            this.template=template;
            this.cold=cold;
            attacks=actor.resolvedAttacks?.ToArray();
            explosions=actor.resolvedExplosions?.ToArray();
        }

        public static ActorStreamFrame Capture(ActorState actor)
        {
            string template=StateJson.ToJsonWithHoles(actor,ActorText.Cold,out var cold,EncodeField);
            return new ActorStreamFrame(template,cold,actor);
        }

        private static string EncodeField(int index,object field)
            =>index==ActorText.Attacks || index==ActorText.Explosions?"[]":StateJson.ToJson(field);

        public string Full()
        {
            var fields=(string[])cold.Clone();
            fields[ActorText.Attacks]=attacks==null?null:StateJson.ToJson(attacks);
            fields[ActorText.Explosions]=explosions==null?null:StateJson.ToJson(explosions);
            return ActorText.Join(template,fields);
        }

        public ActorMessage Delta(ActorStreamFrame previous)
        {
            var changed=new string[cold.Length];
            for(int i=0;i<changed.Length;i++)changed[i]=cold[i]==previous.cold[i]?null:cold[i];
            changed[ActorText.Attacks]=Change(previous.attacks,attacks,out bool appendAttacks);
            changed[ActorText.Explosions]=Change(previous.explosions,explosions,out bool appendExplosions);
            return new ActorMessage {template=template,cold=changed,appendAttacks=appendAttacks,appendExplosions=appendExplosions};
        }

        private static string Change(string[] prior,string[] next,out bool append)
        {
            append=false;
            if(next==null)return null; // Literal null in the template.
            if(prior!=null && prior.Length<=next.Length && next.AsSpan(0,prior.Length).SequenceEqual(prior))
            {
                if(prior.Length==next.Length)return null;
                if(prior.Length>0)
                {
                    append=true;
                    return StateJson.ToJson(next.AsSpan(prior.Length).ToArray());
                }
            }
            return StateJson.ToJson(next);
        }

        public ActorStreamFrame Apply(ActorMessage message,out ActorState actor)
        {
            var fields=new string[cold.Length];
            for(int i=0;i<fields.Length;i++)fields[i]=message.cold[i]??cold[i];
            // Parse the template and every present part strictly. For journals this parses
            // just the received array, then combines it with our already validated base.
            actor=ActorText.Read(message.template,fields,_=>true,null);
            Restore(ActorText.Attacks,actor.resolvedAttacks,attacks,message.appendAttacks);
            Restore(ActorText.Explosions,actor.resolvedExplosions,explosions,message.appendExplosions);
            return new ActorStreamFrame(message.template,fields,actor);

            void Restore(int index,List<string> entries,string[] prior,bool append)
            {
                bool sent=message.cold[index]!=null;
                if(append && (!sent || prior==null || prior.Length==0 || entries==null || entries.Count==0) ||
                    sent && entries==null || entries!=null && !sent && prior==null)
                    throw new InvalidDataException($"Некорректное обновление {ActorText.Cold[index]} для {message.actor}, пакет {message.sequence}.");
                if(entries!=null && (append || !sent))entries.InsertRange(0,prior);
                fields[index]=entries==null?null:"[]";
            }
        }
    }
}
