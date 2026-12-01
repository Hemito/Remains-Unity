using System;
using System.Collections.Generic;
using System.Text;
using Mirror;
using Remains.Domain;

namespace Remains.Networking
{
    public struct PropImpactWireStep
    {
        public uint sequence;
        public float x,y,vx,vy,startX,startY,cornerY,seconds;
        public double at;
        public static PropImpactWireStep From(PropImpactSample sample)
        {
            if(sample?.path==null || !sample.path.Valid) throw new ArgumentException("Нет фактического пути образца Box: "+sample?.id);
            return new PropImpactWireStep {sequence=sample.sequence,x=sample.x,y=sample.y,vx=sample.vx,vy=sample.vy,
                startX=sample.path.startX,startY=sample.path.startY,cornerY=sample.path.cornerY,seconds=sample.path.seconds,at=sample.at};
        }
    }
    public struct PropImpactBatchData
    {
        public const int MaximumSteps=16,MaximumIdentifierBytes=1024,MaximumWireBytes=8192;
        public string world,prop,owner,level;
        public int generation;
        public float width,height,anchorHeight,mass;
        public bool friendlyPlayers;
        public PropImpactWireStep[] steps;
        public static PropImpactBatchData Header(PropImpactSample sample)=>new() {world=sample.world,prop=sample.prop,owner=sample.owner,
            level=sample.level,generation=sample.generation,width=sample.width,height=sample.height,anchorHeight=sample.anchorHeight,
            mass=sample.mass,friendlyPlayers=sample.friendlyPlayers};
        public bool SameSource(PropImpactSample sample)=>world==sample.world && prop==sample.prop && owner==sample.owner &&
            level==sample.level && generation==sample.generation;
        public PropImpactSample Sample(int index)
        {
            var step=steps[index];
            return new PropImpactSample {world=world,prop=prop,owner=owner,level=level,generation=generation,sequence=step.sequence,
                id=PropImpactRules.SampleId(world,prop,generation,step.sequence),x=step.x,y=step.y,vx=step.vx,vy=step.vy,at=step.at,
                width=width,height=height,anchorHeight=anchorHeight,mass=mass,friendlyPlayers=friendlyPlayers,
                path=new PropImpactPath {startX=step.startX,startY=step.startY,cornerY=step.cornerY,seconds=step.seconds}};
        }
        public bool ValidHeader=>ValidId(world) && ValidId(prop) && ValidId(owner) && ValidId(level) && generation>=0 &&
            steps is {Length:>0} && steps.Length<=MaximumSteps;
        private static bool ValidId(string id)=>!string.IsNullOrEmpty(id) && Encoding.UTF8.GetByteCount(id)<=MaximumIdentifierBytes;
    }
    public struct PropImpactSampleMessage : NetworkMessage {public PropImpactBatchData batch;}
    public struct PropImpactSampleAccepted : NetworkMessage {public PropImpactBatchData batch;}

    // Explicit readers bound allocation before trusting a peer's array count. Typical 240 Hz batches
    // fit one transport fragment; long mod IDs remain bounded well below KCP's reliable-message limit.
    public static class PropImpactBatchSerialization
    {
        public static void WritePropImpactBatchData(this NetworkWriter writer,PropImpactBatchData value)
        {
            if(!value.ValidHeader) throw new ArgumentException("Некорректный заголовок пачки Box: "+value.prop);
            int start=writer.Position;
            writer.WriteString(value.world);writer.WriteString(value.prop);writer.WriteString(value.owner);writer.WriteString(value.level);
            writer.WriteInt(value.generation);writer.WriteFloat(value.width);writer.WriteFloat(value.height);
            writer.WriteFloat(value.anchorHeight);writer.WriteFloat(value.mass);writer.WriteBool(value.friendlyPlayers);
            writer.WriteByte((byte)value.steps.Length);
            foreach(var step in value.steps)
            {
                writer.WriteUInt(step.sequence);writer.WriteFloat(step.x);writer.WriteFloat(step.y);writer.WriteFloat(step.vx);writer.WriteFloat(step.vy);
                writer.WriteFloat(step.startX);writer.WriteFloat(step.startY);writer.WriteFloat(step.cornerY);writer.WriteFloat(step.seconds);writer.WriteDouble(step.at);
            }
            if(writer.Position-start>PropImpactBatchData.MaximumWireBytes) throw new InvalidOperationException("Пачка Box превысила предел байтов: "+value.prop);
        }
        public static PropImpactBatchData ReadPropImpactBatchData(this NetworkReader reader)
        {
            int start=reader.Position;
            var value=new PropImpactBatchData {world=reader.ReadString(),prop=reader.ReadString(),owner=reader.ReadString(),level=reader.ReadString(),
                generation=reader.ReadInt(),width=reader.ReadFloat(),height=reader.ReadFloat(),anchorHeight=reader.ReadFloat(),mass=reader.ReadFloat(),friendlyPlayers=reader.ReadBool()};
            int count=reader.ReadByte();
            if(count==0 || count>PropImpactBatchData.MaximumSteps) throw new FormatException("Некорректное число шагов пачки Box: "+count);
            value.steps=new PropImpactWireStep[count];
            for(int i=0;i<count;i++) value.steps[i]=new PropImpactWireStep {sequence=reader.ReadUInt(),x=reader.ReadFloat(),y=reader.ReadFloat(),
                vx=reader.ReadFloat(),vy=reader.ReadFloat(),startX=reader.ReadFloat(),startY=reader.ReadFloat(),cornerY=reader.ReadFloat(),seconds=reader.ReadFloat(),at=reader.ReadDouble()};
            if(!value.ValidHeader || reader.Position-start>PropImpactBatchData.MaximumWireBytes) throw new FormatException("Некорректный заголовок/размер пачки Box: "+value.prop);
            return value;
        }
    }

