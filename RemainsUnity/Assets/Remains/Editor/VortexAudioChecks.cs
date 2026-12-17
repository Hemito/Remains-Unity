using System;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Editor
{
    public static class VortexAudioChecks
    {
        public static void Run()
        {
            Anatomy.Load();ActorTypes.Load();
            var root=new GameObject("Проверка гула Вертушки");
            try
            {
                var world=new WorldState();
                var mix=AudioMixSettings.Load();
                var hum=new VortexHum(root,mix);
                var source=root.GetComponent<AudioSource>();
                Require(source.loop && source.clip==AudioClipSource.Load("exported:sound_unit:17") && source.clip.samples>0,"привязка run");
                var player=new ActorState {id="guest",player=true,connected=true,health=100,actorType="pony"};
                ActorState Robot(string id,float x)=>new ActorState {id=id,actorType="vortex",anatomy="vortex",x=x,health=15,level=player.level};
                var far=Robot("a",12);
                var near=Robot("b",-8);
                var other=Robot("other",1);other.level="factory:9";
                void Tick(bool paused=false)
                {
                    hum.Begin();
                    hum.Include(other,player);hum.Include(far,player);hum.Include(near,player);
                    hum.Apply(world,player,0,.8f,paused);
                }
                Tick(true);Require(!hum.Active,"старт в паузе");
                Tick();Require(hum.Active && Mathf.Approximately(source.volume,.8f) && source.panStereo<0,"ближайший слева");
                Tick(true);Require(hum.Paused,"пауза");
                Tick();Require(hum.Active && !hum.Paused,"продолжение");
                near.down=true;Tick();
                Require(hum.Active && Mathf.Approximately(source.volume,.4f) && source.panStereo>0,"дальний справа");
                far.x=16;Tick();Require(!hum.Active,"граница слышимости");
                far.x=1;Tick();Require(hum.Active,"возврат");
                world.branchId="next";Tick(true);Require(!hum.Active,"звук из старой ветки");
                Tick();far.health=0;Tick();Require(!hum.Active,"гибель");
                player.level=other.level;Tick();Require(hum.Active,"смена локации");
                hum.Begin();hum.Apply(world,player,0,.8f,false);
                Require(!hum.Active && root.GetComponents<AudioSource>().Length==1,"пустой кадр или дубли");
                Debug.Log($"Vortex audio PASS samples={source.clip.samples}");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }

        private static void Require(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Гул Вертушки, "+context);
        }
    }
}
