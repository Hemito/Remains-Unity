using System;
using System.Collections.Generic;
using System.IO;
using Remains.Domain;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Networking
{
    // Wire only. A tick and every published recovery keep the complete original part strings.
    // These anchors are hints for finding long common runs, never a parser for JSON or attack IDs.
    internal static class ActorJournalDelta
    {
        const string Explosions="\""+nameof(ActorState.resolvedExplosions)+"\":[";
        const string Attacks="\""+nameof(ActorState.resolvedAttacks)+"\":[";
        const int Minimum=1024;
        const char Marker='@';

        [Serializable] sealed class Patch
        {
            public string first,middle,last,checksum;
            public int explosions,attacks;
        }

        static int Match(string prior,int start,string next,int at,int limit)
        {
            if(start<0 || at<0)return 0;
            int length=Math.Min(prior.Length-start,limit-at);
            int n=0;
            while(n<length && prior[start+n]==next[at+n])n++;
            // The literal remainder must be encodable by itself as UTF-8.
            if(n>0 && char.IsHighSurrogate(next[at+n-1]))n--;
            return n;
        }

        static string Pack(string prior,string next,ref long remaining)
        {
            int a=next.IndexOf(Attacks,StringComparison.Ordinal);
            int e=next.IndexOf(Explosions,StringComparison.Ordinal);
            if(a<0)a=next.Length;
            if(e<0 || e>a)e=a;
            int x=e==a?0:Match(prior,prior.IndexOf(Explosions,StringComparison.Ordinal),next,e,a);
            int y=a==next.Length?0:Match(prior,prior.IndexOf(Attacks,StringComparison.Ordinal),next,a,next.Length);
            if(x+y<Minimum || x+y>remaining)return next;
            remaining-=x+y;
            return Marker+StateJson.ToJson(new Patch
            {
                first=next.Substring(0,e),middle=next.Substring(e+x,a-e-x),last=next.Substring(a+y),
                explosions=x,attacks=y,checksum=Hash128.Compute(next).ToString()
            });
        }

        public static WorldTick ForWire(WorldTick tick)
        {
            WorldTick wire=null;
            long remaining=SnapshotTransfer.MaximumBytes;
            for(int i=0;i<tick.lists.Count;i++)
            {
                var entry=tick.lists[i];
                if(entry.journalBases==null)continue;
                for(int j=0;j<entry.texts.Length;j++)
                {
                    if(!entry.journalBases.TryGetValue(entry.keys[j],out string prior))continue;
                    string packed=Pack(prior,entry.texts[j],ref remaining);
                    if(ReferenceEquals(packed,entry.texts[j]))continue;
                    wire??=tick.CopyEnvelope();
                    if(ReferenceEquals(wire.lists[i],entry))wire.lists[i]=entry.CopyTexts();
                    wire.lists[i].texts[j]=packed;
                }
            }
            return wire??tick;
        }

        public static void Expand(WorldTick tick,WorldTickTexts baseline)
        {
            long remaining=SnapshotTransfer.MaximumBytes;
            foreach(var entry in tick.lists)
            {
                if(entry.name!="actors" || entry.texts==null)continue;
                var seen=new HashSet<string>(StringComparer.Ordinal);
                for(int i=0;i<entry.texts.Length;i++)
                {
                    if(entry.keys==null || i>=entry.keys.Length || string.IsNullOrEmpty(entry.keys[i]) || !seen.Add(entry.keys[i]))
                        throw new InvalidDataException($"Тик {tick.seq}, неверный ключ персонажа в позиции {i}.");
                    string wire=entry.texts[i];
                    if(string.IsNullOrEmpty(wire) || wire[0]!=Marker)continue;
                    string key=entry.keys[i];
                    string prior=baseline.ActorText(key);
                    var patch=StateJson.FromJson<Patch>(wire.Substring(1));
                    if(prior==null || patch?.first==null || patch.middle==null || patch.last==null ||
                        patch.explosions<0 || patch.attacks<0 || i>=entry.texts.Length-entry.appended ||
                        (long)patch.explosions+patch.attacks<Minimum || (long)patch.explosions+patch.attacks>remaining)
                        throw new InvalidDataException($"Тик {tick.seq}, неверные части журналов {key}.");
                    remaining-=patch.explosions+patch.attacks;
                    int Start(string anchor,int length)
                    {
                        if(length==0)return 0;
                        int at=prior.IndexOf(anchor,StringComparison.Ordinal);
                        if(at<0 || length>prior.Length-at)
                            throw new InvalidDataException($"Тик {tick.seq}, отсутствует часть журнала {key}, длина {length}.");
                        return at;
                    }
                    int e=Start(Explosions,patch.explosions),a=Start(Attacks,patch.attacks);
                    int size=checked(patch.first.Length+patch.explosions+patch.middle.Length+patch.attacks+patch.last.Length);
                    string full=string.Create(size,(patch,prior,e,a),(dest,state)=>
                    {
                        var p=state.patch;
                        p.first.AsSpan().CopyTo(dest);
                        dest=dest.Slice(p.first.Length);
                        state.prior.AsSpan(state.e,p.explosions).CopyTo(dest);
                        dest=dest.Slice(p.explosions);
                        p.middle.AsSpan().CopyTo(dest);
                        dest=dest.Slice(p.middle.Length);
                        state.prior.AsSpan(state.a,p.attacks).CopyTo(dest);
                        p.last.AsSpan().CopyTo(dest.Slice(p.attacks));
                    });
                    if(Hash128.Compute(full).ToString()!=patch.checksum)
                        throw new InvalidDataException($"Тик {tick.seq}, не совпадает восстановленная запись {key}.");
                    entry.texts[i]=full;
                }
            }
        }
    }
}
