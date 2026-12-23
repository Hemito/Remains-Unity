using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using Remains.Persistence;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CheckpointChecks
    {
        public static void Run(WorldState world,FactoryLevelRoot root)
        {
            CheckpointSignalChecks.Run(root);
            string level=root.Prepared.Level;
            var stations=root.Checkpoints.Values.ToArray();
            int expected=level switch
            {
                "begin" or "surf"=>4,"nio" or "comm"=>2,"raiders"=>5,"core"=>3,"garages" or "post"=>1,
                "hql"=>3,"hql:back:1"=>1,"mtn" or "minst"=>4,"workshop"=>7,"art"=>11,
                _=>throw new InvalidOperationException("Неожиданный уровень "+level)
            };
            void Check(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException($"Контрольная точка {level}, {detail}.");
            }
            var visitor=new ActorState {id="visitor",player=true,connected=true,health=100,level=level};
            var guest=visitor.Copy();
            guest.id="guest";
            var map=RoomAuthoring.Load("hub",world).TravelPoints("hub",world).Single(p=>p.id=="original:hub:worldMap");
            var points=root.Authoring.TravelPoints(level,world);
            Check(stations.Length==expected && points.Count(p=>p.kind==TravelPointKind.Checkpoint)==expected,"число станций");
            if(WorldFactories.IsTraining(level))
            {
                string[] codes=level=="begin"
                    ?new[]{"Ij1mxj7OxGSpiD7F","ipOg2rQEBh7NsjGg","GhkPoHGDt1JlSALV","RAjyxYOw8qcyS0t0"}
                    :new[]{"bEO0ZWbbvX4dGG2P","cXsldanzeDqvr87S","EWojhE8UK208iddU","aXCMfRADlUtR7gHY"};
                Check(codes.All(code=>stations.Count(s=>s.checkpointCode==code)==1),"коды из учебных комнат");
                Check(root.Checkpoints.Keys.Count(m=>m.Source.Params.ContainsKey("tele"))==(level=="surf"?2:0) &&
                    !points.Any(p=>p.kind==TravelPointKind.Exit && p.id!=level+":onward"),"выход в обход обучения");
            }
            var physics=TravelLanding.Preview(world,level,root.Prepared.Physics,RoomContentBatch.Read(root.Authoring,level));
            var state=world.campaign;
            var observer=new CampaignAreas(root);
            var first=stations[0];
            visitor.level="hub";
            string region=WorldFactories.ParentLevel(level);
            if(level==region)Check(CampaignReturns.FromMap(state,visitor,map,level,points)==null,"первый вход");
            else Check(CampaignCheckpoints.MapLayer(state,visitor,map,region)==region,"слой перед входом");
            visitor.level=level;
            guest.x=first.arrivalX;guest.y=first.arrivalY;
            Check(CampaignCheckpoints.Select(world,guest,first,false),"выбор гостя");
            int xp=region switch {"core"=>600,"mtn"=>900,"minst"=>1200,"workshop" or "comm" or "art"=>1500,_=>300};
            visitor.progression=new CharacterProgression {manaHealthFraction=.5};
            int visited=0;
            foreach(var station in stations)
            {
                bool ManualAllowed()=>TravelRules.Rejection(visitor,level,level,visitor.generation,visitor.lifecycleSequence,
                    false,station,world)==null;
                visitor.x=station.arrivalX;visitor.y=station.arrivalY;
                Check(!ManualAllowed(),"досрочный повтор "+station.id);
                Check(observer.Observe(world,visitor,null,0) && CampaignCheckpoints.Current(state,visitor.id,level)==station.checkpointCode,
                    "первое касание "+station.id);
                Check(!ManualAllowed() && !CampaignCheckpoints.Select(world,visitor,station,false),"повторный выбор "+station.id);
                visited++;
                Check(visitor.progression.experience==visited*xp &&
                    Mathf.Approximately(ManaHealth.Current(visitor.progression),Mathf.Min(400,200+visited*50)),
                    "награда "+station.id);
                var save=StateJson.Copy(state);
                save.Validate();
                visitor.level="hub";
                var layer=CampaignCheckpoints.MapLayer(save,visitor,map,region);
                Check(layer==level,"слой после загрузки "+station.id);
                var arrival=CampaignReturns.FromMap(save,visitor,map,layer,points);
                Check(arrival==station && CampaignReturns.FromMap(save,visitor,null,level,points)==null,"загрузка "+station.id);
                var rejection=TravelPoint.LandingRejection(physics,Anatomy.Movement(visitor),arrival);
                Check(rejection==null,"прибытие "+station.id+" "+station.Arrival+" "+rejection);
                TravelRules.Apply(visitor,level,physics,arrival);
                Check(visitor.Position==station.Arrival && visitor.level==level && visitor.health==100,"позиция "+station.id);
            }
            if(expected>1)
            {
                Check(CampaignCheckpoints.Current(state,guest.id,level)==first.checkpointCode,"точка гостя изменилась");
                Check(!CampaignCheckpoints.Select(world,visitor,first,true),"выбор издали");
                visitor.x=first.arrivalX;visitor.y=first.arrivalY;
                observer.Observe(world,visitor,null,0);
                Check(CampaignCheckpoints.Current(state,visitor.id,level)==stations[^1].checkpointCode &&
                    first.Interactable(world,visitor,physics),"автовыбор посещённой точки");
                Check(TravelRules.Rejection(visitor,level,level,visitor.generation,visitor.lifecycleSequence,true,first,world)!=null &&
                    TravelRules.Rejection(visitor,level,level,visitor.generation,visitor.lifecycleSequence,false,first,world)==null &&
                    CampaignCheckpoints.Select(world,visitor,first,true) && !first.Interactable(world,visitor,physics) &&
                    CampaignCheckpoints.Current(state,visitor.id,level)==first.checkpointCode,"ручной выбор");
            }
            Check(visitor.progression.experience==xp*expected && guest.progression.experience==xp,"повторная награда");
            if(level=="hql:back:1")
            {
                var snapshot=RecoverySnapshot.FromWorld(world);
                var resumed=RecoverySnapshot.FromReceived(snapshot.Json).CreateLiveWorld();
                var player=visitor.Copy();
                player.down=true;
                player.health=0;
                resumed.actors.Add(player);
                Check(PartyRules.ResolveDefeat(resumed) && player.level=="hub" && player.health==1 &&
                    CampaignCheckpoints.MapLayer(resumed.campaign,player,map,region)==level &&
                    CampaignReturns.FromMap(resumed.campaign,player,map,level,points)==first,"поражение и снимок");
                Check(!TravelRules.RegionOnMap(resumed,map,region),"обход сюжетного доступа");
                Debug.Log("CheckpointChecks Recovery PASS, штаб, задний слой, лагерь с 1 HP, защита допуска.");
            }
            Debug.Log($"CheckpointChecks PASS {level}, входы {expected}, повтор, гость, загрузка.");
        }
    }
}
