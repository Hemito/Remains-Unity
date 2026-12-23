using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    // One encounter per campaign layer. Register on visual binding, including a restored world.
    // Read the live actor through the frame index so replacement snapshots and despawns are immediate.
    internal sealed class CampaignBossMeter
    {
        private string id,type;
        private float authoredHealth;

        public void Observe(ActorState actor)
        {
            if(actor==null || actor.player || actor.id==id && actor.actorType==type)return;
            if(!ChiefCombat.IsChief(actor.actorType) && actor.actorType is not
                ("bossultra" or "bossalicorn" or "bossnecr" or "bossdron" or "thunderhead" or "destr1"))return;
            id=actor.id;
            type=actor.actorType;
            // Raider chiefs have individual scaled health, not a creature spawn template.
            authoredHealth=ChiefCombat.IsChief(type)?0:CreatureCatalog.Load().Require(type).spawn.InitialHealth;
            if(authoredHealth<=0 && !(actor.factoryEnemy?.maxHealth>0))
                Debug.LogWarning($"Шкала босса пропущена, нет максимального здоровья, actor={id}, type={type}, level={actor.level}.");
        }

        public float Fraction(ActorFrameIndex actors,ActorState viewer,RoomLayout room)
        {
            if(id==null || room==null || viewer==null || actors?.Find(id) is not {down:false,health:>0} boss ||
                boss.actorType!=type || boss.level!=viewer.level || ActorPresence.Hidden(boss) || NecromancerCombat.Recovering(boss))return 0;
            if(id==CampaignFinal.ShipId ? !room.IsOpenSkyAt(viewer.Position) :
                !room.BoundsAt(viewer.Position).Contains(boss.Position))return 0;
            float maximum=boss.factoryEnemy?.maxHealth??authoredHealth;
            return maximum>0?Mathf.Clamp01(boss.health/maximum):0;
        }
    }
}
