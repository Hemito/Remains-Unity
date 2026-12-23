using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ThunderBatteryChecks
    {
        public static void Run()
        {
            WeaponCatalog.Load();
            WeaponRigs.Load();
            Anatomy.Load();
            ActorTypes.Load();
            var actor=new ActorState{id=CampaignFinal.ShipId,actorType="thunderhead",anatomy="thunderhead",
                health=200000,level="thunder",creature=new NpcCreatureState(),generation=1};
            foreach(int scale in new[]{1,3})
                Exercise(actor.Copy(),new RoomLayout{id="thunder",spawnX=30,spawnY=39.2f,openSky=true,
                    right=38.4f*scale,bottom=38.4f,top=38.4f+20*scale});
        }

        public static void Exercise(ActorState actor,RoomLayout room)
        {
            var guns=ThunderBattery.Start(new System.Random(104));
            var flight=(actor.creature??=new NpcCreatureState()).thunder=new ThunderFlight{battery=guns};
            var player=new ActorState{id="pilot",player=true,connected=true,level="thunder",health=100,
                Position=room.BoundsAt(new Vector2(room.spawnX,room.spawnY)).center};
            var fired=new HashSet<int>();
            var recoil=new SmoothWeaponRecoilRule();
            int shots=0;
            void Check(bool ok,string s)
            {
                if(!ok)throw new InvalidOperationException($"Батарея Тандерхеда, фаза {flight.phase}, угол {flight.angle}: {s}");
            }
            void Fire(ActorState source,int slot)
            {
                var shot=ThunderBatteryShot.Create(source,slot);
                var gun=WeaponCatalog.Get(shot.weapon);
                RangedShotPreparation.ValidateOwner(shot,source,"battery",gun,recoil);
                RangedShotPreparation.ValidateReceived(shot,"battery",flight);
                float reach=Vector2.Distance(ThunderBattery.Pivot(source,slot),shot.Origin);
                Check(Mathf.Abs(reach-129.45f*flight.Scale/150)<.0001f,"Вылет относительно крепления "+slot+" / "+reach);
                Check(flight.phase!=0 && flight.Sky.Contains(shot.Origin),$"Установка {slot}, вылет {shot.Origin} за границей {flight.Sky}");
                Check(!AttackScope.CanAffect(shot,source,true),"Собственный корпус");
                if(fired.Add(slot))
                {
                    bool rejected=false;
                    try {RangedShotPreparation.ValidateReceived(shot,"battery",new ThunderFlight{entered=true,expanded=!flight.expanded});}
                    catch(InvalidOperationException){rejected=true;}
                    Check(rejected,"Принят выстрел с другой арены "+slot);
                    var copy=Remains.Serialization.StateJson.Copy(source);
                    var beam=new Remains.Presentation.BeamMuzzleAttachment(shot,copy);
                    copy.Position+=new Vector2(.27f,.4f);
                    copy.creature.thunder.battery.angle[slot]+=3;
                    var expected=ThunderBatteryShot.Pose(copy,slot).Muzzle-shot.Origin;
                    Check((beam.Offset(copy)-expected).sqrMagnitude<.000001f,"Дуло луча "+slot);
                    copy.creature.thunder.battery.health[slot]=0;
                    Check(beam.Offset(copy)==Vector2.zero,"Луч после разрушения ствола "+slot);
                }
                shots++;
            }
            for(int i=0;i<150;i++)flight.Step(actor,room,1f/30,player,Fire);
            Check(shots==0,"Огонь на заходе");
            for(int i=0;i<4*313;i++)flight.Step(actor,room,1f/30,player,Fire);
            Check(fired.Count==29 && ThunderBattery.Count==29,"Орудия "+fired.Count);
            var copy=StateJson.Copy(actor);
            var saved=ThunderFlight.Of(copy).battery;
            for(int i=0;i<29;i++)Check(guns.ammo[i]==saved.ammo[i] && guns.cooldown[i]==saved.cooldown[i] &&
                guns.health[i]==saved.health[i] && Mathf.Abs(Mathf.DeltaAngle(guns.angle[i],saved.angle[i]))<.001f,"Сохранение "+i);
            actor.Position=flight.Sky.center-Vector2.up*(flight.HullHeight/2);
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            void Hit(int index)
            {
                var pivot=ThunderBattery.Pivot(actor,index);
                var shot=new AttackEvent {id="check-mount:"+index,attacker=player.id,sourcePlayer=true,level=actor.level,
                    weapon=OriginalWeaponIds.Runtime("a_fire",0),originX=pivot.x,originY=pivot.y+1,endX=pivot.x,endY=pivot.y,
                    progressionDamageMultiplier=1000};
                Check(Anatomy.Contact(actor,shot,out _)!=null && receiver.Apply(actor,shot,true) &&
                    !receiver.Apply(actor,shot,true),"Попадание "+index);
            }
            // ttweap1 has a 3-tick shot interval and a 120-tick reload.
            // Check the time of the next actual shot, including a save in the middle.
            void Reload(int expected)
            {
                guns.ammo[1]=1;guns.cooldown[1]=guns.wait[1]=0;
                int tick=0,next=-1;
                void Observe(ActorState source,int slot)
                {
                    if(slot==1 && tick>0 && next<0)next=tick;
                    if(slot==0 && guns.destroyed>0)Check(false,"Стреляет разрушенная установка");
                }
                guns.Tick(actor,flight.Sky,player,Observe);
                Check(guns.cooldown[1]==expected,"Перезарядка "+guns.cooldown[1]);
                var snapshot=StateJson.Copy(actor);
                var battery=ThunderFlight.Of(snapshot).battery;
                for(tick=1;tick<=expected;tick++)battery.Tick(snapshot,flight.Sky,player,Observe);
                Check(next==expected,"Новый выстрел после загрузки на такте "+next);
            }
            Reload(122);
            float hp=actor.health;
            Hit(0);Hit(3);
            Check(guns.health[0]==0 && guns.health[3]==40000 && guns.destroyed==1 && actor.health==hp,"Поле и корпус");
            Reload(111);
            Hit(2);
            Reload(102);
            Debug.Log($"ThunderBattery PASS масштаб {flight.Scale}, установок 29, выстрелов {shots}, сохранение, разрушение, поле и перезарядка.");
        }
    }
}
