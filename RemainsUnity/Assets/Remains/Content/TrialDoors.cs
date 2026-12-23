using System;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    public static class TrialDoors
    {
        public const string Entrance="Content/TrialEntrance";
        public const string Return="Content/TrialReturn";

        public static void Install(FactoryLevelRoot root,FactoryPlacedObject arrival,bool campaign)
        {
            var prepared=root.Prepared;
            foreach(var interior in prepared.Interiors.Rooms)
                if(interior.ParentLevel==prepared.Level && prepared.Interiors.OneWayArrival(interior.Level,out var door))
                {
                    var marker=System.Linq.Enumerable.Single(root.Objects,p=>p.Source==door && p.Room.Cell==interior.Entrance);
                    AddPassage(root,marker,prepared.Level+":onward",interior.Level);
                }
            if(prepared.Level==CampaignFinal.Shelter || prepared.Level=="pis" || prepared.Level==CampaignFinal.Reactor)
            {
                var (key,value,destination)=prepared.Level switch
                {
                    CampaignFinal.Shelter=>("scr","stablePi4","pis"),
                    "pis"=>("npc","calam6","thunder"),
                    CampaignFinal.Reactor=>("scr","lp_fall","grave"),
                    _=>throw new InvalidOperationException(prepared.Level)
                };
                var marker=System.Linq.Enumerable.Single(root.Objects,p=>p.Source.Params.TryGetValue(key,out var name) && name==value);
                AddPassage(root,marker,prepared.Level+":onward",destination);
            }
            if(prepared.Level=="post")
            {
                var patrolExit=System.Linq.Enumerable.Single(root.Objects,p=>p.Source.Params.TryGetValue("scr",out string script) && script=="postStory3");
                AddPassage(root,patrolExit,"post:onward","encl");
            }
            if(prepared.Level=="raiders")
            {
                var terminal=System.Linq.Enumerable.Single(root.Objects,p=>p.Source.Type=="remains:obj:term" &&
                    p.Source.Params.TryGetValue("scr",out string script) && script=="stableStory");
                AddPassage(root,terminal,CampaignRoute.Terminal,WorldFactories.Stable,CampaignInteraction.Duration(terminal));
            }
            if(WorldFactories.IsExitRoom(prepared.Level))
            {
                var prefabExit=Load(Return);
                Add(root,prefabExit,arrival,prepared.Level,true);
                var onward=System.Linq.Enumerable.Single(root.Objects,p=>p.Source.Type=="remains:obj:exit");
                if(campaign && WorldFactories.ExitPassage(prepared.Level) is string story)
                {
                    // Authored gotoland areas are separate from the repeat exit.
                    string source=story switch
                    {
                        "nio"=>"PEmVZ65yh4SeNxEy","raiders"=>"N4cPaWS6MhQJ3t14","core"=>"nZGp1NrLmSKJS6Wu",
                        "mtn"=>"rOOknAkdko233X71","minst"=>"5FHZRmaI9zQOIFgh","comm"=>"kvXiHvpYrLo27DCp",
                        _=>throw new InvalidOperationException("Не задана зона перехода "+story)
                    };
                    var area=System.Linq.Enumerable.Single(root.Objects,p=>p.Source.Id==source && p.Source.Type=="remains:obj:area");
                    AddPassage(root,area,area.Id,story);
                }
                if(campaign && WorldFactories.IsPlantExit(prepared.Level) && !WorldFactories.IsResearchExit(prepared.Level))
                {
                    Add(root,prefabExit,onward,WorldFactories.ResearchExit(prepared.Level),false);
                    return;
                }
                var destination=WorldFactories.ExitDestination(prepared.Level,campaign);
                if(destination==null)return;
                var door=UnityEngine.Object.Instantiate(prefabExit,root.transform,false);
                door.transform.localPosition=onward.Position;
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

        private static void AddPassage(FactoryLevelRoot root,FactoryPlacedObject marker,string id,string destination,double holdSeconds=0)
        {
            var point=UnityEngine.Object.Instantiate(Load(Return),root.transform,false);
            point.transform.localPosition=marker.Position;
            point.GetComponent<SpriteRenderer>().enabled=false;
            var size=Vector2.one*(float)marker.Room.Template.Cell;
            point.Configure(id,TravelPointKind.Exit,"На выход",destination,null,size,marker.Position,holdSeconds:holdSeconds);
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
                back?(CampArena.IsLevel(level)?"hub":WorldFactories.InteriorParent(level)):level,back?entry:exit,
                door.GetComponent<SpriteRenderer>().sprite.bounds.size,landing,trialId);
        }
    }
}
