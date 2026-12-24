using System;

namespace Remains.Domain
{
    // One owner selects an event, never a localized string or an arbitrary catalog key.
    [Serializable]
    public struct NpcSpeechState
    {
        public double at;
        public ushort variation;
        public byte cue;
        public ushort delay;

        internal bool Active(double now)=>cue>0 && cue<=(byte)SpeechCue.LevitatedObject &&
            now>=at && now-at<4 && double.IsFinite(now);

        internal string Key(string voice,string language)
        {
            var action=(SpeechCue)cue;
            var (group,count)=OpponentSpeech.Group(voice,action,language);
            if(count==0)return null;
            // Keep the common choices aligned. Eight groups have one extra line in Ukrainian.
            int largest=OpponentSpeech.Group(voice,action,"uk").count;
            int index=variation%largest;
            if(index>=count)index=(variation/largest)%count;
            return OpponentSpeech.Filtered(voice,action,index,language)?null:OpponentSpeech.Key(voice,group,index);
        }
    }

    internal sealed class NpcSpeechClock
    {
        // Never advance the AI or damage RNG for a cosmetic event.
        readonly Random random;
        internal NpcSpeechClock(Random random=null)=>this.random=random??new Random();

        internal static string Source(string type)
        {
            int suffix=type.IndexOf('-');
            return suffix<0?type:type.Substring(0,suffix);
        }

        internal static string Voice(ActorState actor,string source)
        {
            string voice=OpponentSpeech.Voice(source);
            if((actor.orders & NpcOrders.Quiet)!=0 && voice is "robobrain" or "protect" or "gutsy" or "eqd" or "sentinel")return null;
            return voice;
        }

        internal int InitialDelay()=>random.Next(-50,50);

        internal bool Try(ActorState actor,string source,SpeechCue cue,double now)
        {
            ref var last=ref actor.perception.speech;
            if(!double.IsFinite(now) || now<0 || NpcPost.PreplacedBody(actor) || Voice(actor,source)==null ||
                cue==SpeechCue.Idle && (actor.orders & NpcOrders.Quiet)!=0)return false;
            if(cue==SpeechCue.Grenade && last.cue!=0)last.delay=(ushort)Math.Max(0,last.delay-20);
            if(last.cue!=0 && now-last.at<last.delay/30d &&
                !(cue==SpeechCue.Hit && random.NextDouble()<.05 || cue==SpeechCue.Death && random.NextDouble()<.5))return false;
            if(cue==SpeechCue.Attack && source is "raider8" or "raider9" && random.NextDouble()<.3)
                cue=source=="raider8"?SpeechCue.Fire:SpeechCue.Explosion;
            last=new NpcSpeechState {at=now,cue=(byte)cue,variation=(ushort)random.Next(65536),
                delay=(ushort)(cue==SpeechCue.Attack?random.Next(50,150):random.Next(110,260))};
            return true;
        }

        internal bool Observe(ActorState actor,string source,RaiderMind mind,int previous,bool sees,int tick,bool robot,double now)
        {
            const int alarm=RaiderBrain.MaxAlert;
            int alert=mind.alert;
            SpeechCue cue;
            if(alert>=alarm && sees && (previous<alarm || tick%10==1))cue=SpeechCue.Attack;
            else if(alert==alarm-1 && previous<alert && !sees)cue=SpeechCue.Heard;
            else if(alert<previous && alert>0 && alert<alarm && (robot || mind.aware))cue=SpeechCue.Search;
            else if(previous>0 && alert==0)
            {
                if(mind.aware)cue=SpeechCue.Clear;
                else if(robot || random.NextDouble()>=.5)return false;
                else cue=actor.factoryEnemy!=null && actor.health<actor.factoryEnemy.maxHealth?SpeechCue.Wounded:SpeechCue.Mistake;
            }
            else if(alert==0 && !sees && mind.state<=RaiderState.Stroll &&
                (robot?tick%30==1 && random.NextDouble()<.02:random.NextDouble()<.001))cue=SpeechCue.Idle;
            else return false;
            return Try(actor,source,cue,now);
        }

        internal void Damage(ActorState actor,Func<string,double> seconds)
        {
            if(actor.player || seconds==null || actor.perception==null || actor.health>0 && random.NextDouble()>=.5)return;
            string source=Source(actor.actorType);
            if(Voice(actor,source)==null)return;
            Try(actor,source,actor.health>0?SpeechCue.Hit:SpeechCue.Death,seconds(actor.level));
        }
    }
}
