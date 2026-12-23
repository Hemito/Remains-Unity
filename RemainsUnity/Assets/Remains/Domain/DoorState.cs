using System;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable]
    public sealed class DoorState : ExtensibleState
    {
        public string id,definition,level,surfaceTexture;
        // Lower-left corner of the closed blocking volume, independent of artwork.
        public float x,y,width,height;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool trialSealed;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool switchLocked;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public string campaignKey;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public double closeDelay;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public double closeAt;
        public bool open;
        public int alarmLevel;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int coverSignal;
        public bool interactive=true;
        public DoorIntegrity integrity;
        public DoorInteractionVolume interaction;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public DoorSkillLock skillLock;
        public long revision;
        // Только живая клиентская копия. Ревизии после этой границы ещё не подтверждены.
        [NonSerialized] public long? predictedFromRevision;
        // A search hint only. The current body in this slot must still intersect the opening.
        [NonSerialized] internal int occupancySlot=-1;
        public Rect Bounds=>new(x,y,width,height);
        public bool Destroyed=>integrity!=null && integrity.health<=0;
        public bool Blocks=>!open && !Destroyed;
        public bool CanInteract=>interactive && !switchLocked && !trialSealed && !Destroyed;
        // Interact checks the carried key at use time. NPCs and ordinary signals cannot supply it.
        internal bool CanUse(ActorState actor)
        {
            if(CanInteract)return true;
            if(!interactive || !switchLocked || trialSealed || Destroyed || campaignKey!=CampaignKeys.Cellar ||
                actor is not {player:true,connected:true} || actor.level!=level)return false;
            foreach(var item in actor.inventory)
                if(item.definition is CampaignKeys.CellarItem or CampaignKeys.Cellar && InventoryAvailability.Count(actor,item)>0)
                    return true;
            return false;
        }
        public bool Locked=>skillLock!=null && !skillLock.unlocked;
        public bool LockJammed=>Locked && (skillLock.lockHealth==0 || skillLock.hackAttemptsRemaining==0);
        // Absence is the explicit legacy policy: interaction equals physical bounds.
        public Rect InteractionBounds=>interaction==null?Bounds:interaction.BoundsFrom(Bounds);
        public float DistanceTo(Vector2 point)
        {
            var bounds=InteractionBounds;
            return Vector2.Distance(point,new Vector2(Mathf.Clamp(point.x,bounds.xMin,bounds.xMax),Mathf.Clamp(point.y,bounds.yMin,bounds.yMax)));
        }
        public void Validate()
        {
            if(!double.IsFinite(closeDelay) || closeDelay<0 || !double.IsFinite(closeAt) || closeAt<0 || alarmLevel<0 || string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(definition) || string.IsNullOrWhiteSpace(level) ||
                string.IsNullOrWhiteSpace(surfaceTexture) || revision<0 || !float.IsFinite(x) || !float.IsFinite(y) ||
                !float.IsFinite(width) || !float.IsFinite(height) || width<=0 || height<=0 || !float.IsFinite(x+width) || !float.IsFinite(y+height))
                throw new InvalidOperationException($"Некорректная дверь: id={id}, type={definition}, level={level}, bounds=({x},{y},{width},{height}), revision={revision}.");
            integrity?.Validate(id);interaction?.Validate(Bounds,id);
            if(skillLock!=null && (skillLock.difficulty<=0 || skillLock.masterRank<0 ||
               !LockSkillRules.Supported(skillLock.kind) || open && !skillLock.unlocked ||
               skillLock.lockHealth is float hp && (!float.IsFinite(hp) || hp<0)))
                throw new InvalidOperationException($"Некорректный замок двери {id}: тип={skillLock.kind}, сложность={skillLock.difficulty}.");
        }
    }

    [Serializable]
    public sealed class DoorSkillLock
    {
        public int kind,difficulty,masterRank;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool blocksRune;
        public bool unlocked;
        public float? lockHealth;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? hackAttemptsRemaining;
    }
}
