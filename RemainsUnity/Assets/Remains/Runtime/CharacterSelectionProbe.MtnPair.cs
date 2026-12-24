using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool MtnPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".mtn-pair");
        const string MtnBoss=CampaignProgress.AlicornBoss;
        static readonly string CargoDrop=CampaignKeys.Drop(MtnBoss,"key_gruz");
        static readonly string AmuletDrop=CampaignKeys.Drop(MtnBoss,"amul_al");
        static bool MtnHasDrops(WorldState world)=>InventorySource.Resolve(world,CargoDrop)!=null ||
            InventorySource.Resolve(world,AmuletDrop)!=null;

        IEnumerator MtnTogether(bool host)
        {
            deadline=Time.unscaledTime+150;
            var session=runtime.Session;
            var rifle=OriginalWeaponIds.Runtime("autor",0);
            yield return EquipPairRifle(rifle);
            yield return PairMeeting(host,"dialAlicorn1","maneStory1");
            var gate=session.Travel.Points("mtn").Single(p=>p.destination==CampaignProgress.AlicornHall);
            yield return CrossPairGate(gate);
            yield return PairMeeting(host,"dialAlicorn2","maneStory2");
            var hall=FactoryContentSources.Require(session.World,CampaignProgress.AlicornHall).GetComponent<FactoryLevelRoot>();
            Require(session.World.Find(MtnBoss) is {down:false,actorType:"bossalicorn"} boss &&
                boss.creature?.secondPhase!=true && !MtnHasDrops(session.World),"Неверное начало боя МТН");
            int sounds=runtime.AlicornSounds,blasts=0;
            void Observe(Remains.Presentation.ExplosionVisual effect)
            {
                if(effect.name.Contains("bloodblast:"+session.World.worldId+":"+MtnBoss+":"))blasts++;
            }
            runtime.Explosions.Created+=Observe;
            try
            {
                yield return FightRiflePair(hall,rifle,host,MtnBoss);
                deadline=Time.unscaledTime+100;
                yield return SplitBossDrops(host,MtnBoss,"key_gruz","amul_al",CampaignKeys.MoonSafe,CampaignKeys.CrystalSafe);
                yield return PairMeeting(host,"maneDialAmul");
                Require(blasts==1 && runtime.AlicornSounds==sounds+1,
                    $"Победа в МТН, вспышек {blasts}, звуков {runtime.AlicornSounds-sounds}");
                Debug.Log($"MtnLoot PASS effects={blasts} sounds={runtime.AlicornSounds-sounds}");
            }
            finally{runtime.Explosions.Created-=Observe;}
            yield return CrossPairGate(session.Travel.Find(gate.arrivalPoint,CampaignProgress.AlicornHall));
            yield return CrossPairGate(session.Travel.Find("mtn:entrance:hub-exit","mtn"));
            VerifyMtn(session.World);
            Debug.Log("MtnExit PASS "+session.LocalActor.id);
        }

        static void VerifyMtn(WorldState world)
        {
            var story=world.campaign;
            Require(CampaignBossLife.Dissolved(world.Find(MtnBoss)) && story.blades?.ring==true &&
                !MtnHasDrops(world) && story.completed.Contains("storyMane") && story.objectives.ContainsKey("storyCanter"),
                "Потерян исход боя в МТН или задание на Кантерлот.");
            foreach(var line in new[]{"dialAlicorn1","dialAlicorn2","maneDialAmul"})
                Require(story.conversations.Count(s=>s==line)==1,"Потеря или повтор диалога "+line);
            for(int i=0;i<6;i++)Require(world.Find(MtnBoss+":scythe:ring:"+i)?.actorType=="scythe","Нет клинка МТН "+i);
            Require(world.containers.Single(c=>c.id==CampaignKeys.MoonSafe).lockLevel==0 &&
                world.containers.Single(c=>c.id==CampaignKeys.CrystalSafe).lockLevel==0,"Тайники МТН снова закрыты.");
        }
    }
}
