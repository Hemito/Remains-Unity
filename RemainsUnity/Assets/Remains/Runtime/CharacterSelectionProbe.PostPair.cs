using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool PostPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".post-pair");
        double observedAlarm;
        string observedGuard;
        int postCapacity;

        static bool PostReinforcement(ActorState actor)=>actor.level==EnclavePostState.Level && actor.id.Contains(":alarm:");
        static bool PostPatrol(WorldState world,bool friendly)=>
            world.Find(EnclavePostState.Lower) is {} lower && world.Find(EnclavePostState.Upper) is {} upper &&
            NpcPost.Guard(lower)==friendly && NpcPost.Guard(upper)==friendly;

        // Campaign probes run NPC simulation only while a command source is active.
        IEnumerator SimulatePost(IEnumerator route)
        {
            var previous=runtime.CommandSource;
            runtime.CommandSource=()=>default;
            try{yield return WithFortHealing(route);}
            finally{runtime.CommandSource=previous;}
        }

        IEnumerator PostTogether(bool host)
        {
            const string level=EnclavePostState.Level,line=EnclavePostState.Dialogue;
            var session=runtime.Session;
            var root=FactoryContentSources.Require(session.World,level).GetComponent<FactoryLevelRoot>();
            var outer=CampaignAreas.AreaBounds(root.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out var key) && key=="postStory1"));
            var approach=new Vector2(outer.xMin+1,outer.center.y);
            Require(!EnclavePost.Boundary(root).Contains(approach),"Встреча начинается за внутренней границей.");
            evidence.stage="post-meeting";
            if(!host)PlacePairPlayer(approach);
            yield return Until(()=>runtime.Hud.Dialogue.Current==line && session.World.campaign.post?.musicStarted==true);
            var intro=session.World.campaign.post;
            Require(intro.approachedAt.HasValue && !intro.dialogueEnded.HasValue && intro.hostile==0 &&
                intro.alarm==null && PostPatrol(session.World,true) && !session.World.actors.Any(PostReinforcement),
                "Охрана вступила в бой до завершения встречи.");
            Debug.Log($"PostMeeting PASS {line} start={intro.approachedAt}");
            string report=runtime.Options.Report;
            if(host)File.WriteAllText(report+".post-meeting",line);
            else
            {
                string ready=Path.Combine(Path.GetDirectoryName(report),"host.json.post-meeting");
                yield return Until(()=>File.Exists(ready));
                yield return ReadPairLines(line,"PostRead");
            }
            evidence.stage="post-hostile";
            yield return Until(()=>session.World.campaign.post?.hostile==2 && PostPatrol(session.World,false));
            var post=session.World.campaign.post;
            Require(post.dialogueEnded.HasValue && post.alarm==null,"Нарушена последовательность встречи и тревоги.");
            // Move into the room only after both guards have switched sides.
            PlacePairPlayer(new Vector2(outer.xMax-8,outer.center.y));
            postCapacity=new EnclavePost(session.World,root).Capacity;
            Require(postCapacity is >0 and <=3,"Неверное число бойцов на посту при seed 104.");
            evidence.stage="post-alarm";
            yield return Until(()=>session.World.campaign.post?.alarm!=null);
            post=session.World.campaign.post;
            observedAlarm=post.alarm.started;
            Require(System.Math.Abs(observedAlarm-post.dialogueEnded.Value-182d/30)<.0001,"Неверная задержка тревоги.");
            evidence.stage="post-glow";
            var weapons=Object.FindFirstObjectByType<InteractionVisuals>();
            bool Visible()
            {
                foreach(var actor in session.World.actors.Where(PostReinforcement))
                {
                    if(AlarmArrival.Glow(actor)<=0 || runtime.FindActorVisual(actor.id) is not AtlasActorVisual visual)continue;
                    var glow=visual.GetComponentInChildren<HeldPropGlow>();
                    if(!glow || !glow.Visible || glow.CurrentColor.a<=0 || !visual.TryGetDrawnBounds(out _))continue;
                    Require(NpcPost.HostileNpc(actor) && WeaponInventory.Selected(actor)!=null,"Нет оружия у "+actor.id);
                    if(weapons.FindWeapon(actor.id) is not {} gun || gun.Artwork.enabled)continue;
                    observedGuard=actor.id;
                    Debug.Log($"PostArrival PASS id={actor.id} alpha={glow.CurrentColor.a:F3} capacity={postCapacity} alarm={observedAlarm}");
                    return true;
                }
                return false;
            }
            yield return Until(Visible);
        }

        IEnumerator ResumePost()
        {
            const string level=EnclavePostState.Level;
            evidence.stage="post-resume";
            var session=runtime.Session;
            void Verify(WorldState world)
            {
                Require(world.campaign.post?.alarm?.started==observedAlarm && PostPatrol(world,false) &&
                    world.campaign.conversations.Count(s=>s==EnclavePostState.Dialogue)==1 &&
                    !world.campaign.pending.ContainsKey(level) && world.Find(observedGuard)!=null,
                    "После смены хоста потерян боец, изменилась тревога или повторился разговор.");
            }
            var saved=session.Lobby.Startup.Selected.CreateLiveWorld();
            Verify(saved);
            double age=saved.levelTimes.Single(t=>t.level==level).elapsedSeconds-observedAlarm;
            Require(age>=0 && age<10,"Передача вне активной тревоги, прошло "+age);
            yield return Until(()=>session.LevelTime.ReadServer(level)>=observedAlarm+11);
            var world=session.ServerWorld;
            Verify(world);
            var guards=world.actors.Where(PostReinforcement).ToArray();
            Require(guards.Length==postCapacity && guards.Select(g=>g.id).Distinct().Count()==postCapacity &&
                world.contentPatches.Count(p=>p.StartsWith(level+":",System.StringComparison.Ordinal) && p.Contains(":alarm-v1:"))==postCapacity &&
                guards.All(g=>g.actorType.StartsWith("encl",System.StringComparison.Ordinal) && NpcPost.HostileNpc(g) &&
                    WeaponInventory.Selected(g)!=null && AlarmArrival.Glow(g)==0),$"После тревоги ожидалось {postCapacity}, получено {guards.Length}. "+
                    string.Join(", ",guards.Select(g=>$"{g.id} {g.actorType} оружие {g.weapon} свечение {AlarmArrival.Glow(g):F3}")));
            var weapons=Object.FindFirstObjectByType<InteractionVisuals>();
            var rest=GameAssets.Load<Sprite>(EnclaveGun.RestKey);
            Require(rest && guards.Any(EnclaveGun.Mounted),"Не проверено появление встроенной пушки Анклава.");
            foreach(var guard in guards.Where(EnclaveGun.Mounted))
            {
                var gun=weapons.FindWeapon(guard.id);
                Require(gun && gun.Artwork.enabled && gun.Muzzle &&
                    Vector2.Distance(gun.Muzzle.localPosition,new Vector2(.787f,.02f))<.0001f &&
                    (gun.Artwork.sprite==rest || gun.Artwork.sprite.name.StartsWith("EnclaveGun",System.StringComparison.Ordinal)),
                    $"После передачи нет встроенной пушки у {guard.id}, показано {gun?.Artwork.sprite?.name}.");
                Debug.Log($"PostMount PASS {guard.actorType} {gun.Artwork.sprite.name} item={guard.weapon}");
            }
            Debug.Log($"PostRestore PASS age={age:F3} guards={guards.Length} ids={string.Join(",",guards.Select(g=>g.id))}");
        }
    }
}
