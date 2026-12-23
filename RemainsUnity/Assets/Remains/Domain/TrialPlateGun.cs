using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Serialization;

namespace Remains.Domain
{
    [Serializable]
    public sealed class TrialGunState : ExtensibleState
    {
        public string profile;
        public int fired,pending;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int direction;
        public double nextAt;
    }

    // One magazine and one resumable burst per emitter, even when several plates close at once.
    internal sealed class TrialPlateGun
    {
        readonly string level;
        readonly TrialEmitter emitter;
        readonly WeaponDefinition weapon;
        readonly TrialProgress progress;
        readonly int capacity,burst;
        readonly float damage;
        TrialGunState state;

        public TrialPlateGun(string level,TrialProgress progress,TrialEmitter emitter,int rank)
            :this(level,progress.guns?.GetValueOrDefault(emitter.id),emitter,rank)
        {
            this.progress=progress;
        }

        internal int Capacity=>capacity;
        internal TrialPlateGun(string level,TrialGunState saved,TrialEmitter emitter,int rank)
        {
            this.level=level;this.emitter=emitter;
            state=saved;
            weapon=WeaponCatalog.Get(emitter.profile);
            capacity=weapon.magazineSize==1?3:weapon.magazineSize;
            burst=ProgressionCatalog.Original.TrapBurst(emitter.profile);
            damage=1+.05f*rank;
            if(capacity<=0 || weapon.projectileSpeed<=0 || weapon.cooldown<=0 ||
                state!=null && (state.profile!=emitter.profile || state.fired<0 || state.fired>capacity ||
                    state.pending<0 || state.pending>Math.Min(burst,capacity-state.fired) || !double.IsFinite(state.nextAt)))
                throw new InvalidOperationException($"Некорректная пушка {emitter.id}, профиль {emitter.profile}, магазин {capacity}, очередь {burst}.");
        }

        public void Trigger()
        {
            if(state==null)
            {
                state=new TrialGunState {profile=emitter.profile};
                (progress.guns??=new()).Add(emitter.id,state);
            }
            if(state.pending==0)state.pending=Math.Min(burst,capacity-state.fired);
        }

        public void Step(double now,string owner,Action<AttackEvent> launch)
        {
            if(state==null || state.pending==0 || now<state.nextAt || string.IsNullOrEmpty(owner))return;
            if(launch==null)throw new InvalidOperationException($"Нет обработчика выстрела для {emitter.id}.");
            string volley=$"trial:{emitter.id}:{++state.fired}";
            state.pending--;
            state.nextAt=now+weapon.cooldown;
            for(int i=0;i<weapon.Pellets;i++)
            {
                var shot=emitter.Aim(level,owner,i==0?volley:$"{volley}:{i}");
                if(i!=0)shot.volley=volley;
                shot.progressionDamageMultiplier=damage;
                ProjectileLaunch.PrepareOwnerLaunch(shot,weapon,UnityEngine.Random.value,UnityEngine.Random.value);
                launch(shot);
            }
        }
    }
}
