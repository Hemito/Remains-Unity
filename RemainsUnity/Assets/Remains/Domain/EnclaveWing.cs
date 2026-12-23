using System;

namespace Remains.Domain
{
    public static class EnclaveWing
    {
        public static int Number(string type)=>type switch {"bossencl1"=>1,"bossencl2"=>2,"bossencl3"=>3,_=>0};
        public static string Gun(string type)=>type switch
        {
            "bossencl1"=>"weapon:lmg:grade:0",
            "bossencl2"=>"weapon:quick:grade:0",
            "bossencl3"=>"weapon:mlau:grade:0",
            _=>throw new ArgumentException("Неизвестный командир Анклава "+type)
        };

        // Ongoing flights outlive their shooters. The hangar binding validates this stable placement ID.
        public const string ArenaStormhammer=EnclaveBattle.Arena+":0,0:bossenclF3";
        public const string Stormhammer="comm:back:1:1,0:FAC6ukTWCCl9IOoY";
        public static bool Rocket(string actor,string weapon)=>actor is Stormhammer or ArenaStormhammer && weapon=="weapon:mlau:grade:0";
        public static float Speed(string actor,string weapon)=>Rocket(actor,weapon)?.8f:1f;
        public static bool Supplies(ActorState actor,string weapon)=>!actor.player && Number(actor.actorType)>0 && Gun(actor.actorType)==weapon;

        public static float Armor(string actorType,string damage)
        {
            if(Number(actorType)==0)return 0;
            var channel=DamageTypes.Channel(damage);
            return channel switch
            {
                DamageArmorChannel.Physical=>actorType=="bossencl1"?20:actorType=="bossencl3"?10:0,
                DamageArmorChannel.Energy=>actorType=="bossencl2"?20:actorType=="bossencl3"?10:0,
                _=>0
            };
        }
    }
}
