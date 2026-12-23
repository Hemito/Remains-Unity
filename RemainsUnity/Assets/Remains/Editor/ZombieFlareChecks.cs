using System;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ZombieFlareChecks
    {
        public static void Run(CreatureCatalog catalog)
        {
            ActorState Body(string type,float x,string owner)
            {
                var actor=catalog.Require(type).spawn.Create(new TrainingPlacement {id=type,type=type,facing=1,x=x,y=0},"room");
                actor.owner=owner;actor.health=10;
                return actor;
            }
            var source=Body("zombie4",0,"one");
            source.creature=new NpcCreatureState {mode=ZombieBrain.FlareMode};
            source.factoryEnemy=new FactoryEnemyScaleState {enemyLevel=5,maxHealth=500};
            if(!ZombieFlare.Started(source,false,out float radius,out float amount) ||
                !Mathf.Approximately(radius,24) || !Mathf.Approximately(amount,54) ||
                ZombieFlare.Started(StateJson.Copy(source),ZombieFlare.Active(source),out _,out _))
                throw new InvalidOperationException("Повтор вспышки при загрузке, неверный радиус или уровень.");
            var room=new Rect(-6,-3,40,9);
            var aura=ActorTypes.Get(source.actorType).radiationAura;
            var centre=source.Position+Vector2.up*(Anatomy.Movement(source).height*.5f);
            if(aura.Strength(false,5)!=1 || aura.Strength(true)!=10.5f ||
                !Mathf.Approximately(aura.At(source,room,centre+Vector2.right*12),6.5f) ||
                aura.At(source,new Rect(1,-3,40,9),centre+Vector2.right*2)!=0)
                throw new InvalidOperationException("Радиация вспышки гуля, уровень, дистанция или соседняя комната.");
            bool Hit(ActorState actor,string owner="one")=>ZombieFlare.Heal(actor,owner,source.level,room,source.Position,radius,amount,catalog);
            var ally=Body("zombie0",12,"two");
            var fallen=Body("zombie1",1,"one");fallen.down=true;
            var player=Body("zombie2",1,"one");player.player=true;
            var other=Body("zombie3",1,"one");other.level="other";
            if(!Hit(source) || source.health!=64 || Hit(ally) || !Hit(ally,"two") || ally.health!=37 ||
                Hit(fallen) || Hit(player) || Hit(other) || Hit(Body("zombie7",-7,"one")) ||
                Hit(Body("zombie8",24,"one")) || Hit(Body("zombie9",28,"one")))
                throw new InvalidOperationException("Вспышка гуля, проверка дистанции, границ комнаты и двух владельцев.");
            float max=catalog.Require("zombie0").spawn.InitialHealth;
            ally.health=max-1;
            if(!Hit(ally,"two") || ally.health!=max || Hit(ally,"two"))
                throw new InvalidOperationException("Вспышка гуля нарушила предел здоровья.");
            Debug.Log("ZombieFlare PASS, пятый уровень, 54 и 27 здоровья, два владельца, границы и загрузка.");
        }
    }
}
