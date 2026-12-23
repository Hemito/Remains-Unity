using System;
using System.Collections.Generic;
using Remains.Serialization;

namespace Remains.Domain
{
    [Serializable]
    public sealed class TrialNest : ExtensibleState
    {
        public string id,type;
        public float x,y;
        public int floor,serial;
        public double nextSpawnAt;
        public bool burst;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool destroyed;

        // Trials have their own remaining-target list. Campaign basements can have
        // live ant nests even though their level ID is not a main region.
        internal static bool IsWorldNest(string type,string level)=>type switch
        {
            "ebloat"=>WorldFactories.IsMainLevel(level),
            "eant"=>WorldFactories.IsMainLevel(level) ||
                level==WorldFactories.ParentLevel(level)+":back:1" && WorldFactories.IsCampaignMap(WorldFactories.ParentLevel(level)),
            _=>false
        };

        public static void RecordFactoryDefeat(WorldState world,ActorState actor)
        {
            if(world.factoryNests==null || !world.factoryNests.TryGetValue(actor.level,out var nests))return;
            if(nests.TryGetValue(actor.id,out var parent))parent.destroyed=true;
            else foreach(var nest in nests.Values)
                if(nest.children.Remove(actor.id))break;
        }
        public List<string> children=new();

        public bool Advance(bool destroyed,double now,Func<TrialNest,bool> seesPlayer,Func<TrialNest,int,string> spawn)
        {
            if(burst)return false;
            if(destroyed)
            {
                for(int n=0;n<5;n++)spawn(this,++serial);
                burst=true;
                children.Clear();
                return true;
            }
            if(children.Count>=5 || now<nextSpawnAt || !seesPlayer(this))return false;
            children.Add(spawn(this,++serial));
            nextSpawnAt=now+100d/30;
            return true;
        }
    }
}
