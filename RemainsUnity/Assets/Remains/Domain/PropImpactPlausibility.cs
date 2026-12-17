using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // Admission only: never clamps simulation. Limits derive from the level's free-fall height
    // and the largest displacement between a held body and its allowed TK cursor.
    public sealed class PropImpactPlausibility
    {
        public const float PoseWindow=.25f;
        public const int MaximumHistorySources=1024,MaximumHistoryPoses=128;
        private readonly struct CanonicalPose
        {
            public readonly Vector2 position,velocity;
            public readonly uint sequence;
            public readonly double at;
            public CanonicalPose(PropState prop,double at)
            {position=prop.Position;velocity=new Vector2(prop.vx,prop.vy);sequence=prop.sequence;this.at=at;}
        }
        private sealed class PoseHistory
        {
            public string owner,level;
            public int generation;
            public readonly Queue<CanonicalPose> poses=new();
            public CanonicalPose last;
            public LinkedListNode<(string id,PoseHistory history)> node;
        }
        private readonly Dictionary<string,PoseHistory> histories=new(StringComparer.Ordinal);
        private readonly LinkedList<(string id,PoseHistory history)> historyOrder=new();
        private string historyWorld;
        private readonly float followSpeed,maximumThrowImpulse;
        private readonly Func<string,RoomLayout> readRoom;
        private readonly Dictionary<string,(Rect bounds,float speed)> levels=new(StringComparer.Ordinal);
        public PropImpactPlausibility(float range,float releaseRange,Func<string,RoomLayout> readRoom,
            float maximumResponseScale=1f,float maximumThrowImpulse=0f)
        {
            if(!float.IsFinite(range) || range<=0 || !float.IsFinite(releaseRange) || releaseRange<range ||
                !float.IsFinite(maximumResponseScale) || maximumResponseScale<1f ||
                !float.IsFinite(maximumThrowImpulse) || maximumThrowImpulse<0f)
                throw new ArgumentException("Некорректные пределы телекинеза для проверки Box.");
            followSpeed=TelekinesisFollow.ResponseRate*maximumResponseScale*(range+releaseRange);
            this.maximumThrowImpulse=maximumThrowImpulse;
            this.readRoom=readRoom??throw new ArgumentNullException(nameof(readRoom));
        }
        public void Prepare(string level,RoomLayout room)
        {
            if(room==null || !float.IsFinite(room.left) || !float.IsFinite(room.right) || !float.IsFinite(room.bottom) ||
                !float.IsFinite(room.top) || room.right<=room.left || room.top<=room.bottom)
                throw new InvalidOperationException("Нет корректных границ уровня для проверки Box: "+level);
            levels[level]=(Rect.MinMaxRect(room.left,room.bottom,room.right,room.top),
                followSpeed+maximumThrowImpulse+Mathf.Sqrt(2*WorldPhysics.Gravity*(room.top-room.bottom)));
        }
        private (Rect bounds,float speed) Level(string level)
        {if(!levels.TryGetValue(level,out var limits)){Prepare(level,readRoom(level));limits=levels[level];}return limits;}
        public void ResetWorld(string world)
        {
            if(historyWorld==world) return;
            histories.Clear();historyOrder.Clear();levels.Clear();historyWorld=world;
        }
        // Only accepted canonical poses/host impulses enter here. A source sample never teaches
        // its own admission rule a new velocity. Values are copied before the live body can brake.
        public void ObserveCanonical(string world,PropState prop,double now)
        {
            if(string.IsNullOrEmpty(world) || prop==null || !double.IsFinite(now) || now<0)
                throw new ArgumentException("Некорректная эпоха/поза для истории Box.");
            ResetWorld(world);
            if(histories.TryGetValue(prop.id,out var history) &&
                (history.owner!=prop.owner || history.level!=prop.level || history.generation!=prop.generation))
            {histories.Remove(prop.id);historyOrder.Remove(history.node);history=null;}
            var acceptedVelocity=new Vector2(prop.vx,prop.vy);
            if(history==null && !PropImpactRules.Dangerous(acceptedVelocity)) return;
            var limits=Level(prop.level);
            if(!float.IsFinite(prop.Position.sqrMagnitude) || !float.IsFinite(acceptedVelocity.sqrMagnitude) || acceptedVelocity.magnitude>limits.speed) return;
            if(history==null)
            {
                while(histories.Count>=MaximumHistorySources && historyOrder.Count>0)
                {
                    var oldest=historyOrder.First.Value;historyOrder.RemoveFirst();histories.Remove(oldest.id);
                    if(now-oldest.history.last.at<=PoseWindow)
                        Debug.LogWarning($"Переполнена история опасных Box: world={world}, prop={oldest.id}, limit={MaximumHistorySources}. Ранний образец потребует текущего канонического подтверждения.");
                }
                history=new PoseHistory {owner=prop.owner,level=prop.level,generation=prop.generation};
                histories.Add(prop.id,history);history.node=historyOrder.AddLast((prop.id,history));
            }
            else {historyOrder.Remove(history.node);historyOrder.AddLast(history.node);}
            while(history.poses.Count>0 && now-history.poses.Peek().at>PoseWindow) history.poses.Dequeue();
            if(history.poses.Count>0 && history.last.position==prop.Position && history.last.velocity==acceptedVelocity && history.last.sequence==prop.sequence) return;
            if(history.poses.Count==MaximumHistoryPoses)
            {
                history.poses.Dequeue();
                Debug.LogWarning($"Переполнена частота истории Box: prop={prop.id}, generation={prop.generation}, limit={MaximumHistoryPoses} за {PoseWindow} с.");
            }
            history.last=new CanonicalPose(prop,now);history.poses.Enqueue(history.last);
        }
        public bool Sample(PropState prop,PropImpactSample sample,out string reason)
            =>Sample(prop,sample,double.NaN,out reason);
        public bool Sample(PropState prop,PropImpactSample sample,double now,out string reason)
        {
            reason="Нет исходного тела/образца.";if(prop==null || sample==null)return false;
            var limits=Level(prop.level);var velocity=new Vector2(sample.vx,sample.vy);
            if(!float.IsFinite(velocity.sqrMagnitude) || velocity.magnitude>limits.speed)
            {reason=$"Скорость образца {velocity} превышает физический предел {limits.speed:F2} м/с.";return false;}
            var position=new Vector2(sample.x,sample.y);float hull=Mathf.Max(prop.width,prop.height);
            var bounds=limits.bounds;bounds.xMin-=hull;bounds.xMax+=hull;bounds.yMin-=hull;bounds.yMax+=hull;
            if(!float.IsFinite(position.sqrMagnitude) || !bounds.Contains(position))
            {reason="Позиция образца вне границ исходного уровня.";return false;}
            var canonical=new Vector2(prop.vx,prop.vy);
            if(!float.IsFinite(canonical.sqrMagnitude) || canonical.magnitude>limits.speed)
            {reason="Некорректная скорость последней принятой позы Box.";return false;}
            float distance=0;
            if(sample.path is { } path)
            {
                var corner=path.Corner(position.x);
                distance=Vector2.Distance(path.Start,corner)+Mathf.Abs(corner.y-position.y);
                float travelLimit=limits.speed*path.seconds;
                if(!path.Valid || !bounds.Contains(path.Start) || !bounds.Contains(corner) ||
                    (position-path.Start).sqrMagnitude>travelLimit*travelLimit ||
                    !float.IsFinite(distance) || distance>2*travelLimit)
                {reason="Путь образца не соответствует физическому шагу Box.";return false;}
            }
            bool Matches(Vector2 acceptedPosition,Vector2 acceptedVelocity)
            {
                if(velocity.magnitude>acceptedVelocity.magnitude+WorldPhysics.Gravity*PoseWindow+.5f) return false;
                float travel=PoseWindow*Mathf.Max(velocity.magnitude,acceptedVelocity.magnitude)+hull;
                return Vector2.Distance(position,acceptedPosition)<=travel &&
                    (sample.path==null || Vector2.Distance(sample.path.Start,acceptedPosition)<=travel+distance);
            }
            if(Matches(prop.Position,canonical)) {reason=null;return true;}
            if(double.IsFinite(now) && sample.world==historyWorld && sample.owner==prop.owner && sample.level==prop.level && sample.generation==prop.generation &&
                histories.TryGetValue(prop.id,out var history) && history.owner==prop.owner && history.level==prop.level && history.generation==prop.generation)
                foreach(var pose in history.poses)
                    if(pose.at<=now && now-pose.at<=PoseWindow && Matches(pose.position,pose.velocity)) {reason=null;return true;}
            reason="Скорость/позиция образца не соответствует текущей или недавней принятой позе Box.";return false;
        }
        public bool Target(ActorState actor,Vector2 reported,float knocked,out Vector2 canonical,out string reason)
        {
            canonical=actor?.Velocity??Vector2.zero;reason="Нет жертвы Box.";if(actor==null)return false;
            float limit=(Level(actor.level).speed-maximumThrowImpulse)*2*(1+knocked);
            if(!float.IsFinite(reported.sqrMagnitude) || !float.IsFinite(canonical.sqrMagnitude) ||
                reported.magnitude>limit || canonical.magnitude>limit)
            {reason="Нечисловая или неправдоподобная скорость жертвы Box.";return false;}
            if(Vector2.Distance(reported,canonical)>WorldPhysics.Gravity*PoseWindow+1)
            {reason="Скорость жертвы не соответствует её последнему принятому состоянию.";return false;}
            reason=null;return true;
        }
    }
}
