using System;
using System.Collections.Generic;

namespace Remains.Domain
{
    // Commands from Interact.moveTo use the same level clock as the live collision surface.
    [Serializable]
    public sealed class PlatformCommand
    {
        public string action;
        public string[] targets;

        public void Validate(string id)
        {
            if(action is not ("move" or "stop" or "pop" or "move2") || targets==null || targets.Length==0)
                throw new InvalidOperationException($"Некорректная команда платформы {id}, {action}.");
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(string target in targets)
                if(string.IsNullOrEmpty(target) || !ids.Add(target))throw new InvalidOperationException($"Повтор или пустая цель {id}, {target}.");
        }

        public void RequireTarget(MechanismButtonState control,MovingPlatformState p)
        {
            if(p==null || p.level!=control.level || p.roomId!=control.roomId || p.travelSeconds<=0 || p.repeating!=(action!="move2"))
                throw new InvalidOperationException($"Недоступная платформа {p?.id} для {control.id}, команда {action}.");
        }

        public void Execute(WorldState world,MechanismButtonState control,double now)
        {
            foreach(string id in targets)
            {
                var p=world.movingPlatforms.Find(item=>item.id==id);
                RequireTarget(control,p);
                if(p.removed)continue;
                var segment=p.segment;
                if(action=="move2")
                {
                    if(segment!=null)
                    {
                        if(segment.toEndpoint==1 && !segment.returnHome)
                        {
                            segment.returnHome=true;
                            p.revision++;WorldChanges.Mark(world,p);
                        }
                        continue;
                    }
                    if(p.endpoint==0)continue;
                }
                else if(segment!=null)
                {
                    bool running=!segment.pausedAt.HasValue;
                    bool requested=action=="pop"?!running:action=="move";
                    if(requested==running)continue;
                    if(running)segment.pausedAt=now;
                    else
                    {
                        segment.startElapsedSeconds+=now-segment.pausedAt.Value;
                        segment.pausedAt=null;
                    }
                    p.revision++;WorldChanges.Mark(world,p);
                    continue;
                }
                else if(action=="stop")continue;
                p.segment=new MovingPlatformSegment {fromEndpoint=p.endpoint,toEndpoint=1-p.endpoint,
                    durationSeconds=p.travelSeconds,startElapsedSeconds=now,sequence=++p.revision};
                WorldChanges.Mark(world,p);
            }
        }
    }
}
