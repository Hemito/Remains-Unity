using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignBarrierChecks
    {
        const string Room=CampaignProgress.CommandPost+":0,0:";
        internal const string Armor=Room+"3Qv1No8nX0EA2RJL";
        internal const string Field=Room+"XyHaMWZZuPcnGZxq";
        internal const string Terminal=Room+"7rAFLxzhZyitljAX";

        internal static void CheckTerminal(WorldState world,DoorState[] fields,string sourceId,int count)
        {
            var security=FactoryContentSources.Security(world,fields.First().level);
            var panel=security.Panels.Single(p=>p.id.EndsWith(":"+sourceId,System.StringComparison.Ordinal));
            var id=panel.id;
            var active=fields.Where(f=>f.Blocks && f.CanInteract).ToArray();
            if(panel.kind!=PanelKind.Locks || active.Length!=count ||
                active.Any(f=>!f.Locked || f.skillLock.kind!=LockSkillRules.Panel))
                throw new System.InvalidOperationException($"Поля у {id}, тип {panel.kind}, ожидалось {count}, получено {active.Length}, {string.Join(", ",active.Select(f=>$"{f.id} {f.skillLock?.kind} {f.Locked}"))}.");
            // A prior manual hack makes the next terminal command close that field.
            var copy=new WorldState {doors=fields.Select(f=>StateJson.Copy(f)).ToList()};
            var first=copy.FindDoor(active.First().id);
            DoorOperations.ReleaseLock(first,true);
            security.Unlock(copy,id);
            foreach(var field in fields)
            {
                var result=copy.FindDoor(field.id);
                if(active.Contains(field) ? result.Locked || result.Blocks!=(result==first) :
                    result.revision!=field.revision || result.open!=field.open || result.Locked!=field.Locked)
                    throw new System.InvalidOperationException($"Команда {id} неверно изменила поле {field.id}.");
            }
        }

        internal static void CheckCommandPost(WorldState source)
        {
            var player=new ActorState {id="post-walker",level=CampaignProgress.CommandPost,player=true,connected=true,
                health=100,progression=new CharacterProgression()};
            using var route=new CampaignWalk(source,player);
            var world=route.world;
            var actor=route.walker;
            var security=FactoryContentSources.Security(world,actor.level);
            var panel=security.Panel(Terminal);
            var gate=world.FindDoor(Field);
            var armor=world.FindDoor(Armor);
            route.Check(panel is {kind:PanelKind.Locks} && armor is {Blocks:true,definition:"basedoor"} &&
                gate is {Blocks:true,Locked:true,definition:"door4"} && gate.integrity.health==5000 &&
                gate.skillLock.kind==LockSkillRules.Panel && gate.skillLock.difficulty is >=3 and <=7,
                "Преграды командного поста");
            var manual=StateJson.Copy(gate);
            DoorOperations.ReleaseLock(manual,true);
            var ordinary=StateJson.Copy(armor);
            DoorOperations.ReleaseLock(ordinary,true);
            route.Check(!manual.Blocks && !manual.Locked && ordinary.Blocks && !ordinary.Locked,"Ручной взлом");

            actor.Position=new Vector2(panel.area.center.x,gate.y);
            route.Move(Vector2.right,40);
            route.Check(actor.x<gate.x && actor.x>gate.x-1 && panel.Available(world,actor,route.room),
                "Подход к терминалу у закрытого поля");
            actor.progression.skills["science"]=20;
            route.Check(security.AttemptPanel(world,panel,new PanelState(),actor,new System.Random(1))==FactoryPanel.Result.Success,
                "Взлом терминала командного поста");
            security.Unlock(world,panel.id);
            route.Check(!gate.Blocks && !gate.Locked && armor.Blocks && !armor.Locked && armor.alarmLevel==0,
                "Команда hack_lock в командном посту");
            route.Refresh();
            route.Move(Vector2.right,60);
            route.Check(actor.x>gate.x+gate.width,"Проход через отключённое поле");
            Debug.Log($"Командный пост: проход через {Field} до {actor.Position}, Наука 20.");
        }
    }
}