    // At most one ordinary batch per source per 1/30 s. Never approximate or omit an intervening
    // motion segment. Capacity flushes preserve evidence and explicitly diagnose an abnormal rate.
    public sealed class PropImpactBatchQueue
    {
        public const double Interval=1d/30;
        public const int MaximumSources=256;
        private sealed class Entry
        {
            public PropImpactBatchData header;
            public readonly List<PropImpactWireStep> steps=new(PropImpactBatchData.MaximumSteps);
            public double due;
        }
        private readonly Dictionary<string,Entry> sources=new(StringComparer.Ordinal);
        private readonly List<string> removed=new();
        private readonly Action<PropImpactBatchData> send;
        private readonly Action<string> warn;
        private readonly Func<PropImpactBatchData,bool> current;
        private string world,owner;
        public int SentBatches {get;private set;}
        public int SentSteps {get;private set;}
        public int DiscardedSteps {get;private set;}
        public int CapacityFlushes {get;private set;}
        public int PendingSources=>sources.Count;
        public PropImpactBatchQueue(Action<PropImpactBatchData> send,Action<string> warn,Func<PropImpactBatchData,bool> current)
        {this.send=send??throw new ArgumentNullException(nameof(send));this.warn=warn??throw new ArgumentNullException(nameof(warn));this.current=current??throw new ArgumentNullException(nameof(current));}
        public void Reset(string nextWorld,string nextOwner)
        {
            if(world==nextWorld && owner==nextOwner) return;
            Clear();world=nextWorld;owner=nextOwner;
        }
        public void Clear()
        {foreach(var entry in sources.Values) DiscardedSteps+=entry.steps.Count;sources.Clear();}
        public void Enqueue(PropImpactSample sample,double now)
        {
            if(sample==null || sample.world!=world || sample.owner!=owner || !double.IsFinite(now))
                throw new ArgumentException("Пачка Box не соответствует текущей эпохе отправителя.");
            var step=PropImpactWireStep.From(sample);
            if(!sources.TryGetValue(sample.prop,out var entry))
            {
                if(sources.Count>=MaximumSources)
                {
                    warn($"Переполнена очередь источников Box ({sources.Count}); досрочно отправлены накопленные шаги.");
                    foreach(var pending in sources.Values)
                        if(current(pending.header)) Flush(pending,now,true);else DiscardedSteps+=pending.steps.Count;
                    sources.Clear();
                }
                entry=new Entry {header=PropImpactBatchData.Header(sample),due=now+Interval};sources.Add(sample.prop,entry);
            }
            else if(!entry.header.SameSource(sample))
            {
                DiscardedSteps+=entry.steps.Count;entry.steps.Clear();entry.header=PropImpactBatchData.Header(sample);entry.due=now+Interval;
            }
            entry.steps.Add(step);
            if(entry.steps.Count==PropImpactBatchData.MaximumSteps) Flush(entry,now,true);
        }
        public void Step(double now)
        {
            if(!double.IsFinite(now)) throw new ArgumentException("Некорректное время отправки пачки Box.");
            removed.Clear();
            foreach(var pair in sources)
            {
                var entry=pair.Value;
                if(!current(entry.header)) {DiscardedSteps+=entry.steps.Count;removed.Add(pair.Key);continue;}
                if(entry.steps.Count>0 && now+1e-9>=entry.due) Flush(entry,now,false);
                // Retain an empty source for its cadence, but not an unbounded set of historic boxes.
                if(entry.steps.Count==0 && now-entry.due>1) removed.Add(pair.Key);
            }
            foreach(string id in removed) sources.Remove(id);
        }
        private void Flush(Entry entry,double now,bool capacity)
        {
            if(entry.steps.Count==0) return;
            var batch=entry.header;batch.steps=entry.steps.ToArray();entry.steps.Clear();
            if(capacity)
            {
                CapacityFlushes++;
                if((CapacityFlushes&(CapacityFlushes-1))==0) warn($"Досрочная отправка пачки Box: prop={batch.prop}, steps={batch.steps.Length}, overflow={CapacityFlushes}. Проверьте частоту физики.");
            }
            entry.due=now+Interval;SentBatches++;SentSteps+=batch.steps.Length;send(batch);
        }
    }
}
