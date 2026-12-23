using Remains.Content;
using Remains.Domain;

namespace Remains.Presentation
{
    // Реагируем на завершение показанного урока, а не на загрузку давно пройденного мира.
    internal sealed class TunnelLessonHints
    {
        string world,branch,actor,previous,hint;
        bool openSkills,walk;
        internal const string Walk="trWalk";
        internal const string Granted="perkLevit";

        internal string Observe(WorldState state,ActorState player,bool available,out bool skills)
        {
            skills=false;
            if(player is not {level:"begin",down:false,health:>0} || state?.campaign?.training!=true)
            {
                actor=null;
                return null;
            }
            if(world!=state.worldId || branch!=state.branchId || actor!=player.id)
            {
                world=state.worldId;
                branch=state.branchId;
                actor=player.id;
                previous=hint=null;
                openSkills=walk=false;
            }
            var campaign=state.campaign;
            if(previous==TunnelLesson.Exit && campaign.conversations.Contains(TunnelLesson.Exit))openSkills=true;
            if(previous==TunnelOpening.Dialogue && campaign.conversations.Contains(TunnelOpening.Dialogue))walk=true;
            previous=campaign.lesson?.dialogue;
            if(!available)return null;
            if(walk){walk=false;return Walk;}
            if(openSkills)
            {
                openSkills=false;
                skills=true;
                return null;
            }
            string current=campaign.lesson is {phase:TunnelLesson.Phase.Granted}
                ?Granted:FactoryContentSources.TunnelHint(state,player);
            if(current==hint)return null;
            hint=current;
            return current;
        }

        internal static string WalkText(string text,string left,string right)=>Format(text,left).Replace("@2",right);
        internal static string Format(string text,string jump)=>text.Replace("[br]","\n").Replace("@1",jump);
    }
}
