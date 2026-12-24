using UnityEngine;

namespace Remains.Domain
{
    public static class CharacterPlacement
    {
        // Только для первого входа персонажа. Позиции уже существующих тел
        // сохраняются при переподключении, даже если хозяин сменился.
        internal static void SpawnInTraining(WorldState world,ActorState actor,string level,RoomLayout room)
        {
            TravelRules.Apply(actor,level,room);
            Separate(world,actor,room,world.actors,3,preferLeft:false,preview:true);
            TunnelFlashlight.Place(world.campaign,actor);
        }

        // Only on entry. Keep the original marker if available and never move existing bodies.
        internal static void Separate(WorldState world,ActorState actor,RoomLayout room,
            System.Collections.Generic.IReadOnlyList<ActorState> players,float spacing,bool preferLeft,bool preview)
        {
            string level=actor.level;
            var origin=actor.Position;
            var hull=Anatomy.Movement(actor);
            // На старте обучения оставляем до трёх метров между центрами. На узком
            // уступе выбираем наибольший доступный зазор на том же полу.
            const float stride=.1f;
            const int steps=60;
            var nearby=new System.Collections.Generic.List<ActorState>();
            foreach(var a in players)
                if(a.player && a.level==level && a.id!=actor.id &&
                    Mathf.Abs(a.x-origin.x)<steps*stride+spacing &&
                    a.y<origin.y+hull.height && a.y+Anatomy.Movement(a).height>origin.y)nearby.Add(a);
            if(nearby.Count==0)return;
            float Distance(float x)
            {
                float distance=spacing;
                foreach(var other in nearby)distance=Mathf.Min(distance,Mathf.Abs(other.x-x));
                return distance;
            }
            float best=Distance(origin.x);
            if(best>=spacing)return;
            var floor=preview?Content.TravelLanding.Preview(world,level,room):room;
            var bounds=floor.BoundsAt(origin);
            bool airborne=floor.IsOpenSkyAt(origin);
            bool left=true,right=true;
            void TryStep(int offset,ref bool available)
            {
                if(!available)return;
                var point=origin+Vector2.right*(stride*offset);
                available=point.x-hull.width*.5f>=bounds.xMin && point.x+hull.width*.5f<=bounds.xMax &&
                    ActorTerrainMotion.IsClear(floor,hull,point) &&
                    (airborne ? floor.IsOpenSkyAt(point) && point.y+hull.height<=bounds.yMax :
                        RoomSupport.IsSupported(floor,point) && ActorTerrainMotion.SupportedByStaticSurface(floor,hull,point));
                if(!available)return;
                float distance=Distance(point.x);
                if(distance<=best+.001f)return;
                best=distance;
                actor.Position=point;
            }
            for(int i=1;i<=steps && (left || right) && best<spacing-.001f;i++)
            {
                if(preferLeft)TryStep(-i,ref left);
                TryStep(i,ref right);
                if(!preferLeft)TryStep(-i,ref left);
            }
            if(best<.001f)
                Debug.LogWarning($"Нет места рядом с точкой входа, оставлена исходная позиция. Мир {world.worldId}, уровень {level}, игрок {actor.id}, вход {origin}, соседей {nearby.Count}.");
        }

        // On first entry and after a group defeat use the same landing rule as campaign transfers.
        internal static void SeparateInHub(WorldState world,ActorState actor,RoomLayout room,
            System.Collections.Generic.IReadOnlyList<ActorState> occupants)
        {
            actor.climbing=actor.crouched=actor.flightActive=false;
            Separate(world,actor,room,occupants,2,preferLeft:false,preview:false);
        }

        public static Vector2 HubPosition(int slot)
        {
            var room=RoomLayout.Load("hub");
            return new Vector2(room.spawnX+slot*0.6f,room.spawnY);
        }
        public static void SpawnInHub(ActorState actor,int slot=0)
        {
            CampaignSuit.Transfer(actor,"hub");
            actor.level="hub";
            actor.Position=HubPosition(slot);
            actor.vx=actor.vy=0;
            actor.climbing=false;ActorPose.Select(actor,"idle");
        }
    }
}
