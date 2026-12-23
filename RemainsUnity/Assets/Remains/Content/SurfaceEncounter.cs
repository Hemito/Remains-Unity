using System;
using System.Linq;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // GameData.surfStory, UnitNPC.findCel and control. The server owns this encounter.
    internal sealed class SurfaceEncounter
    {
        public readonly string Id;
        public readonly Vector2 Air,Ground;
        public readonly Rect Contact;
        readonly string[] squad;
        readonly Rect bounds;
        readonly WeaponDefinition rifle;
        public SurfaceEncounter(FactoryLevelRoot root)
        {
            var marker=root.Objects.Single(p=>p.Source.Id=="surfCalam");
            Id=marker.Id;
            var room=marker.Room;
            var template=room.Template;
            var cell=(float)template.Cell;
            var offset=root.Offset(room);
            if(!marker.Source.Params.TryGetValue("npc",out var npc) || npc!="calam" ||
                template.Width!=48 || template.Height!=25)
                throw new FormatException("Неизвестная сцена встречи с Каламити "+Id);
            // fly 40:7. UnitNPC.command adds one tile along X. Resolve the landing from the terrain below that position.
            Air=offset+new Vector2(room.Cell.Mirror?template.Width-41:41,template.Height-7)*cell;
            var solid=template.Layers[RoomLayers.Solid];
            int row=Array.FindIndex(solid,7,line=>line[40]!=RoomFile.Empty || line[41]!=RoomFile.Empty);
            if(row<=7)throw new FormatException("Нет места для посадки Каламити "+Id);
            Ground=new Vector2(Air.x,offset.y+(template.Height-row)*cell);
            Contact=new Rect(Ground.x-cell,Ground.y,2*cell,2*cell);
            bounds=new Rect(offset,new Vector2(template.Width,template.Height)*cell);
            squad=root.Objects.Where(p=>p.Room==room && p.Source.Type=="remains:obj:raider").Select(p=>p.Id).ToArray();
            rifle=WeaponCatalog.Get(OriginalWeaponIds.Runtime("sniper",0));
            if(squad.Length==0 || rifle.magazineSize<=0 || rifle.cooldown<=0 || rifle.projectileSpeed<=0)
                throw new FormatException("Неверные данные стрелка "+Id);
        }

        public bool Nearby(ActorState player)=>player.level=="surf" && player.connected && !player.down &&
            player.health>0 && bounds.Contains(player.Position);

        // Only inspect the six indexed placements, and only when ready to shoot.
        public bool Step(WorldState world,RoomLayout room,double now,string owner,Func<AttackEvent,bool> launch)
        {
            var state=world.campaign?.rescue;
            if(state==null || state.landed || now<state.nextShot || string.IsNullOrEmpty(owner))return false;
            if(state.descentAt.HasValue)
            {
                if(state.Fall(now)<Air.y-Ground.y)return false;
                state.landed=true;
                return true;
            }
            var origin=Air+Vector2.up*.8f;
            bool Visible(ActorState enemy)=>enemy is {player:false,level:"surf",down:false,health:>0} &&
                bounds.Contains(enemy.Position) && !ActorPresence.Hidden(enemy) &&
                RoomVisibility.Clear(room,origin,Aim(enemy));
            ActorState target=null;
            foreach(string id in squad)
            {
                if(target!=null && id!=state.target)continue;
                var enemy=world.Find(id);
                if(Visible(enemy))target=enemy;
            }
            if(target==null)
            {
                state.target=null;
                state.descentAt=now;
                state.nextShot=now+((Air.y-Ground.y)*50+10)/150d;
                return true;
            }
            var aim=Aim(target);
            int next=checked(state.shots+1);
            var shot=new AttackEvent {id=$"rescue:{Id}:{next}",attacker=Id,level="surf",
                sourceOwner=owner,weapon=rifle.id,originX=origin.x,originY=origin.y,endX=aim.x,endY=aim.y};
            ProjectileLaunch.PrepareOwnerLaunch(shot,rifle,UnityEngine.Random.value,UnityEngine.Random.value);
            if(!launch(shot))throw new InvalidOperationException("Повтор выстрела Каламити "+shot.id);
            state.target=target.id;
            state.shots=next;
            state.nextShot=now+rifle.cooldown+(next%rifle.magazineSize==0?rifle.reloadSeconds:0);
            return false;
        }
        static Vector2 Aim(ActorState actor)=>actor.Position+Vector2.up*(Anatomy.Movement(actor).height*.55f);
    }
}
