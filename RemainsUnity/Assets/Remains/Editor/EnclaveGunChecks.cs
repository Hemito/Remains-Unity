using System;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    internal static class EnclaveGunChecks
    {
        static void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Пушка Анклава, "+context);
        }

        public static void Run()
        {
            EnclavePostChecks.Run();
            WeaponShotChecks.Run();
            RangedShotPoseChecks.Run();
            var root=new GameObject("Проверка стрелков Анклава");
            try
            {
                var world=new WorldState {worldId="post"};
                var player=new ActorState {id="visitor",player=true,connected=true,level="post",actorType="pony",health=100};
                world.actors.Add(player);
                var session=root.AddComponent<CoopSession>();
                typeof(CoopSession).GetProperty(nameof(session.World)).SetValue(session,world);
                typeof(CoopSession).GetProperty(nameof(session.LocalActorId)).SetValue(session,player.id);
                var animation=root.AddComponent<WeaponShotAnimation>();
                animation.Initialize(session);
                var camera=root.AddComponent<Camera>();
                camera.enabled=false;
                camera.orthographic=true;
                camera.orthographicSize=1.28f;
                camera.transform.position=new Vector3(0,.96f,-10);
                camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=new Color(.18f,.18f,.18f);
                Directory.CreateDirectory("Logs/Enclave");
                int guns=0,ordinary=0;
                foreach(var entry in CreatureCatalog.Load().Creatures.Where(c=>c.actorType.StartsWith("encl",StringComparison.Ordinal)))
                {
                    var id=entry.actorType;
                    var actor=entry.spawn.Create(new TrainingPlacement {id=id,type=id,facing=1},"post");
                    actor.owner="guest";
                    NpcWeaponTestItems.Equip(actor);
                    world.actors.Add(actor);
                    bool mounted=!id.StartsWith("encl1-",StringComparison.Ordinal);
                    Check(EnclaveGun.Mounted(actor)==mounted,id+" тип крепления");
                    if(mounted)guns++;else ordinary++;
                    Test(world,actor,camera,animation,mounted);
                    world.actors.Remove(actor);
                }
                Check(guns==15 && ordinary==4,$"варианты {guns}+{ordinary}");
                Debug.Log($"EnclaveGunChecks PASS mounted={guns} ordinary={ordinary} photos=Logs/Enclave");
            }
            finally{Object.DestroyImmediate(root);}
        }

        static void Test(WorldState world,ActorState actor,Camera camera,WeaponShotAnimation animation,bool mounted)
        {
            var id=actor.actorType;
            var model=new GameObject(id);
            var view=Object.Instantiate(WeaponRigs.Prefab(actor.weapon));
            try
            {
                var body=model.AddComponent<AtlasActorVisual>();
                body.SetRenderer(model.AddComponent<SpriteRenderer>());
                var rest=view.ResolveRestSprite();
                bool record=id is "encl1-plar" or "encl2-plam" or "encl3-gatl" or "encl4-nova";
                void Draw(string label)
                {
                    body.Draw();
                    var key=view.RestKey;
                    var frame=animation.Select(actor,rest,ref key);
                    view.SetFrame(frame,key);
                    var sample=WeaponPose.SampleRanged(actor);
                    view.transform.SetPositionAndRotation(sample.Root,Quaternion.Euler(0,0,sample.Angle));
                    view.SetMirrored(sample.Mirrored);
                    Check(view.Artwork.enabled==(AlarmArrival.Glow(actor)==0),id+" оружие при появлении "+label);
                    if(view.Artwork.enabled)
                        Check(Vector2.Distance(view.Muzzle.position,sample.Muzzle)<.0001f,id+" дуло "+label);
                    if(record && SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                        Runtime.NetworkFrameCapture.Save(camera,"Logs/Enclave/"+id+"-"+label+".png",null,400,320);
                }
                AlarmArrival.Begin(actor,0);
                body.Bind(actor);
                Draw("start");
                AlarmArrival.Step(actor,.5f,out _);
                Draw("middle");
                AlarmArrival.Step(actor,.5f,out _);
                Draw("rest");
                Check(view.Artwork.sprite==(mounted?GameAssets.Load<Sprite>(EnclaveGun.RestKey):rest),id+" покой");
                if(!mounted)return;
                foreach(int facing in new[]{1,-1})
                {
                    actor.facing=facing;
                    WeaponPose.Aim(actor,actor.Position+new Vector2(8*facing,1.5f));
                    var pose=WeaponPose.SampleRanged(actor);
                    Check(Vector2.Distance(pose.Root,actor.BodyPosition+Vector2.up*.75f)<.0001f &&
                        Vector2.Distance(pose.Muzzle,pose.Socket(new Vector2(.787f,.02f)))<.0001f,id+" крепление");
                    var endpoint=pose.Muzzle+pose.Direction*10;
                    var shot=new AttackEvent {id=id+":"+facing,attacker=actor.id,sourceOwner=actor.owner,level=actor.level,
                        weapon=actor.weapon,rangedPose=pose.Capture(actor,world.worldId),originX=pose.Muzzle.x,
                        originY=pose.Muzzle.y,endX=endpoint.x,endY=endpoint.y};
                    RangedShotPreparation.ValidateOwner(shot,actor,world.worldId,WeaponCatalog.Get(actor.weapon),new SmoothWeaponRecoilRule());
                    var remote=StateJson.Copy(shot);
                    RangedShotPreparation.ValidateReceived(remote,world.worldId,shooter:actor);
                    animation.Observe(remote);
                    for(int i=0;i<4;i++)
                    {
                        Draw($"fire{facing}-{i}");
                        Check(animation.TryEmission(actor,view.Artwork.sprite,view.transform.localToWorldMatrix,out var light) &&
                            Vector2.Distance(light.LocalToWorld.MultiplyPoint3x4(Vector3.zero),pose.Muzzle)<.004f,id+" вспышка "+i);
                        animation.Step(1f/30);
                    }
                    Draw("end"+facing);
                    Check(view.Artwork.sprite==GameAssets.Load<Sprite>(EnclaveGun.RestKey),id+" возврат");
                }
            }
            finally{Object.DestroyImmediate(model);Object.DestroyImmediate(view.gameObject);}
        }
    }
}
