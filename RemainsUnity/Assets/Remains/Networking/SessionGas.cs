using System.Linq;
using Mirror;
using Remains.Domain;

namespace Remains.Networking
{
    public sealed partial class SessionProjectiles
    {
        public void StartCloud(AttackEvent blast)
        {
            (session.ServerWorld.gasClouds??=new()).Add(new GasPulse {impact=blast,started=session.LevelTime.ReadServer(blast.level)});
            StepClouds();
        }

        public void StepClouds()
        {
            var world=session.ServerWorld;
            var clouds=world?.gasClouds;
            if(clouds==null)return;
            for(int i=clouds.Count-1;i>=0;i--)
            {
                var cloud=clouds[i];
                double time=session.LevelTime.ReadServer(cloud.impact.level);
                if(!cloud.Due(time) || session.Pause.IsServerPaused(cloud.impact.level) ||
                    !LevelActivity.HasConnectedPlayer(world,cloud.impact.level))continue;
                while(cloud.Take(time) is {} attack)
                {
                    if(!GasPulse.Cloud(attack))
                    {
                        session.DeathBlasts.Detonate(attack,projectile:true);
                        continue;
                    }
                    var room=session.CurrentServerBlastRoom(attack.level);
                    var hits=world.actors.Where(a=>!a.player && GasPulse.Touches(a,attack,room)).Select(a=>a.id);
                    ExplosionRules.Record(world,attack,hits,true);
                    if(attack.weapon==GasPulse.Acid)
                    {
                        // Only the initial acid burst hits doors, switches and units above ground.
                        StructuralBlast.Apply(world,room,attack,null,false);
                    }
                    session.CommitWorldAtFrameEnd();
                    NetworkServer.SendToAll(AttackMessage.From(attack));
                }
                if(cloud.next==cloud.Count)clouds.RemoveAt(i);
            }
            if(clouds.Count==0)world.gasClouds=null;
        }
    }
}
