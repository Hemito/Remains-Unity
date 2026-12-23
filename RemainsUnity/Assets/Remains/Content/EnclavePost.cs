using System;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // GameData.postStory1 и независимая граница проникновения из rooms_post.xml.
    internal sealed class EnclavePost
    {
        readonly RoomAlarmRoster roster;
        readonly Rect room;
        internal int Capacity=>roster.Capacity;

        internal static Rect Boundary(FactoryLevelRoot root)
        {
            var point=root.Objects.Single(p=>p.Source.Code=="hmPYZ0YZbshfolGX" && p.Source.Type=="remains:obj:area");
            var steps=point.Source.Extra?.Items.Select(s=>XElement.Parse(s.Text))
                .SingleOrDefault(node=>node.Name=="scr")?.Elements("s").ToArray();
            if(steps is not {Length:2} || steps.Any(s=>(string)s.Attribute("act")!="fraction" || (string)s.Attribute("val")!="4") ||
                (string)steps[0].Attribute("targ")!="postE2" || (string)steps[1].Attribute("targ")!="postE1")
                throw new FormatException("Неизвестный сценарий внутренней зоны поста "+point.Id);
            return CampaignAreas.AreaBounds(point);
        }

        internal EnclavePost(WorldState world,FactoryLevelRoot root)
        {
            var trigger=root.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out string id) && id=="postStory1");
            var markers=root.Objects.Where(p=>p.Room==trigger.Room && p.Source.Type=="remains:obj:enspawn").ToArray();
            var options=trigger.Room.Template.Options;
            if(markers.Length!=3 || !options.TryGetValue("spawn",out var family) || family!="encl" ||
                !options.TryGetValue("kolspawn",out var limit) || limit!="3")
                throw new FormatException("Изменились состав или точки подкрепления поста "+trigger.Id);
            room=root.Prepared.Physics.BoundsAt(trigger.Position);
            roster=new RoomAlarmRoster(world,root,trigger,markers,family,3,"postStory1");
        }

        internal bool Step(WorldState world,double now)
        {
            var post=world.campaign.post;
            if(post==null)return false;
            if(post.dialogueEnded is not double at)return post.AdvanceIntro(world.campaign,now);
            if(now<at+EnclavePostState.LowerDelay)return false;
            bool changed=post.hostile<2 && EnclavePostState.Provoke(world,now>=at+EnclavePostState.UpperDelay?2:1);
            double started=at+EnclavePostState.AlarmDelay;
            if(now<started)return changed;
            if(post.alarm==null)
            {
                post.alarm=new RoomAlarmState {started=started,left=room.xMin,right=room.xMax,bottom=room.yMin,top=room.yMax};
                changed=true;
            }
            return roster.Step(world,started,now) || changed;
        }
    }
}
