using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.Serialization;

namespace Remains.Content
{
    public static class DoorContentInstaller
    {
        public static void RestoreUnusedSkillLocks(WorldState world,IEnumerable<DoorLayout> layouts,Action preserveSource)
        {
            var changes=new List<(DoorState door,DoorSkillLock skillLock,bool signal,string campaignKey)>();
            foreach(var layout in layouts)
            {
                if(layout==null) continue;
                foreach(var authored in layout.doors)
                {
                    bool signal=authored.switchLocked && world.trials?.ContainsKey(authored.level)==true;
                    if(!authored.Locked && !signal)continue;
                    if(world.trials?.TryGetValue(authored.level,out var trial)==true && trial.completed)continue;
                    var saved=world.FindDoor(authored.id);
                    if(saved==null || saved.skillLock!=null || saved.revision!=0 || saved.open || !saved.CanInteract) continue;
                    if(saved.level!=authored.level || saved.definition!=authored.definition || saved.Bounds!=authored.Bounds)
                    {
                        UnityEngine.Debug.LogWarning($"Замок не установлен: исходная дверь отличается от сохранённой, world={world.worldId}, door={saved.id}.");
                        continue;
                    }
                    authored.Validate();
                    changes.Add((saved,authored.Locked?StateJson.Copy(authored.skillLock):null,signal,authored.campaignKey));
                }
            }
            if(changes.Count==0) return;
            if(world.revision==long.MaxValue) throw new InvalidOperationException("Исчерпан счётчик мира при восстановлении замков дверей.");
            preserveSource?.Invoke();
            foreach(var change in changes)
            {
                change.door.skillLock=change.skillLock;
                change.door.switchLocked=change.signal;
                if(change.signal)change.door.campaignKey=change.campaignKey;
                change.door.revision++;
                WorldChanges.Mark(world,change.door);
            }
            world.revision++;
        }

        public static bool NeedsInstall(WorldState world,DoorLayout layout)=>layout!=null && !world.contentPatches.Contains(layout.patch);
        public static bool Apply(WorldState world,DoorLayout layout)
        {
            if(world==null || layout==null || string.IsNullOrWhiteSpace(layout.patch) || string.IsNullOrWhiteSpace(layout.level) || layout.doors==null)
                throw new InvalidOperationException("Неполная расстановка дверей.");
            if(!NeedsInstall(world,layout)) return false;
            layout=StateJson.Copy(layout);
            var selected=ContentExpansionRules.SelectedIds(world,layout.patch,layout.level,layout.expansion,layout.doors.Select(d=>d?.id));
            if(selected!=null) layout.doors=layout.doors.Where(d=>selected.Contains(d.id)).ToArray();
            ContentEntityIds.Preflight(world,layout.doors.Select(d=>new ContentEntityIdentity(ContentEntityKind.Door,d?.id)),layout.patch);
            var additions=new List<DoorState>();
            foreach(var door in layout.doors)
            {
                if(door==null) throw new InvalidOperationException("Пустая дверь в расстановке "+layout.patch);
                door.Validate();
                if(door.level!=layout.level) throw new InvalidOperationException("Неверный уровень двери: "+door.id);
                var existing=world.doors.FindAll(d=>d.id==door.id);
                if(existing.Count==1)
                {
                    var saved=existing[0];saved.Validate();
                    if(saved.definition!=door.definition || saved.level!=door.level || saved.x!=door.x || saved.y!=door.y ||
                        saved.width!=door.width || saved.height!=door.height || saved.surfaceTexture!=door.surfaceTexture)
                        throw new InvalidOperationException("Изменена расстановка сохранённой двери; нужна явная миграция: "+door.id);
                    continue; // Preserve open, revision and mod-owned data.
                }
                additions.Add(StateJson.FromJson<DoorState>(StateJson.ToJson(door)));
            }
            if(world.revision==long.MaxValue) throw new InvalidOperationException("Исчерпан счётчик мира при установке дверей.");
            world.doors.AddRange(additions);world.contentPatches.Add(layout.patch);world.revision++;
            return true;
        }
    }
}
