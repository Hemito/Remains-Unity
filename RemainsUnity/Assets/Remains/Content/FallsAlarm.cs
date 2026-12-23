using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // One surfAR2 per world. Only the server observes contacts and deploys this roster.
    internal sealed class FallsAlarm
    {
        internal const string Trigger="surfAR2";
        const string Level=CampaignCaptives.Level;
        readonly Rect area,room;
        readonly RoomAlarmRoster roster;
        internal int Capacity=>roster.Capacity;

        internal FallsAlarm(WorldState world,FactoryLevelRoot root)
        {
            var trigger=root.Objects.Single(p=>p.Source.Id==Trigger);
            var options=trigger.Room.Template.Options;
            var actions=trigger.Source.Extra?.Items.Select(s=>XElement.Parse(s.Text))
                .SingleOrDefault(node=>node.Name=="scr")?.Elements("s").ToArray();
            if(actions is not {Length:2} || (string)actions[0].Attribute("act")!="alarm" ||
                (string)actions[1].Attribute("act")!="off" || (string)actions[1].Attribute("targ")!="this" ||
                !options.TryGetValue("entip",out var faction) || faction!="3" || options.ContainsKey("spawn") ||
                !options.TryGetValue("kolspawn",out var count) || count!="5")
                throw new FormatException("Неизвестный сценарий тревоги или состав подкрепления "+trigger.Id);
            area=CampaignAreas.AreaBounds(trigger);
            room=root.Prepared.Physics.BoundsAt(trigger.Position);
            var marker=root.Objects.Single(p=>p.Room==trigger.Room && p.Source.Type=="remains:obj:enspawn");
            roster=new RoomAlarmRoster(world,root,trigger,new[]{marker},"slaver",5,Trigger);
        }

        internal bool Step(WorldState world,IReadOnlyList<ActorState> players,double now)
        {
            var state=world.campaign;
            if(state.fallsAlarm==null)
            {
                if(state.fallsGateBypassed)return false;
                for(int i=0;i<players.Count;i++)
                {
                    var p=players[i];
                    if(!p.connected || p.level!=Level || p.down || p.health<=0 || !CampaignAreas.InArea(p,area))continue;
                    state.fallsAlarm=new FallsAlarmState {started=now,left=room.xMin,right=room.xMax,bottom=room.yMin,top=room.yMax};
                    return true;
                }
                return false;
            }
            return roster.Step(world,state.fallsAlarm.started,now);
        }
    }
}
