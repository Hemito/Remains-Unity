using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    [Serializable] public sealed class RoomTrial
    {
        public string land,id,template,entry;
        public int band;
        public bool priority,boss,unlocked;
        public string[] prizes;
        public Target[] targets;
        public Wave[] waves;
        public Command[] commands;
        [Serializable] public sealed class Target { public string kind,id,type; }
        [Serializable] public sealed class Wave { public int seconds; public Unit[] units; }
        [Serializable] public sealed class Unit { public string type; public int variant,hero; }
        [Serializable] public sealed class Command { public string @event,action,target,group,value,option; public int ticks; }
    }

    public sealed class RoomTrialCatalog
    {
        [Serializable] public sealed class Exit { public string land,template,nextTemplate; }
        [Serializable] public sealed class Table { public int version; public RoomTrial[] trials; public Exit[] exits; }

        private readonly Dictionary<string,RoomTrial> trials=new(StringComparer.Ordinal);
        private readonly Dictionary<string,Exit> exits=new(StringComparer.Ordinal);
        private static RoomTrialCatalog instance;
        public static RoomTrialCatalog Load()=>instance??=new RoomTrialCatalog();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()=>instance=null;

        public IEnumerable<RoomTrial> Trials=>trials.Values;
        public static string Level(string parent,FactoryCell entry)=>
            FormattableString.Invariant($"{parent}:trial:{entry.X},{entry.Y}");
        public FactoryCell Entrance(FactoryLayout layout,string parent,string level)
        {
            foreach(var cell in layout.Cells)
                if(cell.TrialId!=null && Level(parent,cell)==level)return cell;
            throw new InvalidOperationException($"Нет входа в испытание {level} в раскладке {parent}.");
        }
        public RoomTrial Require(string id)=>trials.TryGetValue(id,out var t)?t:
            throw new InvalidOperationException("Неизвестное испытание: "+id);
        public string ExitTemplate(string land,bool next=false)
        {
            if(!exits.TryGetValue(land,out var gate) || string.IsNullOrWhiteSpace(next?gate.nextTemplate:gate.template))
                throw new InvalidOperationException($"Нет выходной комнаты {land}, повторный участок={next}.");
            return next?gate.nextTemplate:gate.template;
        }

        private RoomTrialCatalog()
        {
            var asset=GameAssets.Load<TextAsset>("Content/room-trials")??
                throw new InvalidOperationException("Нет таблицы Content/room-trials.");
            var table=JsonUtility.FromJson<Table>(asset.text);
            if(table==null || table.version!=1 || table.trials==null || table.exits==null)
                throw new FormatException("Неизвестный формат таблицы испытаний.");
            foreach(var exit in table.exits)
                if(string.IsNullOrWhiteSpace(exit.template) || !exits.TryAdd(exit.land,exit))
                    throw new FormatException("Пустой или повторный выход: "+exit.land);
            foreach(var t in table.trials)
            {
                if(string.IsNullOrWhiteSpace(t.id) || !trials.TryAdd(t.id,t) ||
                    (t.land=="rbl" ? !t.boss : !exits.ContainsKey(t.land)) ||
                    string.IsNullOrWhiteSpace(t.template) || string.IsNullOrWhiteSpace(t.entry) || t.band<0 ||
                    t.targets==null || t.waves==null || t.prizes==null || t.commands==null ||
                    t.targets.Length+t.waves.Length==0 ||
                    t.targets.Any(v=>v.kind is not ("unit" or "box") || string.IsNullOrWhiteSpace(v.id)) ||
                    t.waves.Any(w=>w.seconds<0 || w.units==null || w.units.Length==0))
                    throw new FormatException("Неверное или повторное испытание: "+t.id);
            }
        }

        // Assignment is independent of the random stream used to construct the terrain.
        // Old layouts get a deterministic projection without changing their serialized record.
        public void Prepare(FactoryLayout layout,IEnumerable<string> completed=null)
        {
            bool enabled=layout.Land!="plant" || layout.Index==0;
            if(layout.TrialVersion==0)
            {
                if(layout.Cells.Any(c=>c.TrialId!=null)) throw new FormatException("Испытания без версии раскладки.");
                if(!enabled)return;
                Assign(layout,completed);
                layout.TrialVersion=1;
            }
            if(layout.TrialVersion!=1 || !enabled)
                throw new FormatException($"Недопустимая версия испытаний {layout.TrialVersion} для {layout.Land}:{layout.Index}.");
            var used=new HashSet<string>(StringComparer.Ordinal);
            foreach(var cell in layout.Cells)
            {
                if(cell.TrialId==null)continue;
                var t=Require(cell.TrialId);
                if(cell.Role!=FactoryCellRole.Trial || string.IsNullOrWhiteSpace(cell.RolePoint) ||
                    t.land!=layout.Land || t.band>cell.Band || !used.Add(t.id))
                    throw new FormatException($"Недопустимое испытание {t.id} в клетке {cell.X},{cell.Y}.");
            }
        }

        // Preserve the full source catalogue. Do not select rooms with missing objectives,
        // scripted movement, waves or enemies for a newly generated world.
        internal static bool CanAssign(RoomTrial trial)=>trial.land switch
        {
            "rbl"=>false, // Фиксированные двери тира, без случайного назначения.
            "mane"=>trial.id is "grav" or "griff" or "w_grif" or AwaySafe.Trial or "slavers" or "buttons5" or "speed" or "blaster" or "biblio" or "bloatking",
            "canter"=>trial.id is HiddenSafe.Trial or "buttons6" or "jump" or "podval" or "sttech" or "talisman" or "zaput" or "sphera" or "w_necros",
            "encl"=>trial.id is "w_encl" or "hounds" or "buttons7" or "electro" or "dressing" or "moln",
            _=>true
        };

        private void Assign(FactoryLayout layout,IEnumerable<string> completed)
        {
            var excluded=completed==null?null:new HashSet<string>(completed,StringComparer.Ordinal);
            var remaining=trials.Values.Where(t=>t.land==layout.Land && CanAssign(t) && excluded?.Contains(t.id)!=true).OrderBy(t=>t.id,StringComparer.Ordinal).ToList();
            var random=new LayoutRandom(layout.Seed ^ 0xD529B08E376CCAADUL ^ (Remains.Domain.WorldFactories.HasStages(layout.Land)?(ulong)layout.Index:0UL));
            var slots=layout.Cells.Where(c=>c.Role==FactoryCellRole.Trial && !string.IsNullOrEmpty(c.RolePoint))
                .OrderBy(c=>c.Band).ThenByDescending(c=>c.RoleRequired).ThenBy(c=>c.Y).ThenBy(c=>c.X);
            foreach(var cell in slots)
            {
                var eligible=remaining.Where(t=>t.band<=cell.Band).ToArray();
                if(eligible.Length==0)continue;
                var chosen=cell.RoleRequired?eligible.FirstOrDefault(t=>t.priority):null;
                chosen??=eligible[random.Range(eligible.Length)];
                cell.TrialId=chosen.id;
                remaining.Remove(chosen);
            }
        }
    }
}
