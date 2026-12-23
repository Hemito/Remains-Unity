using System;
using System.Collections.Generic;
using Remains.Serialization;
using Newtonsoft.Json.Linq;

namespace Remains.Domain
{
    public enum MechanismOperationOutcome {Rejected,Unchanged,Changed,Duplicate}
    public readonly struct MechanismOperationResult
    {
        public MechanismOperationOutcome Outcome {get;}
        public string Reason {get;}
        public bool Changed=>Outcome==MechanismOperationOutcome.Changed;
        public MechanismOperationResult(MechanismOperationOutcome outcome,string reason=null) {Outcome=outcome;Reason=reason;}
    }

    // Mutates only canonical domain records. The caller coordinates pause, authentication,
    // persistence/recovery and publish-after-commit; Changed is not a durable acknowledgement.
    public sealed class MechanismOperations
    {
        private readonly WorldState world;
        private readonly Dictionary<(string level,string room,string group),List<MovingPlatformState>> platformGroups=new();
        private readonly Dictionary<string,List<MechanismButtonState>> areas=new(StringComparer.Ordinal);
        private readonly IButtonRepairRule repairRule;
        private readonly Func<string,bool> supportedRepairState;
        public MechanismOperations(WorldState world,IButtonRepairRule repairRule=null,Func<string,bool> supportedRepairState=null)
        {
            MechanismPersistence.ValidateWorld(world,supportedRepairState:supportedRepairState);
            if(world.mechanismVersion!=1) throw new InvalidOperationException("Перед операциями механизмов требуется явная миграция мира "+world.worldId);
            foreach(var platform in world.movingPlatforms)
            {
                var key=(platform.level,platform.roomId,platform.groupId);
                if(!platformGroups.TryGetValue(key,out var members))platformGroups.Add(key,members=new List<MovingPlatformState>());
                members.Add(platform);
            }
            foreach(var area in world.mechanismButtons)
            {
                if(!area.IsArea || area.RepeatingContact || area.pressed || area.removed) continue;
                if(!areas.TryGetValue(area.level,out var group)) areas.Add(area.level,group=new List<MechanismButtonState>());
                group.Add(area);
            }
            this.world=world;this.repairRule=repairRule??new HoldButtonRepairRule();this.supportedRepairState=supportedRepairState??MechanismRepairStates.BuiltIn;
        }
        public MechanismOperationResult TryActivate(ActorState actor,MechanismButtonState button,MovingPlatformState platform,
            MovingPlatformDefinition type,double elapsed,long expectedRevision,float accessRadius,string operationId)
        {
            var duplicate=Transaction(operationId);if(duplicate.HasValue) return duplicate.Value;
            if(actor==null || !world.actors.Contains(actor)) return Rejected("Персонаж не является текущей записью мира.");
            if(!Canonical(button,platform)) return Rejected("Кнопка или платформа не являются текущими записями мира.");
            ValidatePlatform(platform,type);button.ValidateLink(platform,supportedRepairState);ValidateElapsed(elapsed);
            string reason=MechanismButtonAccess.Rejection(actor,button,accessRadius);
            if(reason!=null) return Rejected(reason);
            if(button.repairState!=MechanismRepairStates.Ready) return Rejected("Кнопка не исправна: требуется завершённый ремонт.");
            if(platform.removed) return Rejected("Платформа больше недоступна.");
            if(button.revision!=expectedRevision) return Rejected("Состояние кнопки уже изменилось. Повторите взаимодействие.");
            // An elapsed segment is still active until Complete explicitly commits its endpoint.
            if(platform.segment!=null) return Rejected("Платформа уже движется или ожидает фиксации прибытия.");
            CanIncrement(world.revision,"world="+world.worldId);CanIncrement(button.revision,"button="+button.id);CanIncrement(platform.revision,"platform="+platform.id);
            // Validate all members before starting any segment, including paired move3 platforms.
            var group=platformGroups[(platform.level,platform.roomId,platform.groupId)];
            foreach(var member in group)
            {
                if(member.removed || member.segment!=null)return Rejected("Платформа уже движется или ожидает фиксации прибытия.");
                ValidatePlatform(member,type);
                CanIncrement(member.revision,"platform="+member.id);
                Start(member).Validate(member.id);
            }
            MovingPlatformSegment Start(MovingPlatformState p)=>new MovingPlatformSegment
            {
                sequence=p.revision+1,fromEndpoint=p.endpoint,toEndpoint=1-p.endpoint,
                startElapsedSeconds=elapsed,durationSeconds=p.Duration(type.durationSeconds)
            };
            button.pressed=!button.pressed;button.Changed(world);
            if(button.pressed)TrialProgress.Record(world,button.level,button.id,"box");
            void Activate(MovingPlatformState p)
            {
                p.segment=Start(p);p.revision++;
                WorldChanges.Mark(world,p);
            }
            foreach(var member in group)Activate(member);
            Finish(operationId);return new MechanismOperationResult(MechanismOperationOutcome.Changed);
        }
        // Interact.command "swap", or "open" from an area: each door of the group turns. Closing is refused where a body
        // stands: that door stays open rather than shutting on it.
        public MechanismOperationResult TryToggleDoors(ActorState actor,MechanismButtonState button,float accessRadius,long expectedRevision,string operationId,double now=0)
        {
            var duplicate=Transaction(operationId);if(duplicate.HasValue) return duplicate.Value;
            if(actor==null || !world.actors.Contains(actor)) return Rejected("Персонаж не является текущей записью мира.");
            if(button==null || !world.mechanismButtons.Contains(button) || !button.DirectControl) return Rejected("Кнопка не управляет дверями.");
            button.Validate(supportedRepairState);
            string reason=MechanismButtonAccess.Rejection(actor,button,accessRadius,now);
            if(reason!=null) return Rejected(reason);
            if(button.repairState!=MechanismRepairStates.Ready) return Rejected("Кнопка не исправна: требуется завершённый ремонт.");
            if(button.revision!=expectedRevision) return Rejected("Состояние кнопки уже изменилось. Повторите взаимодействие.");
            CanIncrement(world.revision,"world="+world.worldId);CanIncrement(button.revision,"button="+button.id);
            if(button.trial?.Locked(world,button)==true)return Rejected(TravelNotice.Unavailable);
            if(button.id==CampaignFinal.Control && world.campaign?.conversations.Contains("dialEncl4")!=true)
                return Rejected(TravelNotice.Unavailable);
            if(button.trial!=null)
            {
                if(button.trial.disorientSeconds>0 && !actor.player)return Rejected(TravelNotice.Unavailable);
                TrialSwitch.Press(world,button,now);
                if(button.trial.disorientSeconds>0)
                {
                    PsychicEffects.Apply(actor,"disorient",button.trial.disorientSeconds);
                    actor.revision++;
                    WorldChanges.Mark(world,actor);
                }
            }
            else
            {
                ToggleDoors(button,false);
                button.pressed=!button.pressed;button.Changed(world);
            }
            Finish(operationId);return new MechanismOperationResult(MechanismOperationOutcome.Changed);
        }
        public bool StepAreas(IReadOnlyList<ActorState> players,Action<string,int,string> award)
        {
            bool changed=false;
            for(int i=0;i<players.Count;i++)
            {
                var actor=players[i];
                if(!actor.player || !actor.connected || actor.level==null || !areas.TryGetValue(actor.level,out var group)) continue;
                for(int j=0;j<group.Count;j++)
                {
                    var area=group[j];
                    if(area.pressed || area.removed) continue;
                    var bounds=new UnityEngine.Rect(area.x-area.areaWidth*.5f,area.y,area.areaWidth,area.areaHeight);
                    if(!bounds.Contains(actor.Position) || !OpenArea(area)) continue;
                    changed=true;
                    award(area.level,area.objectiveExperience,area.id);
                }
            }
            return changed;
        }

