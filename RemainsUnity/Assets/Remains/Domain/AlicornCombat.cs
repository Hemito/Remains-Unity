using System;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable]
    public sealed class AlicornCombat
    {
        public const string Lightning="weapon:alilight:grade:0",Psy="weapon:alipsy:grade:0";
        public const string Blood="weapon:alilight2:grade:0",Blade="weapon:aliblade:grade:0",
            BloodPsy="weapon:alipsy2:grade:0",Ray="weapon:alimray:grade:0";
        public static bool Spell(string id)=>id is Lightning or Psy or Blood or Blade or BloodPsy or Ray;
        public static bool Allows(ActorState actor,string id)=>!actor.player && !actor.down && !ActorPresence.Hidden(actor) &&
            actor.creature?.holdingField!=true && (id switch
            {
                Lightning=>actor.actorType is "alicorn1" or "alicorn2" or "alicorn3",
                Psy=>actor.actorType=="alicorn3",
                Blood or Blade or BloodPsy or Ray=>actor.actorType=="bossalicorn",
                _=>false
            });

        public int ticks,waypoint,attack,phase,shieldDelay,cooldown,charge,ability;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int emitted;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int cloak;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int flashes;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public AlicornPhase passage;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int grabs;
        [Newtonsoft.Json.JsonIgnore] public bool Grabbing=>attack==3 && phase==2;
        [Newtonsoft.Json.JsonIgnore] public bool Vanished=>phase>0 && attack==4;
        public double remainder;
        public float shield,hover;
        // UnitAlicorn and UnitBossAlicorn integrate drift in pixels per 30 Hz tick.
        public void Hover(ActorState actor,RoomLayout room,float elapsed,bool boss)
        {
            float frames=elapsed*30;
            hover=Mathf.Repeat(hover+frames*(boss?.0726f:.212f),2*Mathf.PI);
            float drag=boss?.9f:.85f;
            float retained=Mathf.Pow(drag,frames);
            var drift=new Vector2(Mathf.Sin(hover),-Mathf.Cos(hover))*1.2f;
            var velocity=actor.Velocity*retained+drift*((1-retained)/(1-drag));
            int facing=actor.facing;
            FlyerMotion.Step(actor,room,velocity,float.MaxValue,elapsed);
            actor.facing=facing;
        }
        public bool ready,special;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool reacted;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public string blastContact;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int alertTicks;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public float arrival;

        internal bool Arriving(float elapsed)
        {
            if(arrival<=0)return false;
            arrival=Mathf.Max(0,arrival-elapsed);
            return true;
        }

        // UnitAlicorn.aiState 2 is suspicion without a confirmed target. Quiet and combat ticks do not count.
        internal void Search(ActorState actor,System.Random random)
        {
            if(alertTicks<0 || actor.level!="mtn" || !string.IsNullOrEmpty(actor.target) || actor.attackBusy ||
                actor.perception is not {} memory || (!memory.hasKnownPosition && memory.exposureSeconds<=0))return;
            if(alertTicks==0)alertTicks=1500+(int)Math.Floor(random.NextDouble()*600+.5);
            if(--alertTicks==0)alertTicks=-1;
        }

        internal void HideWhileIdle(System.Random random)
        {
            cloak=300;
            ability=AbilityDelay("alicorn1",random);
        }
        static int AbilityDelay(string type,System.Random random)=>
            -(int)Math.Ceiling((type=="alicorn2"?250:500)*(.8+random.NextDouble()*.4));

        internal void Initialize(ActorState actor,System.Random random)
        {
            bool boss=actor.actorType=="bossalicorn";
            if(!ready)
            {
                ready=true;
                ticks=boss?80:0;
                shieldDelay=actor.actorType=="alicorn3"?45:90;
                if(!boss)special=random.NextDouble()<(actor.actorType=="alicorn3"?.4:actor.actorType=="alicorn2"?.5:.7);
            }
        }
        static readonly Vector2[] Points={new(24,5),new(8,7),new(40,7),new(7,11),new(42,11),new(11,15),new(38,15)};
        public static Vector2 Destination(Vector2 origin,int index)
        {
            var point=Points[index];
            return origin+new Vector2((point.x+.5f)*.8f,(24-point.y)*.8f);
        }

        // All timing, including preparation, uses the 30 Hz clock of UnitAlicorn.
        public string Step(ActorState actor,RoomLayout room,bool engaged,float elapsed,System.Random random,out bool moved,ActorState target=null)
        {
            moved=false;
            bool boss=actor.actorType=="bossalicorn";
            Initialize(actor,random);
            remainder+=elapsed*30;
            string shot=null;
            while(remainder>=1)
            {
                remainder--;
                if(cooldown>0)cooldown--;
                if(boss)
                {
                    if(!engaged)continue;
                    if(ticks>0)ticks--;
                    else
                    {
                        switch(phase)
                        {
                            case 0:case 3:
                                if(room.alicornArena==null)throw new InvalidOperationException("Нет арены Супер-Аликорна "+actor.id);
                                int next=random.Next(Points.Length);
                                waypoint=next==waypoint?(next+1)%Points.Length:next;
                                actor.Position=Destination(room.alicornArena.Value,waypoint);
                                actor.Velocity=Vector2.zero;
                                moved=true;
                                attack=random.Next(5);
                                phase=1;ticks=30;
                                break;
                            case 1:
                                phase=2;ticks=attack switch {3=>45,4=>20,_=>30};
                                if(Grabbing)grabs++;
                                break;
                            case 2:
                                phase=3;ticks=attack switch {3=>30,4=>120,_=>random.Next(50,150)};
                                break;
                        }
                    }
                    if(phase==3 && attack==4 && ticks%30==1)emitted++;
                    if(phase==3 && attack<=2 && cooldown==0)
                    {
                        shot=attack==0?Blood:attack==1?Blade:BloodPsy;
                        cooldown=Mathf.RoundToInt(WeaponCatalog.Get(shot).cooldown*30);
                    }
                    continue;
                }

                bool green=actor.actorType=="alicorn3";
                if(cloak>0)cloak--;
                if(engaged || green && special || shieldDelay>150)shieldDelay--;
                if(shield<=0 && shieldDelay<=0)
                {
                    shield=(green?500:300)*(1+(actor.factoryEnemy?.enemyLevel??0)*.1f);
                    shieldDelay=1000;
                }
                ticks++;
                if(charge>0 && --charge==0 && engaged)
                {
                    shot=Lightning;
                    cooldown=Mathf.RoundToInt(WeaponCatalog.Get(shot).cooldown*30);
                }
                if(!engaged)
                {
                    Search(actor,random);
                    if(ability<0 && (passage?.crossing==true || actor.perception?.hasKnownPosition==true))ability++;
                    continue;
                }
                if(++ability>90)
                {
                    switch(actor.actorType)
                    {
                        case "alicorn1":cloak=300;break;
                        case "alicorn2":moved|=AlicornBlink.TryMove(actor,target,room,random);break;
                        case "alicorn3":shot=Psy;break;
                    }
                    ability=AbilityDelay(actor.actorType,random);
                }
                if(shieldDelay<900 && charge==0 && cooldown<=0 && ticks%5==1 && random.NextDouble()<.25)
                    charge=12;
            }
            return shot;
        }
    }
}
