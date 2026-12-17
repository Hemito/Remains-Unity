namespace Remains.Domain
{
    // One press is bound to the same player, life, terminal and shared attempt.
    public sealed class TerminalHold
    {
        private string player,level,id,world,branch;
        private int generation,life,attempt;
        private double elapsed,duration;
        public double Progress=>id==null?0:elapsed/duration;
        public double ProgressFor(string target)=>target==id?Progress:0;
        public void Cancel()=>id=null;

        public bool Step(WorldState state,ActorState actor,FactoryPanel panel,int revision,
            bool pressed,bool held,bool paused,double delta,out double seconds)
        {
            seconds=0;
            if(state==null || !held || actor==null || actor.down || actor.health<=0 || panel?.RequiresHold!=true || actor.level!=panel.level)
            {Cancel();return false;}
            if(pressed && !paused)
            {
                world=state.worldId;branch=state.branchId;player=actor.id;generation=actor.generation;life=actor.lifecycleSequence;
                id=panel.id;level=actor.level;attempt=revision;
                elapsed=0;duration=panel.HoldSeconds(actor);
                return false;
            }
            if(id==null || world!=state.worldId || branch!=state.branchId || player!=actor.id || generation!=actor.generation ||
                life!=actor.lifecycleSequence || id!=panel.id || level!=actor.level || revision!=attempt)
            {Cancel();return false;}
            if(paused || !double.IsFinite(delta) || delta<=0)return false;
            duration=panel.HoldSeconds(actor);
            elapsed+=delta;
            if(elapsed+1e-8<duration)return false;
            seconds=duration;
            Cancel();
            return true;
        }
    }
}
