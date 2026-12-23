using Remains.Content;
using Remains.Domain;

namespace Remains.Presentation
{
    // Resolve the original name from the room, never from a networked profile or the weapon variant.
    internal static class NamedOpponent
    {
        internal static string Name(WorldState world,ActorState target)
        {
            var name=FactoryContentSources.OpponentName(world,target);
            return name.key==null?null:GameLocalization.Text(name.key,null,nameof(NamedOpponent));
        }

        internal static string Victory(WorldState world,ActorState viewer,ActorState target)
        {
            if(viewer==null || target==null || viewer.level!=target.level)return null;
            var name=FactoryContentSources.OpponentName(world,target);
            if(!name.hero)return null;
            string title=GameLocalization.Text(name.key,null,nameof(NamedOpponent));
            return string.IsNullOrEmpty(title)?null:CampaignText.Read("info:killHero[0]/n[0]").Replace("@1",title);
        }
    }
}
