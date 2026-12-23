using System;
using System.Collections.Generic;
using System.IO;
using Remains.Serialization;

namespace Remains.Domain
{
    // GameData.dialHelpCovert1 and sovietStory. The host changes phase at room boundaries.
    [Serializable]
    public sealed class CouncilVisit : ExtensibleState
    {
        internal const string Level=ZebraEncounter.Village,Invitation="dialHelpCovert1",Dialogue="dialSoviet";
        internal const int Transfer=60,Speak=62,Return=66;
        public enum Phase { Leaving, Entering, Talking, Returning }
        public Phase phase;
        public double started;
        public List<string> members=new();

        internal bool Includes(ActorState actor)=>actor is {player:true,level:Level} && members.Contains(actor.id);

        internal static bool Begin(CampaignState state,string level,double? time,string visitor,IReadOnlyList<ActorState> party)
        {
            if(level!=Level || state.council!=null || state.departure!=null || party==null ||
                !state.Done(CampaignAllies.Community,1) || state.Done(CampaignAllies.Community,2) ||
                time is not double now || !double.IsFinite(now) || now<0)return false;
            var scene=new CouncilVisit {started=now};
            foreach(var member in party)
                if(member is {player:true,level:Level,connected:true,down:false,health:>0})
                    scene.members.Add(member.id);
            if(!scene.members.Contains(visitor))return false;
            state.council=scene;
            return true;
        }

        internal static bool Finish(CampaignState state,string level,double? time)
        {
            if(level!=Level || !state.Done(CampaignAllies.Community,1) || state.Done(CampaignAllies.Community,2) ||
                !state.conversations.Contains(Invitation))return false;
            // Pre-203 saves between the two lines never moved to the council room.
            if(state.council is {} visit)
            {
                if(visit.phase!=Phase.Talking || time is not double now || !double.IsFinite(now) ||
                    now<visit.started)return false;
                visit.started=now;
                visit.phase=Phase.Returning;
            }
            state.objectives[CampaignAllies.Community].Add(2);
            return true;
        }

        internal int Tick(double now)
        {
            if(!double.IsFinite(now) || now<0)throw new InvalidOperationException("Нет часов совета общины.");
            return (int)Math.Clamp(Math.Floor((now-started)*30+1e-7),0,Return);
        }

        // Camera.dblack changes opacity by 3% per tick. The last fade follows five stage commands.
        internal float Darkness(int tick)=>phase switch
        {
            Phase.Leaving=>Math.Clamp((tick+1)*.03f,0,1),
            Phase.Entering=>Math.Clamp(1-tick*.03f,0,1),
            Phase.Returning=>Math.Clamp((tick-4)*.03f,0,1),
            _=>0
        };

        internal void Validate(CampaignState state)
        {
            bool recorded=phase==Phase.Returning;
            if(!Enum.IsDefined(typeof(Phase),phase) || !double.IsFinite(started) || started<0 ||
                members==null || members.Count==0 || members.Exists(string.IsNullOrEmpty) ||
                new HashSet<string>(members).Count!=members.Count || state.pending.ContainsKey(Level) ||
                state.departure!=null || CampaignMeeting.Find(state,Level)!=null ||
                !state.Done(CampaignAllies.Community,1) || !state.conversations.Contains(Invitation) ||
                state.Done(CampaignAllies.Community,2)!=recorded || state.conversations.Contains(Dialogue)!=recorded)
                throw new InvalidDataException("Повреждена сцена совета общины в Ковертсайне.");
        }
    }
}
