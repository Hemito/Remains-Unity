using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Presentation
{
    // Accepted game light: cached polar direct and bounded grid fill, reconstructed once in world space.
    // Legacy ray/bounce is retained only for explicitly requested reference checks.
    // Built once per level, then changed only by events: doors (SetDoors) and lamps (SetDark); Step spreads
    // the resulting field builds over frames.
    public sealed class LevelLight : IDisposable
    {
        public LevelLightScene Scene {get;private set;}
        public LevelLightSources Sources {get;}
        public ILevelDirectLight Direct {get;private set;}
        public BounceLight Bounce {get;private set;}
        public LevelGridFill Fill {get;private set;}
        public bool UsesGridFill {get;}
        public bool PresentationOnly {get;private set;}
        private readonly List<string> changedDoors=new();
        private readonly HashSet<int> darkSources=new(),nextDarkSources=new(),changedSources=new();
        private bool publishingLamp;
        private bool publishingDoor;
        public const double DoorCpuBudgetMilliseconds=12;
        public int FastDoorAttempts {get;private set;}
        public int FastDoorUpdates {get;private set;}
        public double LastDoorCpuMilliseconds {get;private set;}
        public string LastDoorResult {get;private set;}
        public string LastDoorId {get;private set;}
        // One lamp, at most 131072 fine texels (~36x36m at 10px/m), never the entire level.
        public const int FastLampTexels=128*1024;
        public int FastLampUpdates {get;private set;}
        public event Action<IReadOnlyList<RectInt>> GeometryChanged;

        public LevelLight(LevelLightScene scene,LevelLightSources sources,float albedo,long directCacheBytes=PolarDirectLight.DefaultCacheBytes,bool useGridFill=true)
        {
            Scene=scene??throw new ArgumentNullException(nameof(scene));
            Sources=sources??throw new ArgumentNullException(nameof(sources));
            UsesGridFill=useGridFill;
            for(int i=0;i<sources.Count;i++)if(sources.All[i].Kind==LevelLightSourceKind.Lamp && !sources.All[i].Enabled)darkSources.Add(i);
            try
            {
                if(useGridFill)
                {
                    Direct=new PolarDirectLight(scene,sources,directCacheBytes);
                    Fill=new LevelGridFill(scene,sources);
                }
                else
                {
                    Direct=new DirectLight(scene,sources,directCacheBytes);
                    Bounce=new BounceLight(scene,Direct,albedo);
                    Direct.Recomposed+=Bounce.Changed;
                }
            }
            catch {Dispose();throw;}
        }
        // Initial preparation only. Subsequent work is queued locally by SetDoors/SetDark and budgeted by Step.
        public IEnumerator BuildSteps()
        {
            var direct=Direct.BuildAllSteps();
            try{while(direct.MoveNext())yield return direct.Current;}
            finally{(direct as IDisposable)?.Dispose();}
            var indirect=UsesGridFill?Fill.BuildAllSteps():Bounce.BuildAllSteps();
            try{while(indirect.MoveNext())yield return indirect.Current;}
            finally{(indirect as IDisposable)?.Dispose();}
        }
        public void BuildAll()
        {
            var steps=BuildSteps();
            try {while(steps.MoveNext()) {}} finally {(steps as IDisposable)?.Dispose();}
        }
        // Explicit runtime policy: the camera/masks consume detailed maps and grid fill only.
        // Default BuildAll/Step remain full coarse APIs, including on an instance with this policy.
        public IEnumerator BuildPresentationSteps()
        {
            if(PresentationOnly || !UsesGridFill || Direct is not PolarDirectLight polar)
                throw new InvalidOperationException("Подготовка подробного света требует новую polar/gridfill модель.");
            polar.InitializeDetailed();PresentationOnly=true;
            var fill=Fill.BuildAllSteps();
            try {while(fill.MoveNext())yield return fill.Current;}
            finally {(fill as IDisposable)?.Dispose();}
        }
        public void BuildPresentation()
        {
            var steps=BuildPresentationSteps();
            try {while(steps.MoveNext()) {}}finally{(steps as IDisposable)?.Dispose();}
        }
        public bool StepPresentation(int fillStages)
        {
            if(!PresentationOnly || !UsesGridFill || Direct is not PolarDirectLight)
                throw new InvalidOperationException("Шаг подробного света вызван вне подготовленного polar/gridfill режима.");
            if(fillStages<=0)throw new ArgumentOutOfRangeException(nameof(fillStages));
            if(Fill.HasWork)Fill.Step(fillStages);
            return HasPendingPresentation;
        }

        public void SetDoors(IReadOnlyList<LevelLightScene.Door> doors)
        {
            var rects=Scene.SetDoors(doors,changedDoors);
            if(rects.Count==0) return;
            GeometryChanged?.Invoke(rects);
            Direct.OccludersChanged(changedDoors,rects);
            if(UsesGridFill)Fill.OccludersChanged(changedDoors,rects);
            else foreach(var rect in rects) Bounce.Changed(rect);
        }
        // Lamps in dark (switched off or broken) emit nothing; the rest of the lamps emit.
        public void SetDark(IReadOnlyCollection<string> dark)
        {
            if(dark==null) throw new ArgumentNullException(nameof(dark));
            nextDarkSources.Clear();
            foreach(string id in dark)
            {
                if(!Sources.TryGet(id,out int i) || Sources.All[i].Kind!=LevelLightSourceKind.Lamp)
                    throw new ArgumentException("Выключение света: неизвестная лампа "+id);
                nextDarkSources.Add(i);
            }
            changedSources.Clear();changedSources.UnionWith(darkSources);changedSources.SymmetricExceptWith(nextDarkSources);
            bool idle=PresentationOnly?!HasPendingPresentation:!HasPendingPublication;
            foreach(int i in changedSources)
            {
                Sources.All[i].Enabled=!nextDarkSources.Contains(i);
                if(UsesGridFill)Fill.SourceChanged(i);
            }
            bool fast=false;
            if(PresentationOnly)
            {
                publishingLamp=true;
                try
                {
                    // DetailRevision and the truthful coarse queue still receive every source event.
                    foreach(int index in changedSources)Direct.SourceChanged(index);
                    if(idle && changedSources.Count==1 && Fill.CanCompleteSourceChanges(1,FastLampTexels))
                    {
                        if(!Fill.TryCompleteSourceChanges(1,FastLampTexels))
                            throw new InvalidOperationException("Подробное заполнение лампы изменилось после предварительной проверки.");
                        FastLampUpdates++;
                    }
                }
                finally {publishingLamp=false;}
                darkSources.Clear();darkSources.UnionWith(nextDarkSources);return;
            }
            if(idle && UsesGridFill && changedSources.Count==1 && Direct is PolarDirectLight polar)
                foreach(int index in changedSources)
                    if(polar.CanRemoveSource(index,FastLampTexels) && Fill.CanCompleteSourceChanges(1,FastLampTexels))
                    {
                        // Both preflights passed before either texture changes. No partial publication to consumers.
                        publishingLamp=true;
                        try
                        {
                            polar.RemoveSource(index,FastLampTexels);
                            if(!Fill.TryCompleteSourceChanges(1,FastLampTexels))throw new InvalidOperationException("Заполнение лампы изменилось после успешной предварительной проверки: "+Sources.All[index].Id);
                            fast=true;FastLampUpdates++;
                        }
                        finally {publishingLamp=false;}
                    }
            if(!fast)foreach(int index in changedSources)Direct.SourceChanged(index);
            darkSources.Clear();darkSources.UnionWith(nextDarkSources);
        }
        // Grid fill depends on geometry/seeds, independently of direct source fields.
        // Legacy bounce still consumes direct light and must wait for it.
        public bool HasWork=>Direct.HasWork || (UsesGridFill?Fill.HasWork:Bounce.HasWork);
        public bool HasPendingPublication=>publishingLamp || publishingDoor || Direct.HasPendingPublication || (UsesGridFill?Fill.HasWork:Bounce.HasWork);
        // Polar camera and masks draw current Scene/detail maps, never the derived coarse Direct.Sum.
        // Keep the coarse barrier for its real consumers and exact-oracle checks.
        public bool HasPendingPresentation=>UsesGridFill && Direct is PolarDirectLight
            ?publishingLamp || publishingDoor || Fill.HasWork:HasPendingPublication;
        internal void CompleteWallBlockPresentation()
        {
            if(!PresentationOnly)
                throw new InvalidOperationException("Синхронное разрушение блока требует игрового режима публикации света.");
            int steps=0;
            while(HasPendingPresentation)
            {
                if(++steps>100000)
                    throw new InvalidOperationException("Не завершилась локальная публикация света разрушенного блока.");
                StepPresentation(64);
            }
        }

        public bool TryCompleteDoorChange(bool presentationOnly=false)
        {
            presentationOnly|=PresentationOnly;
            LastDoorCpuMilliseconds=0;
            LastDoorId=changedDoors.Count==1?changedDoors[0]:null;
            if(!UsesGridFill || changedDoors.Count!=1 || Direct is not PolarDirectLight polar || !Direct.HasPendingPublication && !Fill.HasWork)
            {LastDoorResult="нет одиночного изменения";return false;}
            if(!Fill.DoorWorkFits(changedDoors[0],32768,LevelGridFill.PreparedFineTexelBudget)){LastDoorResult="объём заполнения";return false;}
            if(!presentationOnly && !polar.PublicationFits(4L*1024*1024,8L*1024*1024)){LastDoorResult="объём прямого света";return false;}
            FastDoorAttempts++;var clock=System.Diagnostics.Stopwatch.StartNew();publishingDoor=true;
            try
            {
                while((!presentationOnly && Direct.HasPendingPublication || Fill.HasWork) && clock.Elapsed.TotalMilliseconds<DoorCpuBudgetMilliseconds)
                {
                    if(Fill.HasWork)
                    {
                        Fill.Step(1,commitPreparedRegions:false);
                        if(presentationOnly)Fill.TryCompletePreparedReconstruction(LevelGridFill.PreparedFineTexelBudget);
                    }
                    if(!presentationOnly && Direct.HasPendingPublication && clock.Elapsed.TotalMilliseconds<DoorCpuBudgetMilliseconds)polar.StepPublication(1);
                }
                bool ready=(presentationOnly || !Direct.HasPendingPublication) && !Fill.HasWork;
                if(ready)FastDoorUpdates++;
                LastDoorResult=ready?"готово":"лимит времени";return ready;
            }
            finally {LastDoorCpuMilliseconds=clock.Elapsed.TotalMilliseconds;publishingDoor=false;}
        }
        public bool Step(int maxBuilds,int bounceStages)
        {
            if(UsesGridFill)
            {
                // Required presentation fill precedes derived direct fields.
                // Both retain their separate fixed budgets.
                if(Fill.HasWork) Fill.Step(bounceStages);
                if(Direct.HasWork) Direct.Step(maxBuilds);
            }
            else if(Direct.HasWork) Direct.Step(maxBuilds);
            else Bounce.Step(bounceStages);
            return HasWork;
        }

        public void Dispose()
        {
            Bounce?.Dispose();Bounce=null;
            Fill?.Dispose();Fill=null;
            Direct?.Dispose();Direct=null;
            Scene?.Dispose();Scene=null;
        }
    }
}
