using System;
using System.Collections.Generic;
using Mirror;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class PropImpactBatchChecks
    {
        public static void RunBatch()
        {try {Run();EditorApplication.Exit(0);} catch(Exception failure) {Debug.LogException(failure);EditorApplication.Exit(1);}}
        public static void Run()
        {
            foreach(int fps in new[]{60,240}) foreach(int crates in new[]{1,4}) Rate(fps,crates);
            EpochsAndCapacity();SourceCapacity();CanonicalWire();
            Debug.Log("PropImpactBatchChecks: PASS — точные шаги 60/240 Гц, 1/4 ящика, 30 пачек/с, Mirror bytes/roundtrip, epoch/pause/capacity и каноническая форма.");
        }
        private static void Require(bool value,string reason)
        {if(!value) throw new InvalidOperationException("Пачки Box: "+reason);}
        private static PropImpactSample Source(int crate,uint sequence,int fps=240,int generation=1)
        {
            float start=(sequence-1)*6f/fps,end=sequence*6f/fps;
            const string world="12a4567890abcdef12a4567890abcdef",owner="connection:123456789";
            string prop="factory:0:container:checked-box:"+crate;
            return new PropImpactSample {world=world,owner=owner,prop=prop,level="factory:0",generation=generation,sequence=sequence,
                id=PropImpactRules.SampleId(world,prop,generation,sequence),x=end,y=1,vx=6,vy=0,
                path=new PropImpactPath {startX=start,startY=1,cornerY=1,seconds=1f/fps}};
        }
        private static int Pack(PropImpactBatchData batch,out PropImpactBatchData decoded)
        {
            using var writer=NetworkWriterPool.Get();NetworkMessages.Pack(new PropImpactSampleMessage {batch=batch},writer);
            var reader=new NetworkReader(writer.ToArraySegment());
            Require(reader.ReadUShort()==NetworkMessageId<PropImpactSampleMessage>.Id,"Mirror потерял тип сообщения");
            decoded=reader.Read<PropImpactSampleMessage>().batch;
            Require(reader.Position==writer.Position,"Mirror оставил непрочитанные поля пачки");return writer.Position;
        }
        private static void Rate(int fps,int crates)
        {
            long bytes=0;int batches=0,steps=0,maximumPacket=0,warnings=0;
            var sequences=new Dictionary<string,uint>(StringComparer.Ordinal);
            var reference=Source(0,1,fps);
            var queue=new PropImpactBatchQueue(batch=>
            {
                batches++;int count=Pack(batch,out var decoded);bytes+=count;maximumPacket=Math.Max(maximumPacket,count);
                for(int i=0;i<decoded.steps.Length;i++)
                {
                    var actual=decoded.Sample(i);sequences.TryGetValue(actual.prop,out uint previous);
                    Require(actual.sequence==previous+1,"Пропущен или переставлен фактический шаг");
                    sequences[actual.prop]=actual.sequence;steps++;
                    int crate=int.Parse(actual.prop.Substring(actual.prop.LastIndexOf(':')+1));
                    Require(StateJson.ToJson(actual)==StateJson.ToJson(Source(crate,actual.sequence,fps)),"Wire изменил путь/скорость/ID шага");
                }
            },_=>warnings++,_=>true);
            queue.Reset(reference.world,reference.owner);
            for(int frame=0;frame<fps;frame++)
            {
                double now=(double)frame/fps;queue.Step(now);
                for(int crate=0;crate<crates;crate++) queue.Enqueue(Source(crate,(uint)frame+1,fps),now);
            }
            queue.Step(1);
            Require(steps==fps*crates && sequences.Count==crates,"Финальные шаги остались в очереди/потеряны");
            Require(batches<=30*crates && warnings==0 && queue.CapacityFlushes==0,"Обычная частота превысила 30 пачек/с на ящик");
            Require(maximumPacket<=1100,"Обычная пачка не помещается в транспортный фрагмент");
            Require(bytes<=32768L*crates,"Исходящий поток одного ящика превысил 32 КиБ/с");
            Debug.Log($"Box batches: fps={fps}, crates={crates}, steps={steps}, batches={batches}, bytes={bytes}, maxPacket={maximumPacket}; без учёта KCP/UDP и числа получателей.");
        }
        private static void EpochsAndCapacity()
        {
            int sent=0,steps=0,warnings=0;bool active=true;int generation=1;
            var queue=new PropImpactBatchQueue(batch=>{sent++;steps+=batch.steps.Length;},_=>warnings++,batch=>active && batch.generation==generation);
            var sample=Source(0,1);queue.Reset(sample.world,sample.owner);queue.Enqueue(sample,0);
            queue.Reset("another-world",sample.owner);queue.Step(1);
            Require(sent==0 && queue.DiscardedSteps==1,"Смена мира отправила старую траекторию");
            queue.Reset(sample.world,sample.owner);queue.Enqueue(sample,1);queue.Reset(sample.world,"another-owner");queue.Step(2);
            Require(sent==0 && queue.DiscardedSteps==2,"Смена владельца отправила старую траекторию");
            queue.Reset(sample.world,sample.owner);queue.Enqueue(sample,2);generation=2;queue.Step(3);
            Require(sent==0 && queue.DiscardedSteps==3,"Новое поколение отправило старый шаг");
            queue.Enqueue(Source(0,1,generation:2),3);active=false;queue.Step(4);
            Require(sent==0 && queue.DiscardedSteps==4,"Пауза/неактивная зона отправила старый шаг");
            active=true;generation=1;queue.Enqueue(Source(0,1),4);
            generation=2;queue.Enqueue(Source(0,1,generation:2),4);queue.Step(5);
            Require(sent==1 && steps==1 && queue.DiscardedSteps==5,"Замена эпохи одной Box смешала поколения");
            queue.Clear();sent=steps=0;generation=1;
            for(uint sequence=1;sequence<=PropImpactBatchData.MaximumSteps+1;sequence++) queue.Enqueue(Source(0,sequence),6);
            queue.Step(7);
            Require(steps==PropImpactBatchData.MaximumSteps+1 && sent==2 && warnings>0 && queue.CapacityFlushes==1,
                "Capacity должна досрочно отправить все шаги с диагностикой, а не потерять переполнение");
        }
        private static void CanonicalWire()
        {
            var source=Source(0,1);source.width=.8f;source.height=.9f;source.anchorHeight=.2f;source.mass=47;
            source.friendlyPlayers=true;source.at=123.456;
            var batch=PropImpactBatchData.Header(source);batch.steps=new[]{PropImpactWireStep.From(source)};
            using var writer=NetworkWriterPool.Get();NetworkMessages.Pack(new PropImpactSampleAccepted {batch=batch},writer);
            var reader=new NetworkReader(writer.ToArraySegment());reader.ReadUShort();
            var decoded=reader.Read<PropImpactSampleAccepted>().batch;
            Require(reader.Position==writer.Position && StateJson.ToJson(decoded.Sample(0))==StateJson.ToJson(source),
                "Подтверждение потеряло канонические размеры/массу/время/фильтр игроков");
            using var raw=NetworkWriterPool.Get();raw.WritePropImpactBatchData(batch);var corrupt=raw.ToArray();
            // Wire step is uint + 8 floats + double = 44 bytes; count is checked before allocation.
            corrupt[corrupt.Length-44-1]=255;bool rejected=false;
            try {new NetworkReader(new ArraySegment<byte>(corrupt)).ReadPropImpactBatchData();} catch(FormatException) {rejected=true;}
            Require(rejected,"Wire принял неограниченный count массива");
        }
        private static void SourceCapacity()
        {
            int steps=0,warnings=0;
            var sample=Source(0,1);
            var queue=new PropImpactBatchQueue(batch=>steps+=batch.steps.Length,_=>warnings++,_=>true);
            queue.Reset(sample.world,sample.owner);
            for(int crate=0;crate<=PropImpactBatchQueue.MaximumSources;crate++)
            {
                queue.Enqueue(Source(crate,1),0);
                Require(queue.PendingSources<=PropImpactBatchQueue.MaximumSources,"Очередь источников превысила предел памяти");
            }
            queue.Step(1);
            Require(steps==PropImpactBatchQueue.MaximumSources+1 && warnings>0,"Переполнение источников потеряло шаги или не диагностировано");
        }
    }
}
