using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class SurfaceRescueChecks
    {
        internal static SurfaceEncounter Fight(CampaignWalk route)
        {
            var world=route.world;
            var rescue=FactoryContentSources.Rescue(world);
            var room=route.room;
            var story=world.campaign;
            var panel=FactoryContentSources.Security(world,"surf").Panel(rescue.Id);
            var visitor=route.walker.Copy();
            visitor.Position=rescue.Ground;
            route.Check(rescue.Nearby(route.walker) && panel!=null &&
                !panel.BeginConversation(world,visitor,room) && CampaignProgress.Pending(story,"surf")==null,
                "Начало боя "+rescue.Id+" "+rescue.Ground);
            var actors=world.actors.Where(a=>a.level=="surf").ToList();
            var enemies=actors.Where(a=>a.id.StartsWith("surf:12,0:",System.StringComparison.Ordinal)).ToArray();
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            int hits=0;
            bool Shoot(AttackEvent shot)
            {
                var weapon=WeaponCatalog.Get(shot.weapon);
                var path=ProjectileLaunch.Create(shot,weapon).Path();
                while(!path.Finished)
                    path.Advance(1f/60,(start,end)=>
                    {
                        shot.originX=start.x;shot.originY=start.y;shot.endX=end.x;shot.endY=end.y;
                        float? terrain=weapon.stopAtTerrain?ShotObstacles.FirstContact(room,start,end):null;
                        var contacts=AttackContacts.Capture(actors,shot,false,weapon.stopAtFirstActor,terrain??float.PositiveInfinity);
                        foreach(var contact in contacts)
                        {
                            var victim=world.Find(contact.id);
                            route.Check(enemies.Contains(victim),"Посторонняя цель "+contact.id);
                            if(receiver.Apply(victim,shot,true))hits++;
                            if(weapon.stopAtFirstActor)return 0f;
                        }
                        return terrain;
                    });
                return true;
            }
            var random=Random.state;
            try
            {
                Random.InitState(104);
                for(int t=0;t<3600 && !story.rescue.landed;t++)
                {
                    if(rescue.Step(world,room,t/30d,"shooter",Shoot) && !story.rescue.landed)
                    {
                        story.rescue=StateJson.Copy(story.rescue);
                        story.rescue.Validate(story);
                        route.Check(!panel.Available(world,visitor,room) && story.rescue.Fall(t/30d+1) is >2 and <3,
                            "Спуск Каламити");
                    }
                    if(t!=0)continue;
                    story.rescue=StateJson.Copy(story.rescue);
                    story.rescue.Validate(story);
                    route.Check(story.rescue.shots==1 && !rescue.Step(world,room,0,"shooter",Shoot) &&
                        story.rescue.shots==1,"Повторный выстрел после загрузки");
                }
            }
            finally{Random.state=random;}
            route.Check(story.rescue.landed && hits>=6 && enemies.Length==6 && enemies.All(a=>a.down),
                $"Посадка, выстрелов {story.rescue.shots}, попаданий {hits}, цель {story.rescue.target}, "+
                string.Join(",",enemies.Select(e=>e.id+"="+e.health)));
            Debug.Log($"SurfaceRescueChecks PASS shots={story.rescue.shots} hits={hits} air={rescue.Air} ground={rescue.Ground}");
            return rescue;
        }
    }
}
