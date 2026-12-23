namespace Remains.Domain
{
    // Serial survives ownership transfers. Loading a snapshot must never replay its last impact.
    public static class ZombieQuake
    {
        // Original hearing distance is defined for a noise of 1000 px. Each subsequent pulse uses 500 px.
        public static float Volume(bool start)=>start?1f:.5f;

        // UnitZombie.control enables vDestroy in states 2, 3 and 7 only.
        // At other times a heavy landing still uses the mass rule of Unit.destroyWall.
        internal static float Force(ActorState actor,float verticalSpeed)
        {
            if(actor.actorType!="zombie5" || actor.creature?.mode is ZombieBrain.BuriedMode or ZombieBrain.EmergingMode)return 0;
            return actor.creature?.mode is ZombieBrain.Search or ZombieBrain.Hunt or ZombieBrain.Quake ||
                verticalSpeed< -15f*30/50?50:0;
        }

        // Original horizontal scatter is ±20 px at the feet. Peers use the same offset.
        internal static UnityEngine.Vector2 Center(UnityEngine.Vector2 feet,int serial)
        {
            uint value=unchecked((uint)serial*2654435769u);
            return feet+UnityEngine.Vector2.right*((value>>8)*(0.8f/16777216)-.4f);
        }

        public static void Emit(ActorState actor,float strength,bool start)
        {
            var state=actor.creature??=new NpcCreatureState();
            state.quakeSerial++;
            state.quakeStrength=strength;
            state.quakeStart=start;
        }

        public static bool Started(ActorState actor,int previous)=>
            actor.actorType=="zombie5" && !actor.down && actor.health>0 &&
            actor.creature is {quakeStrength:>0} state && float.IsFinite(state.quakeStrength) && state.quakeSerial>previous;
    }
}
