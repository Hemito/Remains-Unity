using System;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    public static class TrialDoors
    {
        public const string Entrance="Content/TrialEntrance";
        public const string Return="Content/TrialReturn";

        public static void Install(FactoryLevelRoot root,FactoryPlacedObject arrival)
        {
            var prepared=root.Prepared;
            if(WorldFactories.IsExitRoom(prepared.Level))
            {
                var prefabExit=Load(Return);
                Add(root,prefabExit,arrival,prepared.Level,true);
                var onward=System.Linq.Enumerable.Single(root.Objects,p=>p.Source.Type=="remains:obj:exit");
                var door=UnityEngine.Object.Instantiate(prefabExit,root.transform,false);
                door.transform.localPosition=onward.Position;
                var destination=WorldFactories.NextRegion(WorldFactories.ParentLevel(prepared.Level));
                door.Configure(onward.Id,TravelPointKind.Exit,"На выход",destination,
                    destination=="hub"?"original:hub:worldMap":null,door.GetComponent<SpriteRenderer>().sprite.bounds.size,onward.Position);
                return;
            }
            if(prepared.Trial!=null)
            {
                var back=Load(Return);
                Add(root,back,arrival,prepared.Level,true);
                foreach(var marker in root.Objects)
                {
                    if(marker.Source.Type!="remains:obj:doorout")continue;
                    var finish=UnityEngine.Object.Instantiate(back,root.transform,false);
                    finish.transform.localPosition=marker.Position;
                    var image=finish.GetComponent<SpriteRenderer>();
                    image.enabled=false;
                    finish.Configure(marker.Id,TravelPointKind.TrialFinish,"На выход",WorldFactories.ParentLevel(prepared.Level),
                        prepared.Level+":entrance",image.sprite.bounds.size,marker.Position);
                }
                return;
            }
            FactoryLifts.Place(root);
            RoomTravelPointAuthoring prefab=null;
            foreach(var role in root.RolePoints)
            {
                string target=role.Cell.TrialId!=null?RoomTrialCatalog.Level(prepared.Level,role.Cell):
                    WorldFactories.ExitRoom(prepared.Level,prepared.Grid.Layout,role.Cell);
                if(target==null)continue;
                prefab??=Load(Entrance);
                Add(root,prefab,role.Marker,target,false,role.Cell.TrialId);
            }
        }

        internal static RoomTravelPointAuthoring Load(string key)
        {
            var asset=GameAssets.Load<GameObject>(key);
            if(!asset || !asset.TryGetComponent<RoomTravelPointAuthoring>(out var point) ||
                !asset.TryGetComponent<SpriteRenderer>(out var image) || !image.sprite)
                throw new InvalidOperationException("Не настроена дверь испытания "+key);
            return point;
        }

        static void Add(FactoryLevelRoot root,RoomTravelPointAuthoring prefab,FactoryPlacedObject marker,string level,bool back,string trialId=null)
        {
            string entry=level+":entrance",exit=level+":return";
            var door=UnityEngine.Object.Instantiate(prefab,root.transform,false);
            door.transform.localPosition=marker.Position;
            var physics=root.Prepared.Physics;
            Vector2 landing=back?new Vector2(physics.spawnX,physics.spawnY):FactoryArrival.InteriorLanding(physics,marker);
            door.Configure(back?exit:entry,TravelPointKind.Interior,back?"На выход":"Открыть дверь",
                back?WorldFactories.ParentLevel(level):level,back?entry:exit,
                door.GetComponent<SpriteRenderer>().sprite.bounds.size,landing,trialId);
        }
    }
}
