using System;
using System.IO;
using Remains.Serialization;

namespace Remains.Domain
{
    [Serializable]
    public sealed class EnclavePostState : ExtensibleState
    {
        internal const string Level="post",Lower="post:1,0:postE2",Upper="post:1,0:postE1",Dialogue="dialEncl1";
        // Script.step выполняет по одной команде. После закрытия диалога следуют off, control on (1 с),
        // fraction E2, fraction E1 (5 с), alarm. Внутренняя зона сразу меняет сторону обоих.
        internal const double LowerDelay=31d/30,UpperDelay=32d/30,AlarmDelay=UpperDelay+5;
        // Script.run отключает управление сразу. Первый step включает музыку на 30 тактов.
        internal const double MusicDelay=1d/30,DialogueDelay=MusicDelay+1;
        public double? approachedAt;
        public string visitor;
        public bool musicStarted;
        public double? dialogueEnded;
        public int hostile;
        public RoomAlarmState alarm;

        internal static bool Begin(CampaignState state,string actorId,double? now)
        {
            if(state.post?.approachedAt!=null || state.conversations.Contains(Dialogue) || state.pending.ContainsKey(Level))
                return false;
            if(string.IsNullOrEmpty(actorId) || !now.HasValue || !double.IsFinite(now.Value) || now.Value<0)
                throw new InvalidOperationException("Для встречи на посту нужны часы уровня и ID игрока.");
            var post=state.post??=new EnclavePostState();
            post.approachedAt=now;
            post.visitor=actorId;
            return true;
        }

        internal bool HoldsInput(ActorState actor)=>visitor!=null && actor is {level:Level,down:false,health:>0} && visitor==actor.id;

        internal bool AdvanceIntro(CampaignState state,double now)
        {
            if(visitor==null || approachedAt is not double at || now<at+MusicDelay)return false;
            bool changed=!musicStarted;
            musicStarted=true;
            if(now<at+DialogueDelay)return changed;
            state.pending.Add(Level,Dialogue);
            visitor=null;
            return true;
        }

        internal static bool Sentry(string id)=>id is Lower or Upper;

        internal static int Hostile(CampaignState state)
        {
            // До появления таймера весь патруль становился враждебным сразу после диалога.
            // Уже прошедшей группе не выдаём новую волну при загрузке.
            return state.post?.hostile??(state.conversations.Contains(Dialogue)?2:0);
        }

        internal static NpcOrders Orders(CampaignState state,ActorState source)
        {
            if(state==null || source.level!=Level || !Sentry(source.id))return source.orders;
            return Hostile(state)>=(source.id==Lower?1:2)?source.orders & ~NpcOrders.PlayerFaction:source.orders;
        }

        internal static bool Provoke(WorldState world,int count)
        {
            var state=world.campaign;
            int previous=Hostile(state);
            if(count<=previous)return false;
            (state.post??=new EnclavePostState()).hostile=count;
            for(int i=previous;i<count;i++)
            {
                var actor=world.Find(i==0?Lower:Upper);
                if(actor==null)continue; // Не возвращать удалённого бойца.
                actor.orders&=~NpcOrders.PlayerFaction;
                actor.target=null;
                actor.perception=new NpcPerceptionMemory();
                if(actor.attackBusy)NpcAttackRules.Cancel(actor);
                else actor.revision++;
                WorldChanges.Mark(world,actor);
            }
            return true;
        }

        internal void Validate(CampaignState state)
        {
            if(approachedAt is double entered)
            {
                bool pending=state.pending.TryGetValue(Level,out var id);
                if(!double.IsFinite(entered) || entered<0 ||
                    (visitor!=null ? visitor.Length==0 || pending || dialogueEnded.HasValue :
                        !musicStarted || (dialogueEnded.HasValue ? dialogueEnded.Value<entered+DialogueDelay : id!=Dialogue)))
                    throw new InvalidDataException("Повреждено вступление на посту Анклава.");
            }
            else if(visitor!=null || musicStarted)throw new InvalidDataException("Нет времени начала встречи на посту Анклава.");
            if(hostile<0 || hostile>2 || dialogueEnded.HasValue!=state.conversations.Contains(Dialogue) ||
                dialogueEnded is double at && (!double.IsFinite(at) || at<0) ||
                !approachedAt.HasValue && !dialogueEnded.HasValue && hostile!=2 || alarm!=null && (hostile!=2 || !dialogueEnded.HasValue ||
                Math.Abs(alarm.started-(dialogueEnded.Value+AlarmDelay))>.0001))
                throw new InvalidDataException("Повреждено состояние охранного поста Анклава.");
            alarm?.Validate();
        }
    }
}
