using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CheckpointSignalChecks
    {
        public static void Run(FactoryLevelRoot root)
        {
            string level=root.Prepared.Level;
            var (zone,code,xp)=level switch
            {
                "art"=>("eTtBecujQW37K1f2","zAo18xYWLWeykB0Q",1500),
                "comm"=>("Pt9t5igpsAZVdCUg","IK0vLzv9zJ0usSpA",1500),
                "hql"=>("HNMl4Y8EkRkfCdWs","Bd8vJUEorZIF8KLP",300),
                "post"=>("waekuqfF1uIRS4Kv","AJPUvj06GtInNOYC",300),
                _=>(null,null,0)
            };
            if(zone==null)return;
            void Check(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException($"Входная зона {level}, {zone}, {code}, {detail}.");
            }

            var world=new WorldState {campaign=new CampaignState()};
            if(level=="comm")world.campaign.objectives[CampaignEnclave.Quest]=new(){1};
            if(level=="art")world.campaign.objectives[CampaignStorm.Quest]=new(){2};
            var observer=new CampaignAreas(root);
            var box=CampaignAreas.AreaBounds(root.Objects.Single(p=>p.Source.Code==zone));
            var station=root.Checkpoints.Values.Single(p=>p.checkpointCode==code);
            var visitor=new ActorState {id="visitor",level=level,health=100,player=true,connected=true,
                x=box.xMin+.4f,y=box.yMin+.1f,progression=new CharacterProgression {manaHealthFraction=.5}};
            var guest=visitor.Copy();
            guest.id="guest";
            bool Observe()=>observer.Observe(world,visitor,null);
            string Current(ActorState player)=>CampaignCheckpoints.Current(world.campaign,player.id,level);
            Check(station.Rejection(visitor)!=null && !CampaignCheckpoints.Select(world,visitor,station,true)
                && !CampaignCheckpoints.Select(world,visitor,station,false),"дистанционная команда игрока");
            var signal=CheckpointSignals.Prepare(root);
            visitor.down=true;
            Check(!signal.Observe(world.campaign,visitor),"поражение");
            visitor.down=false;
            visitor.connected=false;
            Check(!signal.Observe(world.campaign,visitor),"потеря соединения");
            visitor.connected=true;
            visitor.level="hub";
            Check(!signal.Observe(world.campaign,visitor),"не тот уровень");
            visitor.level=level;
            visitor.x=box.xMin-1;
            Check(!signal.Observe(world.campaign,visitor) && Current(visitor)==null,"вне зоны");
            visitor.x=guest.x;
            Check(Observe(),"пропущен вход");
            if(level=="comm")
            {
                Check(CampaignProgress.Pending(world.campaign,level)=="dialEncl3" && Current(visitor)==null &&
                    visitor.progression.experience==0 && !Observe(),"до завершения разговора");
                world.campaign=StateJson.Copy(world.campaign);
                visitor.x=box.xMin-1;
                Check(CampaignProgress.Finish(world.campaign,level,"dialEncl3",CampaignCatalog.Load(),out _) &&
                    world.campaign.Done(CampaignEnclave.Quest,2) && Observe(),"продолжение после разговора");
                visitor.x=guest.x;
            }
            if(level=="art")Check(world.campaign.Done(CampaignStorm.Quest,3),"пропущена стадия штурма");
            Check(Current(visitor)==code && Current(guest)==null && visitor.progression.experience==xp &&
                Mathf.Approximately(ManaHealth.Current(visitor.progression),250),"персональная награда");
            Check(observer.Observe(world,guest,null) && Current(guest)==code && guest.progression.experience==xp,
                "гость после общего события");
            if(level=="post")
            {
                var newcomer=new ActorState {id="post",level=level,health=100,player=true,connected=true,
                    x=station.arrivalX,y=station.arrivalY};
                Check(CampaignAreas.InArea(newcomer,box) && observer.Observe(world,newcomer,null) &&
                    newcomer.progression.experience==xp && Current(newcomer)==code,"одновременное касание");
            }
            var other=root.Checkpoints.Values.FirstOrDefault(p=>p!=station);
            if(other!=null)
            {
                visitor.x=other.arrivalX;visitor.y=other.arrivalY;
                Check(CampaignCheckpoints.Select(world,visitor,other,false),"смена точки");
            }
            world.campaign=StateJson.Copy(world.campaign);
            world.campaign.Validate();
            visitor.x=guest.x;visitor.y=guest.y;
            Check(!Observe() && Current(visitor)==(other??station).checkpointCode && Current(guest)==code &&
                visitor.progression.experience==(other==null?xp:2*xp),"повтор после загрузки");
            if(other!=null)
            {
                visitor.x=station.arrivalX;visitor.y=station.arrivalY;
                Check(CampaignCheckpoints.Select(world,visitor,station,true) && Current(visitor)==code &&
                    visitor.progression.experience==2*xp,"ручное возвращение");
            }
            Debug.Log($"CheckpointSignalChecks PASS {level}, {zone} → {code}, гость, награда и загрузка.");
        }
    }
}
