using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;

namespace Remains.Editor
{
    internal static class HeldFireChecks
    {
        sealed class Roll : System.Random
        {
            public double value;
            public override double NextDouble()=>value;
        }
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Стрельба в захвате: "+detail);
        }

        public static void Run(CreatureCatalog catalog,ActorState caster,RoomLayout room)
        {
            WeaponRigs.Load();
            var root=new GameObject("HeldFireCheck");
            root.SetActive(false);
            try
            {
                var world=new WorldState {worldId="held-fire"};
                var player=new ActorState {id="visitor",actorType="pony",player=true,connected=true,health=100,
                    level=room.id,owner="guest",x=-1};
                caster.creature=new NpcCreatureState {mode="pull"};
                world.actors.Add(player);world.actors.Add(caster);
                var session=root.AddComponent<CoopSession>();
                session.ConfigureRules(WeaponCatalog.Rules);
                var type=typeof(CoopSession);
                type.GetProperty(nameof(session.World)).SetValue(session,world);
                type.GetProperty(nameof(session.LocalActorId)).SetValue(session,player.id);
                type.GetProperty(nameof(session.LocalOwner)).SetValue(session,player.owner);
                using var geometry=new SimulationGeometry(_=>room);
                geometry.Reconcile(world);
                var npcs=new NpcController(session,geometry,new CombatController(session,geometry));
                const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                ((Action)type.GetField(nameof(session.ClientReady),flags).GetValue(session))();
                ActorState Spawn(string name)
                {
                    var actor=catalog.Require(name).spawn.Create(new TrainingPlacement
                        {id="victim:"+name,type=name,facing=1,x=-4,y=0},room.id);
                    actor.owner=player.owner;
                    NpcWeaponTestItems.Equip(actor);
                    return actor;
                }
                foreach(var name in new[]{"raider5-p10mm","slaver1-hunt","zebra1-cknife","zebra1-p10s","merc1-revo","ranger1-lmg","encl1-plar"})
                {
                    var actor=Spawn(name);
                    ActorHoldRules.Begin(player,actor,"grip");
                    var settings=ActorTypes.Get(name).raider;
                    float chance=name switch {"raider5-p10mm" or "slaver1-hunt" or "zebra1-cknife"=>0,"zebra1-p10s"=>.7f,_=>1};
                    Check(settings.heldShotChance==chance && RaiderLegs.HeldAimHalfAngle(actor)==
                        (chance==0?0:chance==1?8:12.5f),"профиль "+name);
                    if(chance==0)
                    {
                        world.actors.Add(actor);
                        for(int i=0;i<60;i++)npcs.Step(1f/30);
                        Check(!actor.attackBusy && actor.attackId==null && actor.x==-4,"атака или сдвиг "+name);
                        world.actors.Remove(actor);
                    }
                    ActorHoldRules.Release(actor);
                    Check(RaiderLegs.HeldAimHalfAngle(actor)==0,"разброс после отпускания "+name);
                }
                var roll=new Roll {value=.71};
                var mind=new RaiderMind {burst=5};
                var zebra=ActorTypes.Get("zebra1-p10s").raider;
                Check(!RaiderLegs.RangedAttempt(mind,zebra,roll,true) && mind.burst==5,"очередь потеряла такт");
                roll.value=.69;
                Check(RaiderLegs.RangedAttempt(mind,zebra,roll,true) && mind.burst==4,"нет такта очереди");
                roll.value=0;
                foreach(int hz in new[]{30,60,144})
                {
                    var body=Spawn("zebra1-p127mm");
                    ActorHoldRules.Begin(player,body,"single");
                    var ai=new NpcRaiderController(MovementSettings.Load(),roll);
                    int frame=0;
                    while(++frame<=hz*2 && !ai.HeldShot(body,ActorTypes.Get(body.actorType),room,1f/hz,true)){}
                    Check(Mathf.Abs(frame/(float)hz-46f/30)<.025f,"задержка одиночного "+hz+" Гц, кадр "+frame);
                }

                foreach(bool ghoul in new[]{true,false})
                {
                    var gunner=Spawn("ranger1-lmg");
                    var holder=ghoul?caster:player;
                    world.actors.Add(gunner);
                    if(ghoul)
                    {
                        caster.target=caster.creature.pullVictim=gunner.id;
                        Check(ZombiePull.Acquire(world,caster,room),"нет захвата гулем");
                    }
                    else ActorHoldRules.Begin(player,gunner,"player");
                    var ammo=NpcWeaponActions.ValidateEquipped(gunner).weaponState;
                    int rounds=ammo.rounds;
                    gunner.stunRemaining=.2f;
                    npcs.Step(1f/30);
                    Check(!gunner.attackBusy,"стрельба в оглушении");
                    gunner.stunRemaining=0;
                    gunner.Position=new Vector2(6,0);
                    npcs.Step(1f/30);
                    Check(!gunner.attackBusy,"стрельба сквозь стену");
                    gunner.Position=new Vector2(-4,0);
                    npcs.Step(1f/30);
                    Check(gunner.attackBusy && gunner.attackTarget==holder.id && gunner.x==-4 && gunner.y==0 &&
                        gunner.npcWeaponAction.kind==NpcWeaponActions.Shot && ammo.rounds==rounds,"подготовка "+holder.id);
                    // End at the transport boundary. No Mirror server is connected in this fixture.
                    gunner.attackRemaining=0;
                    var shot=NpcAttackRules.Complete(gunner,holder,room,session.Rules.NpcWeaponTiming,
                        hit=>session.PrepareVolley(hit) is {} volley && NpcLineOfFire.SafeVolley(world.actors,volley,room,world.friendlyFire));
                    Check(shot!=null && (shot.endX-shot.originX)*(holder.x-gunner.x)>0 &&
                        ammo.rounds==rounds-WeaponCatalog.Get(gunner.weapon).ammoPerShot &&
                        NpcAttackRules.Complete(gunner,holder,room)==null,"расход патрона "+holder.id);
                    world.actors.Remove(gunner);
                }
                Debug.Log("HeldFire PASS: 7 профилей, очередь, 30/60/144 Гц, цель, стена, расход боезапаса.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
