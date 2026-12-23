using System;
using System.IO;
using Remains.Serialization;

namespace Remains.Domain
{
    // GameData.dialWat1 / dialWat2. Only the second departure suspends the reader's input.
    [Serializable]
    public sealed class ObserverDeparture : ExtensibleState
    {
        internal const string Npc="observer",First="dialWat1",Last="dialWat2",Epilogue="dialWat3";
        internal const string Level=ZebraEncounter.Village;
        public double started;
        public string reader;

        internal static bool Offered(CampaignState state)=>state.Done(CampaignAllies.Community,7) &&
            state.conversations.Contains("dialHelpCovert4") && !state.conversations.Contains(First) &&
            !state.Done(CampaignEnclave.Home,3) && state.departure==null;

        internal static bool Visible(CampaignState state)=>state.departure!=null ||
            !state.Done(CampaignEnclave.Home,5) && (state.Done(CampaignEnclave.Home,3) ||
                state.Done(CampaignAllies.Community,7) && !state.conversations.Contains(First));

        internal static bool Begin(CampaignState state,string level,string line,double? time,string visitor)
        {
            if(level!=Level || state.departure!=null || time is not double now || !double.IsFinite(now) || now<0 ||
                line==Last && string.IsNullOrEmpty(visitor))return false;
            state.departure=new ObserverDeparture {started=now,reader=line==Last?visitor:null};
            return true;
        }

        internal bool Holds(ActorState actor)=>reader!=null && actor is {level:Level,down:false,health:>0} && actor.id==reader;

        internal bool Advance(CampaignState state,double? time,double duration)
        {
            if(time is not double now || !double.IsFinite(now) || now<0)
                throw new InvalidOperationException("Нет часов Ковертсайна для отлёта Наблюдателя.");
            if(now<started+duration)return false;
            state.departure=null;
            return true;
        }

        internal void Validate(CampaignState state)
        {
            bool last=reader!=null;
            if(!double.IsFinite(started) || started<0 || reader=="" || state.pending.ContainsKey(Level) ||
                !state.conversations.Contains(last?Last:First) || state.conversations.Contains(Epilogue) ||
                last!=state.Done(CampaignEnclave.Home,5) || !last && state.Done(CampaignEnclave.Home,3))
                throw new InvalidDataException("Повреждён отлёт Наблюдателя в Ковертсайне.");
        }
    }
}
