using System;
using System.IO;
using System.Linq;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    [DefaultExecutionOrder(10000)]
    public sealed class WallPartitionProbe : MonoBehaviour
    {
        private const string Lower = "hub:wall-block:range-lower-block";
        private const string Upper = "hub:wall-block:range-upper-block";
        private const float StartX = 43.5f, Floor = 7.2f, FinishX = 46.7f;
        private PrototypeRuntime runtime;
        private bool staged, done;
        private int shots;
        private float deadline;
        private float lastShot;
        private bool Host => runtime.Options.Role == "host";
        private ActorState Driver => runtime.Session.World?.actors.Find(actor => actor.player && actor.connected &&
            (Host ? actor.id != runtime.Session.LocalActorId : actor.id == runtime.Session.LocalActorId));

        [Serializable]
        private sealed class Report
        {
            public bool success, lowerVisible, upperVisible, openRay;
            public string detail;
            public int shots;
            public float lowerHealth, upperHealth, x;
            public long geometryRevision, lightRevision;
        }

        public void Initialize(PrototypeRuntime value)
        {
            runtime = value;
            deadline = Time.unscaledTime + 150;
            if (value.Options.ProbePeers != 2 || string.IsNullOrEmpty(value.Options.SaveDirectory) ||
                string.IsNullOrEmpty(value.Options.Report))
                throw new InvalidOperationException("Проверка перегородки требует два Player и отдельные профили.");
            runtime.CommandSource = Command;
            runtime.Session.AttackReceived += Observe;
        }

        private void Observe(AttackEvent attack)
        {
            if (attack.attacker != Driver?.id || attack.weapon != "pistol") return;
            shots++;
            lastShot = Time.unscaledTime;
        }

        private PlayerCommand Command()
        {
            if (Host || done || Driver is not ActorState actor || actor.generation < 2 ||
                runtime.IsLevelPreparing || actor.level != "hub")
                return default;

            var pistol = actor.inventory.Find(item => item.definition == "pistol");
            if (pistol == null) return default;
            if (actor.equippedWeaponItem != pistol.id) return new PlayerCommand {weaponItem=pistol.id};
            var lower = runtime.Session.World.wallBlocks.Find(block => block.id == Lower);
            if (lower == null) return default;
            if (lower.Destroyed) return actor.x < FinishX ? new PlayerCommand {movement=Vector2.right} : default;

            var aim = new Vector2(45.8f, shots==0 ? 9.2f : 8.15f);
            bool fire = shots switch
            {
                0 => true,
                1 => Time.unscaledTime-lastShot > .45f && lower.health == 12,
                2 => Time.unscaledTime-lastShot > .45f && lower.health == 6,
                _ => false
            };
            return new PlayerCommand {hasAim=true,aim=aim,fire=fire};
        }

        private void Update()
        {
            if(done) return;
            try
            {
                if(Time.unscaledTime > deadline) {Finish(false,"Таймаут проверки перегородки.");return;}
                var world = runtime.Session.World;
                var local = runtime.Session.LocalActor;
                var view = runtime.ActiveFactoryLighting;
                if(world==null || local==null || Driver==null || view?.IsReady!=true || runtime.IsLevelPreparing) return;
                if(Host && !staged)
                {
                    var canonical=runtime.Session.ServerWorld;
                    var players=canonical.actors.Where(actor=>actor.player && actor.connected).ToArray();
                    if(players.Length!=2) return;
                    foreach(var player in players)
                    {
                        player.Position=new Vector2(player.id==local.id?41.5f:StartX,Floor);
                        player.Velocity=Vector2.zero;
                        player.generation++;
                        player.revision++;
                        WorldChanges.Mark(canonical,player);
                    }
                    staged=true;
                    runtime.Session.CommitWorld();
                    return;
                }

                var lower = world.wallBlocks.Find(block=>block.id==Lower);
                var upper = world.wallBlocks.Find(block=>block.id==Upper);
                if(lower?.Destroyed!=true || Driver.x<FinishX || shots!=3 || upper?.health!=24) return;
                var room = runtime.Geometry.Get("hub");
                long revision=runtime.Geometry.OcclusionRevision("hub");
                if(view.PresentedDoorRevision!=revision || view.IsWallBlockVisible(Lower) || !view.IsWallBlockVisible(Upper)) return;
                if(ShotObstacles.FirstContact(room,new Vector2(StartX,8.15f),new Vector2(FinishX,8.15f)).HasValue) return;
                if(Host && runtime.Session.ServerWorld.wallBlocks.Find(block=>block.id==Lower)?.appliedAttacks.Count!=2) return;
                Finish(true,"Три выстрела, два принятых попадания и проход через перегородку.");
            }
            catch(Exception error) {Finish(false,error.ToString());}
        }

        private void Finish(bool success,string detail)
        {
            done=true;
            var world=runtime.Session.World;
            var view=runtime.ActiveFactoryLighting;
            var report=new Report
            {
                success=success,detail=detail,shots=shots,x=Driver?.x??0,
                lowerHealth=world?.wallBlocks.Find(block=>block.id==Lower)?.health??-1,
                upperHealth=world?.wallBlocks.Find(block=>block.id==Upper)?.health??-1,
                lowerVisible=view?.IsWallBlockVisible(Lower)==true,upperVisible=view?.IsWallBlockVisible(Upper)==true,
                geometryRevision=runtime.Geometry.Find("hub")==null?-1:runtime.Geometry.OcclusionRevision("hub"),
                lightRevision=view?.PresentedDoorRevision??-1,openRay=success
            };
            File.WriteAllText(runtime.Options.Report,JsonUtility.ToJson(report,true));
            StartCoroutine(Exit(success));
        }

        private System.Collections.IEnumerator Exit(bool success)
        {
            yield return new WaitForSecondsRealtime(4);
            Application.Quit(success?0:1);
        }

        private void OnDestroy()
        {
            if(runtime?.Session!=null) runtime.Session.AttackReceived-=Observe;
        }
    }
}
