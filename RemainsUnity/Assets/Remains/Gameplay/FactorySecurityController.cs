using System;
using System.Collections.Generic;
using Mirror;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Gameplay
{
    public sealed class FactorySecurityController
    {
        private readonly AudioClip sound;
        private readonly Dictionary<string,int> played=new();
        private readonly List<FactorySignal> active=new();
        private string worldId;
        private int observed;

        public FactorySecurityController()
        {
            sound=GameAssets.Load<AudioClip>("Content/FactorySiren");
            if(sound==null) throw new InvalidOperationException("Нет звука тревоги Content/FactorySiren.");
        }

        public void Step(CoopSession session,ActorFrameIndex actors,ConnectedPlayers players,NpcController npcs,GameplayAudio audio)
        {
            var world=session.World;
            if(NetworkServer.active && session.ServerWorld!=null)
            {
                var server=session.ServerWorld;
                bool changed=false;
                for(int i=0;i<actors.Frame.Count;i++)
                {
                    var candidate=actors.Frame[i];
                    if(candidate.player || candidate.down || !players.OnLevel(candidate.level) ||
                        !FactorySecurity.Alerted(candidate) || !NpcActivity.Awake(players.Players,candidate)) continue;
                    var layout=FactoryContentSources.Security(server,candidate.level);
                    if(layout==null || layout.Devices.Count==0 || session.Pause.IsServerPaused(candidate.level)) continue;
                    var actor=ReferenceEquals(server,world)?candidate:server.Find(candidate.id);
                    if(actor==null || actor.level!=candidate.level) continue;
                    changed|=layout.Observe(server,actor,ActorTypes.Get(actor.actorType).behavior,session.LevelTime.ReadServer(actor.level));
                }
                if(changed) session.CommitWorld();
            }

            if(worldId!=world.worldId || observed>world.factorySignals.Count)
            {
                worldId=world.worldId;observed=0;played.Clear();active.Clear();
            }
            while(observed<world.factorySignals.Count) active.Add(world.factorySignals[observed++]);
            for(int i=active.Count-1;i>=0;i--)
            {
                var signal=active[i];
                if(!players.OnLevel(signal.level) || !session.LevelTime.HasLocal(signal.level) || session.Pause.IsPaused(signal.level)) continue;
                double time=session.LevelTime.ReadLocal(signal.level);
                if(time<signal.started) continue;
                int pulse=signal.Pulse(time);
                if(pulse<0) {active.RemoveAt(i);played.Remove(signal.id);continue;}
                if(played.TryGetValue(signal.id,out int last) && last>=pulse) continue;
                played[signal.id]=pulse;
                npcs.HearSiren(signal,pulse,actors.Frame);
                audio.PlayContact(sound,signal.level,signal.Position,1f);
            }
        }
    }
}
