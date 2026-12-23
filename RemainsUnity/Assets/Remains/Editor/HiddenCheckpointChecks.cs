using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class HiddenCheckpointChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Скрытая точка кампании, "+detail);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            var map=RoomAuthoring.Load("hub",world).TravelPoints("hub",world).Single(p=>p.id=="original:hub:worldMap");
            foreach(string level in new[]{"pis","pis:back:1","thunder","grave"})
            {
                string region=WorldFactories.ParentLevel(level);
                if(level==region)FactoryPreparation.CreateRegion(world,level);
                LevelTimeMigration.Prepare(world,new[]{level});
                FactoryContentSources.Prepare(world,level);
                var view=FactoryLevelRoot.Create(world,level);
                var visuals=new TravelPointVisuals();
                try
                {
                    view.InstantiateRooms();
                    visuals.Bind(view.gameObject);
                    string[] codes=level switch
                    {
                        "pis"=>new[]{"YlRxNMllrwEyNd9P","nfrFB2KD6k7OnHTh","NUBRzKhlUVIY9dSO"},
                        "pis:back:1"=>new[]{"XIvCKlHjKuzvEFyv"},
                        "thunder"=>new[]{"G4LVPTIIy6KLZwpQ","ithpo6kLWQpBJSsL"},
                        _=>new[]{"dprtfHSNt9gOJFDV"}
                    };
                    var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
                    var batch=RoomContentBatch.Read(root.Authoring,level);
                    var physics=TravelLanding.Preview(world,level,root.Prepared.Physics,batch);
                    var points=batch.travelPoints;
                    var visitor=new ActorState {id="visitor:"+level,player=true,connected=true,level="hub",
                        health=100,progression=new CharacterProgression {manaHealthFraction=.5}};
                    var guest=visitor.Copy();
                    guest.id="guest:"+level;
                    var stations=codes.Select(code=>points.Single(p=>p.checkpointCode==code)).ToArray();
                    Check(root.Checkpoints.Count==codes.Length && view.Checkpoints.Count==codes.Length,level+" число зон");
                    if(level==region)Check(!TravelRules.RegionOnMap(world,map,region),level+" ранняя поездка");
                    if(level==region)world.campaign.conversations.Add(level switch
                    {
                        "pis"=>"alicornArmor","thunder"=>"dialFB4",_=>"dialFB9"
                    });
                    Check(TravelRules.RegionOnMap(world,map,region),level+" доступ по карте");
                    TravelPoint Arrival(ActorState player)=>CampaignReturns.Arrival(world,player,map,level,points);
                    Check(Arrival(visitor)==null,level+" первый вход");
                    if(level=="thunder")
                    {
                        visitor.level=level;visitor.Position=stations[0].Arrival;
                        Check(!CampaignCheckpoints.Select(world,visitor,stations[0],false),"палуба до победы");
                        visitor.level="hub";
                        world.campaign.conversations.Add("dialFB5");
                        Check(Arrival(visitor)?.Arrival==FactoryArrival.BoardingPoint(world).Arrival,"нет точки высадки");
                    }
                    // The grave checkpoint also starts the timed meeting after the fall.
                    if(level==GraveOpening.Level)
                    {
                        world.campaign.objectives.Add(CampaignStorm.Battle,new(){1,2,3,4});
                        world.actors.Add(visitor);
                    }
                    int count=0;
                    foreach(var station in stations)
                    {
                        var marker=view.Checkpoints.Single(kv=>kv.Value.id==station.id).Key;
                        Check(station.hiddenCheckpoint && station.requiresOverlap && station.kind==TravelPointKind.Checkpoint &&
                            !visuals.Find(station.id) && view.ObjectArtwork(marker)?.Any(r=>r.enabled)!=true,
                            "показан скрытый объект "+station.id);
                        visitor.level=level;
                        visitor.Position=station.Arrival;
                        Check(FactoryContentSources.EnterCampaignArea(world,visitor,levelTime:0) &&
                            CampaignCheckpoints.Current(world.campaign,visitor.id,region)==station.checkpointCode,
                            "касание "+station.id);
                        count++;
                        Check(visitor.progression.experience==count*300 &&
                            Mathf.Approximately(ManaHealth.Current(visitor.progression),200+count*50),"награда "+station.id);
                        world.campaign=StateJson.Copy(world.campaign);
                        world.campaign.Validate();
                        visitor.level="hub";
                        Check(CampaignCheckpoints.MapLayer(world.campaign,visitor,map,region)==level &&
                            Arrival(visitor)==station && CampaignCheckpoints.Current(world.campaign,guest.id,region)==null,
                            "выбор после загрузки "+station.id);
                        if(level=="thunder")Check(Arrival(guest)?.Arrival==FactoryArrival.BoardingPoint(world).Arrival,
                            "у гостя изменилась высадка");
                        string error=TravelPoint.LandingRejection(physics,Anatomy.Movement(visitor),station);
                        Check(error==null,$"прибытие {level} {station.id} {station.Arrival} {error}");
                        TravelRules.Apply(visitor,level,physics,station);
                        Check(visitor.Position==station.Arrival && !station.Interactable(world,visitor,physics) &&
                            !CampaignCheckpoints.Select(world,visitor,station,false),"повтор "+station.id);
                    }
                    var first=stations[0];
                    visitor.Position=first.Arrival;
                    FactoryContentSources.EnterCampaignArea(world,visitor,levelTime:1d/60);
                    if(level==GraveOpening.Level)
                        Check(GraveOpening.Active(world.campaign,visitor) is {tick:0,started:0} opening &&
                            opening.visitor==visitor.id,"сцена у контрольной точки после загрузки");
                    Check(!first.CanSelect(world,visitor) && !CampaignCheckpoints.Select(world,visitor,first,true) &&
                        TravelRules.Rejection(visitor,level,level,visitor.generation,visitor.lifecycleSequence,false,first,world)!=null &&
                        CampaignCheckpoints.Current(world.campaign,visitor.id,level)==stations[^1].checkpointCode &&
                        visitor.progression.experience==count*300,"возврат к первой зоне "+level);
                    Debug.Log($"HiddenCheckpointChecks PASS {level}, зон {count}, награда, невидимость, запрет ручного выбора и прибытие.");
                }
                finally
                {
                    visuals.Clear();
                    UnityEngine.Object.DestroyImmediate(view.gameObject);
                    FactoryContentSources.Discard(world,level);
                }
            }
        }
    }
}
