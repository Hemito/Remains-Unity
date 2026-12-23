using System;
using Remains.Content;
using Remains.Networking;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ZombieSpitChecks
    {
        public static void Run()
        {
            Test("zombie3",3,150,BloatCombat.Venom);
            Test("zombie6",4,150,BloatCombat.Acid);
            Test("zombie8",8,120,ZombieBrain.Pink);
            Test("zombie7",7,120,ZombieBrain.Necro);
        }

        static void CheckDeath(ActorState actor)
        {
            var body=StateJson.Copy(actor);
            body.down=true;body.health=0;
            ZombieRevival.Fall(body,0,DamageTypes.Bullet,"initial");
            var dead=StateJson.Copy(body);
            ZombieRevival.Finish(dead,1,DamageTypes.Plasma,"final");
            var blast=Networking.SessionDeathBlasts.Blast(body,dead);
            if(!ZombieRevival.Pending(body) || Networking.SessionDeathBlasts.Blast(actor,body)!=null ||
                Networking.SessionDeathBlasts.Blast(dead,dead)!=null || blast?.weapon!=GasPulse.DeathPink ||
                Networking.SessionDeathBlasts.Blast(actor,dead)?.weapon!=GasPulse.DeathPink)
                throw new InvalidOperationException("Облако должно появиться один раз при окончательной гибели.");
            var effect=WeaponCatalog.Get(blast.weapon);
            if(effect.damage!=14 || effect.range!=3 || effect.damageType!=DamageTypes.Pink)
                throw new InvalidOperationException("Параметры облака при гибели.");
            var cloud=new GasPulse {impact=blast};
            int total=0;
            for(int i=0;i<160;i++)
            {
                if(i==63)cloud=StateJson.Copy(cloud);
                if(cloud.Take(i/30d) is not {} attack)continue;
                if(!GasPulse.Cloud(attack) || i!=(total==0?0:total*10-1))
                    throw new InvalidOperationException("Лишний импульс после гибели. Такт "+i);
                total++;
            }
            if(total!=15)throw new InvalidOperationException("Импульсов после гибели "+total);
        }

        static void Test(string id,int power,int anger,string shot)
        {
            void Check(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException("Атака гуля "+id+". "+detail);
            }
            var room=new RoomLayout {id="spit",left=-40,right=40,bottom=-5,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-40,y=-1,width=80,height=1}}};
            RoomSurfaces.Prepare(room);
            var actor=CreatureCatalog.Load().Require(id).spawn.Create(new TrainingPlacement {id="foe",type=id,facing=1,x=0,y=0},room.id);
            actor.Position=Vector2.zero;
            actor.creature=new NpcCreatureState();
            var target=new ActorState {id="visitor",actorType="pony",player=true,connected=true,level=room.id,
                health=100,Position=Vector2.right*9};
            var type=ActorTypes.Get(id);
            var s=type.raider;
            if(power==7)
            {
                const string key=ZombieBrain.Necro;
                var profile=WeaponCatalog.Get(key);
                Check(s.zombieSuper==7 && s.attackReach==8 && s.prepareFrames==10 && s.superFrames==50 &&
                    profile.Pellets==5 && profile.damage==15 && profile.cooldown==2 && profile.projectileSpeed==42 &&
                    profile.damageType=="necrotic" && profile.shotSpreadHalfAngleDegrees==3,"профиль залпа");
                var rolls=new System.Random(104);
                bool Fires(float x,float y,bool visible=true)
                {
                    var brain=new RaiderMind {state=RaiderState.Pursue,timer=500,alert=20};
                    var point=new Vector2(x,y);
                    var seen=new RaiderSenses(visible,point,visible,point);
                    for(int i=0;i<200;i++)
                        if(ZombieBrain.Tick(brain,s,actor,room,seen,false,rolls).spit==key)return true;
                    return false;
                }
                Check(!Fires(8,0) && !Fires(4,1.61f) && !Fires(6,0,false) && Fires(-7,1),"дальность и видимость");
                actor.attackCooldown=profile.cooldown;
                Check(!Fires(5,0) && StateJson.Copy(actor).attackCooldown==2,"перезарядка");
                actor.attackCooldown=0;
                actor.owner="owner";
                target.x=6;
                Check(CreatureSpells.Active(null,actor,key) && !CreatureSpells.Allows(target,key) &&
                    !CreatureSpells.Allows(actor,ZombieBrain.Pink),"доступ к залпу");
                var root=new GameObject("Проверка некротического залпа");
                try
                {
                    var session=root.AddComponent<CoopSession>();
                    session.ConfigureRules(WeaponCatalog.Rules);
                    var world=new WorldState {worldId="necro"};
                    world.actors.Add(actor);
                    typeof(CoopSession).GetProperty("World").SetValue(session,world);
                    typeof(CoopSession).GetProperty("LocalOwner").SetValue(session,actor.owner);
                    var first=CreatureSpells.Shot(actor,target,key,room);
                    Check(first!=null,"нет выстрела");
                    var volley=session.PrepareVolley(first);
                    Check(volley?.Count==5 && first.volley==null,"размер залпа");
                    var ids=new System.Collections.Generic.HashSet<string>();
                    for(int i=0;i<5;i++)
                    {
                        var pellet=StateJson.Copy(volley[i]);
                        Check(ids.Add(pellet.id) && (i==0 || pellet.volley==first.id),"повтор снаряда");
                        RangedShotPreparation.ValidateReceived(pellet,world.worldId);
                        var path=ProjectileLaunch.Create(pellet,profile).Path();
                        bool hit=false;
                        path.Advance(.4f,(start,end)=>{hit=true;return .5f;});
                        Check(hit && path.Finished,"контакт снаряда "+i);
                    }
                }
                finally {UnityEngine.Object.DestroyImmediate(root);}
                Debug.Log("ZombieNecro PASS 5");
                return;
            }
            Check(s.zombieSuper==power && s.angerFrames==anger && s.prepareFrames==18 && s.superFrames==10,"параметры");
            var mind=new RaiderMind {state=RaiderState.Pursue,timer=500,alert=20,point=target.Position};
            var random=new System.Random(104);
            var senses=new RaiderSenses(true,target.Position,true,target.Position);
            RaiderIntent Tick()=>ZombieBrain.Tick(mind,s,actor,room,senses,false,random);
            for(int i=0;i<anger;i++)Check(Tick().spit==null && mind.state==RaiderState.Pursue,"ранняя подготовка "+i);
            Check(Tick().spit==null && mind.state==RaiderState.Prepare,"преследование");
            for(int i=0;i<18;i++)Check(Tick().spit==null,"ранний выстрел "+i);
            Check(Tick().spit==shot && mind.state==RaiderState.Super && ZombieBrain.Mode(mind.state,power)==null,"одиночный плевок");
            for(int i=0;i<11;i++)Check(Tick().spit==null,"повтор");
            Check(mind.state==RaiderState.Pursue,"возврат в погоню");
            Check(CreatureSpells.Active(null,actor,shot) && !CreatureSpells.Allows(target,shot) &&
                !CreatureSpells.Allows(actor,shot==BloatCombat.Venom?ZombieBrain.Pink:BloatCombat.Venom),"чужой снаряд");
            var attack=CreatureSpells.Shot(actor,target,shot,room);
            Check(attack!=null && Vector2.Distance(attack.Origin,actor.BodyPosition+
                new Vector2(.6f,Anatomy.Movement(actor).height*.8f))<.001f,"точка выстрела");
            attack.sourceOwner="owner";
            var definition=WeaponCatalog.Get(shot);
            RangedShotPreparation.ValidateOwner(attack,actor,"world",definition,new SmoothWeaponRecoilRule());
            ProjectileLaunch.PrepareOwnerLaunch(attack,definition,.5f,.5f);
            var copy=StateJson.Copy(attack);
            RangedShotPreparation.ValidateReceived(copy,"world");
            ProjectileLaunch.Create(copy,definition);
            BloatAttackChecks.CheckCloud(actor,target,shot,room);
            if(power==8)CheckDeath(actor);
            var controller=new NpcRaiderController(MovementSettings.Load(),random);
            int fired=0;
            for(int i=0;i<900 && fired<2;i++)
            {
                target.x=actor.x+9;
                var action=controller.Step(actor,type,target,true,room,i%2==0?1f/12:1f/120);
                if(action.spit==null)continue;
                Check(action.spit==shot && controller.Step(actor,type,target,true,room,0).spit==null,"повтор без такта");
                fired++;
            }
            Check(fired==2,"не дождались повторной атаки");
            Debug.Log("ZombieSpit PASS "+id+", "+shot+", 12 импульсов");
        }
    }
}
