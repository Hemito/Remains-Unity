using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class StableTerminalChecks
    {
        private static void CheckGuestAttempts(WorldState world,FactorySecurity security,FactoryPanel panel,RoomLayout room)
        {
            var guest=new ActorState {id="guest",player=true,connected=true,level=panel.level,health=100,
                Position=panel.area.center-Vector2.up*.55f,progression=new CharacterProgression()};
            var host=StateJson.Copy(guest);host.id="host";
            InteractionAttempt Attempt(ActorState player)
            {
                var hold=new TerminalHold();
                hold.Step(world,player,panel,0,true,true,false,0,out _);
                if(!hold.Step(world,player,panel,0,false,true,false,1,out double duration))
                    throw new InvalidOperationException("Не завершено удержание "+player.id);
                var writer=new Mirror.NetworkWriter();
                writer.Write(new PanelRequest {id=panel.id,interaction=new InteractionAttempt(world,player,0,duration)});
                var reader=new Mirror.NetworkReader(writer.ToArraySegment());
                var received=reader.Read<PanelRequest>();
                if(received.id!=panel.id || reader.Position!=writer.Position)throw new InvalidOperationException("Пакет панели");
                return received.interaction;
            }
            var a=Attempt(guest);var b=Attempt(host);
            if(!a.MatchesPanel(world,guest,panel,room) || !b.MatchesPanel(world,host,panel,room) || a.Current(world,host))
                throw new InvalidOperationException("Не совпадают участники удержания "+panel.id);
            var writer=new Mirror.NetworkWriter();
            writer.Write(new ContainerUnlockMessage {container="term3",interaction=a});
            var info=new Mirror.NetworkReader(writer.ToArraySegment()).Read<ContainerUnlockMessage>();
            if(!info.interaction.Current(world,guest) || info.interaction.heldSeconds!=a.heldSeconds)
                throw new InvalidOperationException("Пакет term3");
            var branch=world.branchId;world.branchId="fork";
            if(a.Current(world,guest) || info.interaction.Current(world,guest))throw new InvalidOperationException("Принята старая ветка");
            world.branchId=branch;
            guest.level="hub";
            if(a.Current(world,guest))throw new InvalidOperationException("Принята старая локация");
            guest.level=panel.level;
            var state=new PanelState();
            security.AttemptPanel(world,panel,state,guest,new System.Random(5));
            if(state.attempts!=1 || b.MatchesPanel(world,host,panel,room) || a.MatchesPanel(world,guest,panel,room))
                throw new InvalidOperationException("Повтор общей попытки "+panel.id);
            world.factoryPanels.Remove(panel.id);
            Debug.Log("Guest panel attempts PASS");
        }

        public static void Run()
        {
            Anatomy.Load();ActorTypes.Load();WeaponCatalog.Load();
            try
            {
                var world=new WorldState {seed=104,mechanismVersion=1};
                FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
                FactoryPreparation.CreateRegion(world,WorldFactories.Sewer);
                string level=WorldFactories.Stable;
                FactoryPreparation.CreateRegion(world,level);
                FactoryContentSources.Prepare(world,level);
                var source=FactoryContentSources.Require(world,level);
                var root=source.GetComponent<FactoryLevelRoot>();
                var terminal=root.Objects.First(p=>p.Source.Type=="remains:obj:term2" &&
                    p.Source.Params.TryGetValue("allact",out var action) && action=="open");
                var ids=root.Objects.Where(p=>p.Room==terminal.Room && p.Source.Type=="remains:obj:door4")
                    .Select(p=>p.Id).ToArray();
                var batch=RoomContentBatch.Read(source,level);
                RoomContentInstaller.Apply(world,batch);
                var control=world.mechanismButtons.First(b=>b.definition==FactoryMechanismAdapter.TerminalId);
                var platform=world.movingPlatforms.Single(p=>p.id==control.platformId);
                if(world.mechanismButtons.Count(b=>b.platformId==platform.id)!=2)
                    throw new InvalidOperationException("Оранжерея: нужны два пульта для "+platform.id);
                var old=StateJson.Copy(world);
                old.mechanismButtons.RemoveAll(b=>b.definition==FactoryMechanismAdapter.TerminalId);
                string patch=level+":"+FactoryMechanismAdapter.Patch;
                if(!old.contentPatches.Remove(patch+"-terminals"))throw new InvalidOperationException("Нет версии пультов "+patch);
                old.contentPatches.Add(patch);
                old.movingPlatforms.Single(p=>p.id==platform.id).revision++;
                string before=StateJson.ToJson(old.movingPlatforms);
                RoomContentInstaller.Apply(old,batch);
                RoomContentInstaller.Apply(old,batch);
                if(old.mechanismButtons.Count(b=>b.id==control.id)!=1 || StateJson.ToJson(old.movingPlatforms)!=before)
                    throw new InvalidOperationException("Оранжерея: обновление пультов изменило платформы "+platform.id);
                var security=FactoryContentSources.Security(world,level);
                var panel=security.Panel(terminal.Id);
                var fields=world.doors.Where(d=>ids.Contains(d.id)).ToArray();
                if(panel?.kind!=PanelKind.Data || !panel.RequiresHold || fields.Length!=2 ||
                    fields.Any(d=>!d.Blocks || !d.Locked || d.skillLock.difficulty!=7 || d.skillLock.kind!=LockSkillRules.Panel))
                    throw new InvalidOperationException("Стойло: не установлены оба поля терминала "+terminal.Id);
                CheckGuestAttempts(world,security,panel,root.Prepared.Physics);
                string others=StateJson.ToJson(world.doors.Where(d=>!ids.Contains(d.id)).ToList());
                security.ReadData(world,new ActorState(),terminal.Id);
                if(fields.Any(d=>d.Blocks || d.Locked || !d.open) ||
                    StateJson.ToJson(world.doors.Where(d=>!ids.Contains(d.id)).ToList())!=others)
                    throw new InvalidOperationException("Стойло: неверная группа полей "+terminal.Id);
                world.factoryPanels[terminal.Id]=new PanelState {resolved=true,attempts=1};
                world.doors.RemoveAll(d=>ids.Contains(d.id));
                world.contentPatches.Remove(batch.doors.patch);
                world.contentPatches.Add(level+":base:factory-generated:doors-v4");
                var saved=StateJson.Copy(world);
                FactoryContentSources.Clear();
                FactoryContentSources.Prepare(saved,level);
                var upgrade=RoomContentBatch.Read(FactoryContentSources.Require(saved,level),level);
                RoomContentInstaller.Apply(saved,upgrade);
                if(saved.doors.Count(d=>ids.Contains(d.id) && d.open && !d.Locked)!=2 ||
                    StateJson.ToJson(saved.doors.Where(d=>!ids.Contains(d.id)).ToList())!=others)
                    throw new InvalidOperationException("Стойло: изменились двери после обновления v4 "+terminal.Id);
                Debug.Log($"Терминал Стойла: PASS — {terminal.Id}, два поля, остальные двери сохранены, переход с v4.");
            }
            finally {FactoryContentSources.Clear();}
            FactoryDoorKindsChecks.Run();
        }
    }
}