        // An area fires once: true when it did.
        public bool OpenArea(MechanismButtonState area)
        {
            if(area==null || !area.IsArea || area.RepeatingContact || area.pressed || area.removed) return false;
            CanIncrement(world.revision,"world="+world.worldId);CanIncrement(area.revision,"button="+area.id);
            if(area.trial?.platform!=null || area.trial?.action=="close")
            {
                var clock=world.levelTimes.Find(t=>t.level==area.level) ??
                    throw new InvalidOperationException("Нет времени уровня для зоны "+area.id);
                TrialSwitch.Press(world,area,clock.elapsedSeconds);
            }
            else
            {
                ToggleDoors(area,true);
                area.pressed=true;area.Changed(world);
            }
            world.revision++;
            return true;
        }
        private void ToggleDoors(MechanismButtonState button,bool openOnly)
        {
            foreach(string id in button.doors)
            {
                var door=world.FindDoor(id);
                if(door==null) {UnityEngine.Debug.LogWarning($"Кнопка {button.id}: нет двери группы {id}.");continue;}
                if(door.trialSealed || door.Destroyed || door.Locked || openOnly && door.open) continue;
                if(door.open && DoorOccupancy.IsOccupied(world,door)) continue;
                CanIncrement(door.revision,"door="+door.id);
                door.open=!door.open;door.revision++;
                WorldChanges.Mark(world,door);
            }
        }
        public MechanismOperationResult ApplyRepair(ActorState actor,MechanismButtonState button,ButtonRepairCandidate candidate,
            float accessRadius,string operationId)
        {
            var duplicate=Transaction(operationId);if(duplicate.HasValue) return duplicate.Value;
            if(actor==null || !world.actors.Contains(actor)) return Rejected("Персонаж не является текущей записью мира.");
            if(candidate==null || candidate.AttemptId!=operationId) return Rejected("Кандидат ремонта не соответствует ID операции.");
            if(button==null || !world.mechanismButtons.Contains(button)) return Rejected("Кнопка ремонта не является текущей записью мира.");
            button.Validate(supportedRepairState);
            button.ValidateLink(world.movingPlatforms.Find(p=>p.id==button.platformId),supportedRepairState);
            if(!candidate.MatchesActor(actor) || !candidate.MatchesTarget(button)) return Rejected("Персонаж или кнопка изменились после начала ремонта.");
            string access=MechanismButtonAccess.Rejection(actor,button,accessRadius);
            if(access!=null) return Rejected(access);
            string reason=repairRule.Rejection(actor,button,accessRadius);
            if(reason!=null) return Rejected(reason);
            CanIncrement(world.revision,"world="+world.worldId);CanIncrement(button.revision,"button="+button.id);
            button.repairState=candidate.RepairState;button.Changed(world);
            if(button.trial?.action=="generator")TrialSwitch.PowerGenerator(world,button);
            Finish(operationId);return new MechanismOperationResult(MechanismOperationOutcome.Changed);
        }
        public MechanismOperationResult Complete(MovingPlatformState platform,MovingPlatformDefinition type,double elapsed,long expectedSegmentSequence)
        {
            if(platform==null || !world.movingPlatforms.Contains(platform)) return Rejected("Платформа не является текущей записью мира.");
            ValidatePlatform(platform,type);ValidateElapsed(elapsed);
            if(platform.removed) return Rejected("Платформа больше недоступна.");
            var segment=platform.segment;
            if(segment==null) return new MechanismOperationResult(MechanismOperationOutcome.Unchanged);
            if(segment.sequence!=expectedSegmentSequence) return Rejected("Переход платформы изменился: завершение устарело.");
            if(platform.repeating || elapsed<segment.EndElapsedSeconds) return new MechanismOperationResult(MechanismOperationOutcome.Unchanged);
            CanIncrement(world.revision,"world="+world.worldId);CanIncrement(platform.revision,"platform="+platform.id);
            string archiveKey="remains:mechanism:retired-segment:"+segment.sequence;
            JToken archive=null;
            if(segment.extensions?.Count>0)
            {
                if(platform.extensions?.ContainsKey(archiveKey)==true) throw new InvalidOperationException($"Архив перехода уже занят; неизвестные данные не заменены: platform={platform.id}, key={archiveKey}.");
                // Archive only unknown payload. Known transition fields are deliberately
                // retired, and must not become untyped numbers in an extension record.
                var preserved=StateJson.Copy(segment);
                var payload=new JObject();
                foreach(var field in preserved.extensions) payload.Add(field.Key,field.Value?.DeepClone()??JValue.CreateNull());
                archive=payload;
            }
            if(archive!=null)
            {
                platform.extensions??=new System.Collections.Generic.Dictionary<string,JToken>(StringComparer.Ordinal);
                platform.extensions.Add(archiveKey,archive);
            }
            platform.endpoint=segment.toEndpoint;platform.segment=null;platform.revision++;world.revision++;
            if(segment.returnHome)
                platform.segment=new MovingPlatformSegment {fromEndpoint=1,toEndpoint=0,sequence=platform.revision,
                    startElapsedSeconds=segment.EndElapsedSeconds,durationSeconds=segment.durationSeconds};
            return new MechanismOperationResult(MechanismOperationOutcome.Changed);
        }
        private MechanismOperationResult? Transaction(string id)
        {
            if(string.IsNullOrWhiteSpace(id) || !id.StartsWith("mechanism:",StringComparison.Ordinal) || id.Length=="mechanism:".Length)
                return Rejected("Для операции механизма нужен ID mechanism:<уникальный суффикс>.");
            if(world.completedTransactions.Contains(id)) return new MechanismOperationResult(MechanismOperationOutcome.Duplicate,"Операция ранее завершена; повтор не применён.");
            return InventoryTransactions.Contains(world,id)?Rejected("ID операции занят незавершённой общей транзакцией."):null;
        }
        private bool Canonical(MechanismButtonState button,MovingPlatformState platform)=>button!=null && platform!=null &&
            world.mechanismButtons.Contains(button) && world.movingPlatforms.Contains(platform);
        private void Finish(string id) {world.completedTransactions.Add(id);world.revision++;}
        private static MechanismOperationResult Rejected(string reason)=>new(MechanismOperationOutcome.Rejected,reason);
        private static void ValidateElapsed(double elapsed)
        {if(!double.IsFinite(elapsed) || elapsed<0) throw new ArgumentOutOfRangeException(nameof(elapsed),"Время локации должно быть конечным неотрицательным числом.");}
        private static void CanIncrement(long revision,string context)
        {if(revision<0 || revision==long.MaxValue) throw new InvalidOperationException("Некорректный/исчерпанный счётчик механизма: "+context);}
        private static void ValidatePlatform(MovingPlatformState platform,MovingPlatformDefinition type)
        {
            platform.Validate(type);
            if(platform.segment!=null && platform.segment.sequence>platform.revision)
                throw new InvalidOperationException("Последовательность перехода выше revision платформы "+platform.id);
        }
    }
}
