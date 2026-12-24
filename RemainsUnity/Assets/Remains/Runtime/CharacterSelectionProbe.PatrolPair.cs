using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool PatrolPairProbe=>AutoHandoff && !string.IsNullOrEmpty(runtime.Options.SaveDirectory) &&
            File.Exists(runtime.Options.Report+".patrol-pair");
        const string PatrolId="hub:probe-patrol";

        // Campaign probes suspend NPC simulation between commands. Run the normal game
        // loop with neutral player input for both observations, including after handoff.
        IEnumerator WithPatrolSimulation(IEnumerator observation)
        {
            var saved=runtime.CommandSource;
            runtime.CommandSource=()=>default;
            try{yield return observation;}
            finally{runtime.CommandSource=saved;}
        }

        IEnumerator PatrolTogether(bool host)
        {
            deadline=Time.unscaledTime+60;
            evidence.stage="patrol-placement";
            var session=runtime.Session;
            var guestPoint=new Vector2(15.95f,10.4f);
            PlacePairPlayer(host?new Vector2(12.5f,10.4f):guestPoint);
            if(host)
            {
                yield return Until(()=>session.World.actors.Any(a=>a.player && a.character=="pony-guest" &&
                    Vector2.Distance(a.Position,guestPoint)<.2f));
                var marker=new TrainingPlacement {id="probe-patrol",type="alicorn2",x=8.4f,y=10.4f,facing=1};
                var guard=CreatureCatalog.Load().Require(marker.type).spawn.Create(marker,"hub");
                guard.owner=session.LocalOwner;
                // Start partway through a walk so the first decision is independent of the random seed.
                (guard.creature??=new NpcCreatureState()).patrol=new AlicornPatrol {walking=true,remaining=85};
                session.ServerWorld.actors.Add(guard);
                WorldChanges.Mark(session.ServerWorld,guard);
                session.CommitWorld();
            }
            evidence.stage="patrol-motion";
            int samples=0,previous=86;
            float lastX=8.4f;
            void Observe(ActorState actor)
            {
                if(actor?.id!=PatrolId || actor.pose!="walk" || actor.target!=null ||
                    actor.creature?.patrol is not {walking:true} state || !state.ValidFor(actor) ||
                    (actor.owner==session.LocalOwner)!=host || Mathf.Abs(lastX-actor.x)<.03f || previous==state.remaining)return;
                lastX=actor.x;
                previous=state.remaining;
                samples++;
                if(samples<=3)Debug.Log($"PatrolSample {actor.motionSequence} x={actor.x:F3} remaining={previous}");
            }
            if(!host)session.PoseReceived+=Observe;
            try
            {
                yield return Until(()=>
                {
                    if(host)Observe(session.ServerWorld.Find(PatrolId));
                    return samples>=3;
                });
                var received=Path.Combine(Path.GetDirectoryName(runtime.Options.Report),"patrol-received");
                if(host)
                {
                    yield return Until(()=>File.Exists(received));
                    session.CommitWorld();
                }
                else File.WriteAllText(received,PatrolId);
                Debug.Log($"PatrolMotion PASS {PatrolId} x={lastX} remaining={previous}");
            }
            finally{if(!host)session.PoseReceived-=Observe;}
        }

        IEnumerator PatrolAfterTransfer()
        {
            deadline=Time.unscaledTime+60;
            evidence.stage="patrol-restore";
            var session=runtime.Session;
            var saved=session.Lobby.Startup.Selected.CreateLiveWorld().Find(PatrolId);
            Require(saved?.creature?.patrol?.ValidFor(saved)==true,"В копии не осталось решения патруля.");
            var clock=saved.creature.patrol;
            Require(clock.walking && clock.remaining<85,"В копии нет наблюдавшегося шага патруля.");
            ActorState Current()=>session.ServerWorld.Find(PatrolId);
            yield return Until(()=>Current() is {} guard && guard.owner==session.LocalOwner &&
                guard.creature?.patrol is {} p && p.ValidFor(guard) && p.remaining!=clock.remaining);
            var active=Current();
            Require(active.target==null && active.y>10 && active.x>6.4f && active.x<10.4f,
                "После передачи аликорн покинул площадку или обнаружил игрока за стеной.");
            Debug.Log($"PatrolRestore PASS {PatrolId} saved={clock.remaining} now={active.creature.patrol.remaining} x={active.x}");
        }
    }
}
