using System;
using System.Collections;
using System.Reflection;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ThunderAudioChecks
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Залп Тандерхеда, звук: "+detail);
        }

        static void Clock()
        {
            var shot=new CombatVoiceTiming(10,3,true,false);
            Check(!shot.Tail(11.99) && shot.Tail(12) && !shot.Finished(12.99),"граница затухания");
            shot.Pause(12,true);
            Check(!shot.Finished(99) && double.IsPositiveInfinity(shot.Cost(99,0)),"пауза");
            shot.Pause(100,false);
            Check(!shot.Finished(100.99) && shot.Finished(101) && shot.Cost(101,1)<0,"конец после паузы");
            var quiet=new CombatVoiceTiming(0,3,true,false);
            var fresh=new CombatVoiceTiming(2,1,true,false);
            Check(quiet.Cost(2.5,.1f)<quiet.Cost(2.5,1) && double.IsPositiveInfinity(fresh.Cost(2.5,0)),
                "приоритет начала выстрела");
            foreach(double length in new[]{3d,double.PositiveInfinity})
                Check(double.IsPositiveInfinity(new CombatVoiceTiming(0,length,false,false).Cost(2.99,0)),
                    "защита обычного звука или цикла");
        }

        // Continue the distant-shot test with its one audible nearby attack.
        internal static void Run(GameplayAudio audio,ActorState player)
        {
            Clock();
            var receive=typeof(GameplayAudio).GetMethod("Attack",Hidden);
            var voices=(IList)typeof(GameplayAudio).GetField("voices",Hidden).GetValue(audio);
            var type=voices[0].GetType();
            var timing=type.GetField("timing");
            AudioSource Source(int i)=>(AudioSource)type.GetField("source").GetValue(voices[i]);
            void Shot(string id,string weapon,string who)=>receive.Invoke(audio,new object[]{new AttackEvent {
                id=id,attacker=who,level=player.level,weapon=weapon,originX=player.x,originY=player.y}});
            var pilot=OriginalWeaponIds.Runtime("a_fire",0);
            var keys=new[]{"sound_weapon:1","sound_weapon:3","sound_weapon:46","sound:59","sound:59","sound:59"};
            for(int i=0;i<ThunderBattery.Count;i++)
            {
                var mount=ThunderBattery.At(i);
                Shot("battery-"+i,mount.weapon,CampaignFinal.ShipId);
                Check(Source(i+1).clip==AudioClipSource.Load("exported:"+keys[mount.model-1]),"привязка установки "+i);
            }
            int pilotShots=CombatVoiceTiming.Limit-voices.Count;
            for(int i=0;i<pilotShots;i++)Shot("pilot-"+i,pilot,player.id);
            Check(voices.Count==64 && audio.LocalShots==pilotShots && audio.RemoteShots==30,"начальное заполнение");
            // Give precisely one rifle shot a tail. Advance the clock without sleeping or playing on the desktop.
            var reuse=Source(52);
            double now=Time.unscaledTimeAsDouble;
            timing.SetValue(voices[52],new CombatVoiceTiming(now-2.25,3,true,false));
            typeof(GameplayAudio).GetMethod("Update",Hidden).Invoke(audio,null);
            Check(reuse.priority==CombatVoiceTiming.TailPriority,"приоритет затухающего выстрела");
            var rocket=ThunderBattery.At(9).weapon;
            Shot("rocket",rocket,CampaignFinal.ShipId);
            Shot("rocket",rocket,CampaignFinal.ShipId);
            Check(audio.RemoteShots==31 && audio.ReclaimedTails==1 && Source(63)==reuse &&
                reuse.clip==AudioClipSource.Load("exported:sound:59") && reuse.priority==CombatVoiceTiming.NormalPriority,
                "потеря или повтор ракеты, клип и приоритет после замены");
            var expired=Source(42);
            timing.SetValue(voices[42],new CombatVoiceTiming(now-3,1,false,false));
            timing.SetValue(voices[43],new CombatVoiceTiming(now-2.8,3,true,false));
            Shot("pilot-last",pilot,player.id);
            Check(Source(63)==expired && audio.LocalShots==pilotShots+1 && audio.ReclaimedTails==1 &&
                audio.RejectedVoices==0 && audio.GetComponentsInChildren<AudioSource>().Length==64,
                "завершённый звук должен освобождаться первым");
            Debug.Log("ThunderAudio PASS: 29 установок, 64 занятых канала, новый залп, повтор, пауза и повторное использование.");
        }
    }
}
