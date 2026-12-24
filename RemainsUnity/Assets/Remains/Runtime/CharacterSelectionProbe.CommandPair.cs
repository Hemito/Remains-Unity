using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool CommandPairProbe=>RegionPairProbe && File.Exists(runtime.Options.Report+".command-pair");
        static string DepotWeapon=>OriginalWeaponIds.Runtime("termo",1);

        static void CheckDepotAccess(WorldState world,bool unlocked)
        {
            var door=world.doors.Single(d=>d.campaignKey=="key_encl");
            var terminal=FactoryContentSources.Security(world,"comm").Panel(CampaignKeys.EnclaveTerminal).ForWorld(world);
            Require(CampaignKeys.EnclaveAccess(world)==unlocked && door.switchLocked!=unlocked &&
                (!unlocked || door.CanInteract && !door.Locked) && terminal.OpenTerminal==unlocked &&
                terminal.RequiresHold!=unlocked,"Неверное состояние двери или терминала Анклава, ожидался доступ "+unlocked);
            foreach(string id in CampaignKeys.EnclaveBoxes)
                Require((world.containers.Single(c=>c.id==id).lockLevel==0)==unlocked,"Неверный замок склада "+id);
        }

        static void VerifyCommand(WorldState world)
        {
            var story=world.campaign;
            var colonel=world.Find(CampaignEnclave.Colonel);
            Require(story.Done(CampaignEnclave.Home,3) && story.completed.Contains(CampaignEnclave.Quest) &&
                !story.pending.ContainsKey("comm") && story.conversations.Count(s=>s=="dialEncl3")==1 &&
                story.conversations.Count(s=>s=="dialEncl4")==1 && colonel is {down:false,health:>0} &&
                !ActorPresence.Hidden(colonel),"Потеряны результаты допроса или Виндфлоу.");
            var guest=world.actors.Single(a=>a.player && a.character=="pony-guest");
            Require(guest.level=="comm" && InventoryJournal.Count(guest,DepotWeapon)==1 &&
                !world.containers.Single(c=>c.id==CampaignKeys.EnclaveWeapon).items.Any(i=>i.definition==DepotWeapon),
                "После подбора оружие склада исчезло или продублировалось.");
        }

        IEnumerator CommandTogether(bool host)
        {
            var session=runtime.Session;
            var hud=runtime.Hud;
            var root=FactoryContentSources.Require(session.World,"comm").GetComponent<FactoryLevelRoot>();
            Vector2 Marker(string script)=>root.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out var key) && key==script).Position;
            ActorState Colonel()=>session.World.Find(CampaignEnclave.Colonel);
            IEnumerator HostReady(string step)
            {
                string signal=Path.Combine(Path.GetDirectoryName(runtime.Options.Report),"host.json.command-"+step);
                if(host)File.WriteAllText(signal,step);
                else yield return Until(()=>File.Exists(signal));
            }

            evidence.stage="command-entry";
            yield return Until(()=>hud.Dialogue.Current=="dialEncl3");
            Require(hud.BlocksGameplayInput && !session.World.campaign.Done(CampaignEnclave.Quest,2) &&
                ActorPresence.Hidden(Colonel()),"Нарушена последовательность входа в командный центр.");
            CheckDepotAccess(session.World,false);
            string Station()=>CampaignCheckpoints.Current(session.World.campaign,session.LocalActor.id,"comm");
            Require(Station()==null,"Входная станция сработала до окончания инструктажа.");
            int entryXp=session.LocalActor.progression.experience;
            yield return HostReady("entry");
            if(!host)yield return ReadPairLines("dialEncl3","CommandRead");
            yield return Until(()=>session.World.campaign.Done(CampaignEnclave.Quest,2) && !hud.BlocksGameplayInput);
            Require(ActorPresence.Hidden(Colonel()),"Виндфлоу появился до входа в соседний зал.");
            evidence.stage="command-checkpoint";
            yield return Until(()=>Station()!=null && session.LocalActor.progression.experience!=entryXp);
            int xp=session.LocalActor.progression.experience;
            Require(Station()=="IK0vLzv9zJ0usSpA" && xp-entryXp==1500,
                $"Входная станция {Station()}, опыт {entryXp} → {xp}.");
            Debug.Log($"CommandStation PASS {Station()} xp={xp-entryXp}");
            evidence.stage="command-reveal";
            yield return HostReady("hall");
            if(!host)PlacePairPlayer(Marker(CampaignEnclave.Show));
            yield return Until(()=>!ActorPresence.Hidden(Colonel()));
            var actor=Colonel();
            Require(!actor.down && actor.facing==-1 && !hud.BlocksGameplayInput &&
                !session.World.campaign.pending.ContainsKey("comm"),
                $"Нарушено появление Виндфлоу, позиция {actor.Position}, направление {actor.facing}, окно {hud.Dialogue.Current}");
            Debug.Log($"CommandMeeting PASS id={actor.id} position={actor.Position} facing={actor.facing}");
            yield return HostReady("reveal");

            evidence.stage="command-interrogation";
            if(!host)
            {
                var previous=runtime.CommandSource;
                runtime.CommandSource=()=>new PlayerCommand{movement=Vector2.right};
                try{yield return Until(()=>hud.Dialogue.Current=="dialEncl4");}
                finally{runtime.CommandSource=previous;}
            }
            else yield return Until(()=>hud.Dialogue.Current=="dialEncl4");
            Require(hud.BlocksGameplayInput && !session.World.campaign.Done(CampaignEnclave.Home,3) &&
                session.LocalActor.progression.experience==xp,
                $"До завершения допроса ввод заблокирован {hud.BlocksGameplayInput}, этап 3 {session.World.campaign.Done(CampaignEnclave.Home,3)}, опыт {xp} → {session.LocalActor.progression.experience}.");
            CheckDepotAccess(session.World,false);
            yield return HostReady("question");
            if(!host)yield return ReadPairLines("dialEncl4","CommandRead");
            yield return Until(()=>CampaignKeys.EnclaveAccess(session.World) && !hud.BlocksGameplayInput && session.LocalActor.progression.experience!=xp);
            CheckDepotAccess(session.World,true);
            int gain=session.LocalActor.progression.experience-xp;
            Require(gain==100000,"Опыт за допрос "+gain);
            evidence.stage="command-depot";
            var weapon=session.World.containers.Single(c=>c.id==CampaignKeys.EnclaveWeapon).items.Single(i=>i.definition==DepotWeapon);
            Require(weapon.weaponState!=null && weapon.extensions?.ContainsKey("sourceImportant")==true,"Содержимое ящика Анклава.");
            yield return HostReady("depot");
            if(!host)yield return ClaimPairItem(CampaignKeys.EnclaveWeapon,DepotWeapon);
            yield return Until(()=>session.World.actors.Any(a=>a.player && a.character=="pony-guest" && InventoryJournal.Count(a,DepotWeapon)==1));
            VerifyCommand(session.World);
            Debug.Log($"CommandDepot PASS xp={gain} boxes={CampaignKeys.EnclaveBoxes.Length} item={DepotWeapon}");
        }
    }
}
