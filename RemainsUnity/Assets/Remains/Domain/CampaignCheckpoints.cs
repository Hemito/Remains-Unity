using System;
using System.Collections.Generic;
using System.IO;
using Remains.Serialization;

namespace Remains.Domain
{
    // Последняя запись уровня активна. Остальные станции открыты, но для повторного
    // выбора требуют действия. Код из XML переживает перестройку runtime-объектов.
    [Serializable]
    public sealed class CampaignCheckpoints : ExtensibleState
    {
        [Serializable]
        public sealed class Region : ExtensibleState
        {
            public bool rear;
            [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
            public bool entranceUsed;
            public List<string> codes=new();
        }
        public Dictionary<string,Region> visited=new();
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool awaitingBriefing;

        public enum Phase { Closed, Open, Active }

        static Region History(CampaignState state,string actor,string level)
        {
            if(actor==null || state?.checkpoints==null || !state.checkpoints.TryGetValue(actor,out var book))return null;
            return book.visited.TryGetValue(WorldFactories.ParentLevel(level),out var entries)?entries:null;
        }

        public static string Current(CampaignState state,string actor,string level)=>History(state,actor,level)?.codes[^1];

        public static string MapLayer(CampaignState state,ActorState actor,TravelPoint map,string region)
        {
            if(map?.kind!=TravelPointKind.Map || map.level!="hub" || actor.level!="hub" ||
                !string.IsNullOrEmpty(map.arrivalPoint) || !WorldFactories.IsCampaignMap(region))return region;
            return History(state,actor.id,region)?.rear==true?region+":back:1":region;
        }

        public static Phase Status(CampaignState state,string actor,TravelPoint station)
        {
            var entries=History(state,actor,station.level)?.codes;
            if(entries==null)return Phase.Closed;
            if(entries[^1]==station.checkpointCode)return Phase.Active;
            return entries.Contains(station.checkpointCode)?Phase.Open:Phase.Closed;
        }

        // GameData.land.options.xp, базовое значение LandAct.xp равно 100.
        // Персональная награда за открытие своей станции, отдельно от общих заданий.
        static int UnitExperience(string region)=>region switch
        {
            "begin" or "surf" or "nio" or "raiders" or "garages" or "hql" or "post" or "pis" or "thunder" or "grave"=>100,
            "core"=>200,
            "mtn"=>300,
            "minst"=>400,
            "workshop" or "comm" or "art"=>500,
            _=>throw new InvalidDataException("Не задан опыт контрольной точки в "+region)
        };

        static void Reward(ActorState actor,string region,string code)
        {
            var progress=actor.progression??=new CharacterProgression();
            int amount=UnitExperience(region)*3;
            try {progress.AwardExperience(amount);}
            catch(OverflowException)
            {
                UnityEngine.Debug.LogWarning($"Опыт точки не помещается в счётчик игрока {actor.id}, {region}, код {code}, опыт {amount}.");
            }
            ManaHealth.Restore(progress,50);
            actor.revision++;
        }

        public static bool Select(WorldState world,ActorState actor,TravelPoint station,bool manual)
        {
            var state=world?.campaign;
            if(state==null || actor==null || !actor.player || actor.health<=0 || string.IsNullOrEmpty(actor.id) ||
                station?.kind!=TravelPointKind.Checkpoint || station.Locked(world) || station.Rejection(actor)!=null ||
                station.hiddenCheckpoint && (manual || !CanRemember(state,station.level)) ||
                Status(state,actor.id,station)!=(manual?Phase.Open:Phase.Closed))return false;
            Activate(Book(state,actor.id),actor,station,manual?Phase.Open:Phase.Closed);
            return true;
        }

        // Палуба относится к той же карте, что и воздушный бой. До высадки
        // даже случайное касание её зоны не должно менять место возвращения.
        internal static bool CanRemember(CampaignState state,string level)=>
            level!=ThunderBoarding.Level || state.boarding==null && state.conversations.Contains(ThunderBoarding.Dialogue);

        static CampaignCheckpoints Book(CampaignState state,string id)
        {
            state.checkpoints??=new();
            if(!state.checkpoints.TryGetValue(id,out var book))
                state.checkpoints.Add(id,book=new CampaignCheckpoints());
            return book;
        }

        // Только для входной зоны, найденной хостом в шаблоне. Команда игрока
        // по-прежнему проходит через Select с проверкой физического контакта.
        internal static bool Entrance(CampaignState state,ActorState actor,TravelPoint station,bool inside)
        {
            if(state==null || actor is not {player:true,connected:true,down:false,health:>0} ||
                string.IsNullOrEmpty(actor.id) || station?.kind!=TravelPointKind.Checkpoint ||
                station.checkpointLock!=null || actor.level!=station.level || History(state,actor.id,actor.level)?.entranceUsed==true)return false;

            if(actor.level=="comm")
            {
                bool waiting=state.checkpoints!=null && state.checkpoints.TryGetValue(actor.id,out var entry) && entry.awaitingBriefing;
                if(!state.conversations.Contains("dialEncl3"))
                {
                    if(waiting || !inside || CampaignProgress.Pending(state,actor.level)!="dialEncl3")return false;
                    Book(state,actor.id).awaitingBriefing=true;
                    return true;
                }
                if(!inside && !waiting)return false;
            }
            else if(!inside)return false;

            var book=Book(state,actor.id);
            var phase=Status(state,actor.id,station);
            if(phase!=Phase.Active)Activate(book,actor,station,phase);
            book.visited[actor.level].entranceUsed=true;
            if(actor.level=="comm")book.awaitingBriefing=false;
            return true;
        }

        static void Activate(CampaignCheckpoints book,ActorState actor,TravelPoint station,Phase phase)
        {
            string region=WorldFactories.ParentLevel(actor.level);
            if(!book.visited.TryGetValue(region,out var record))
                book.visited.Add(region,record=new Region());
            record.rear=actor.level!=region;
            if(phase==Phase.Open)record.codes.Remove(station.checkpointCode);
            else Reward(actor,region,station.checkpointCode);
            record.codes.Add(station.checkpointCode);
        }

        internal static void Validate(CampaignState state)
        {
            if(state.checkpoints==null)return;
            foreach(var pair in state.checkpoints)
            {
                if(string.IsNullOrWhiteSpace(pair.Key) || pair.Value?.visited==null)
                    throw new InvalidDataException("Нет журнала контрольных точек игрока "+pair.Key);
                foreach(var (level,record) in pair.Value.visited)
                    if(!WorldFactories.IsCampaignMap(level) || record?.codes==null || record.codes.Count==0 ||
                        record.codes.Exists(string.IsNullOrWhiteSpace) || new HashSet<string>(record.codes).Count!=record.codes.Count)
                        throw new InvalidDataException($"Некорректные точки игрока {pair.Key} на уровне {level}.");
            }
        }
    }
}
