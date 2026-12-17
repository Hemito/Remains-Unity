using System;
using Remains.Content;

namespace Remains.Domain
{
    // A room-scripted emitter has no autonomous AI. The server owns the link and
    // starts one ordinary, resumable flight per accepted switch operation.
    [Serializable]
    public sealed class TrialEmitter
    {
        public string id,profile;
        public float x,y;
        public int direction;

        public void Validate(string button)
        {
            if(string.IsNullOrEmpty(id) || string.IsNullOrEmpty(profile) || !float.IsFinite(x) ||
                !float.IsFinite(y) || direction is not (-1 or 1))
                throw new InvalidOperationException($"Кнопка {button}: некорректный источник {id}, профиль {profile}.");
        }

        internal AttackEvent Aim(string level,string owner,string shotId)=>new AttackEvent
        {
            id=shotId,attacker=id,level=level,sourceOwner=owner,
            weapon=profile,originX=x,originY=y,endX=x+direction,endY=y
        };

        public AttackEvent Create(MechanismButtonState button,string owner)
        {
            Validate(button.id);
            var shot=Aim(button.level,owner,$"trial:{button.id}:{button.revision}");
            var definition=WeaponCatalog.Get(profile);
            ProjectileLaunch.Prepare(shot,definition,definition.projectileSpeed);
            return shot;
        }
    }
}
