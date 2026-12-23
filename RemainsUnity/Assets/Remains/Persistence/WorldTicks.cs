using System;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json;
using Remains.Domain;
using Remains.Serialization;

namespace Remains.Persistence
{
    // Transport v2 (docs/history/transport-v2-design-20261023.md): a world tick carries only the parts that changed
    // since the previous tick (marked, replaced, added or removed objects) and the world's own fields when they
    // changed. Cost follows the change: unchanged parts are found by object identity, not by serialization.
    [Serializable] public sealed class WorldTick
    {
        public string world;
        public long seq;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)]
        public long? doorWorldRevision;
        public string skeleton;           // the world without its part lists (null: unchanged)
        public string recovery;           // a recovery point: the world template (part lists as markers) of this tick
        public List<WorldTickList> lists=new();
        internal WorldTick CopyEnvelope()
        {
            var copy=(WorldTick)MemberwiseClone();
            copy.lists=new List<WorldTickList>(lists);
            return copy;
        }
    }
    [Serializable] public sealed class WorldTickList
    {
        // Immutable previous part texts are only needed while encoding this tick.
        internal Dictionary<string,string> journalBases;
        internal WorldTickList CopyTexts()
        {
            var copy=(WorldTickList)MemberwiseClone();
            copy.texts=(string[])texts.Clone();
            copy.journalBases=null;
            return copy;
        }
        public string name;
        public string[] keys,texts;        // changed or added parts
        public string[] removed;           // keys gone from the list
        public string[] order;             // full order for removals and reorders
        public int appended;               // last N changed keys extend the previous order
    }

    public static class WorldTickLists
    {
        public static readonly string[] Names=SnapshotPartCache.ListNames;
        internal static readonly FieldInfo[] ListFields=Array.ConvertAll(Names,FieldOf);
        // The world's own fields (everything but the part lists): copied from the skeleton on the receiver.
        internal static readonly FieldInfo[] WorldFields=Array.FindAll(typeof(WorldState).GetFields(BindingFlags.Instance|BindingFlags.Public),
            field=>!field.IsNotSerialized && Array.IndexOf(Names,field.Name)<0);
        private static FieldInfo FieldOf(string name)=>typeof(WorldState).GetField(name)??throw new InvalidOperationException("Нет списка мира "+name);
        internal static System.Collections.IList List(WorldState world,int index)=>(System.Collections.IList)ListFields[index].GetValue(world);
        internal static bool Slow(int index)=>Names[index]=="actors" || Names[index]=="projectiles";
        // A receiver's working copy: the same part objects in new lists (a tick then replaces only its parts there).
        public static WorldState ShallowCopy(WorldState world)
        {
            var copy=new WorldState();
            foreach(var field in WorldFields) field.SetValue(copy,field.GetValue(world));
            foreach(var field in ListFields) field.SetValue(copy,Activator.CreateInstance(field.FieldType,field.GetValue(world)));
            return copy;
        }
        internal static Type ItemType(int index)=>ListFields[index].FieldType.GetGenericArguments()[0];
        internal static string Key(string list,object item,int position)=>list+":"+(SnapshotPartCache.PartId(item)??"#"+position);
        // The world JSON with each part list as its SnapshotPartCache marker (a composition's template).
        public static string Template(WorldState world)=>StateJson.ToJson(world,MarkerLists);
        private static readonly JsonConverter[] MarkerLists={new MarkerList()};
        // Converter checks run for every value written; a set lookup instead of a scan.
        private static readonly HashSet<Type> ListTypes=new(Array.ConvertAll(ListFields,field=>field.FieldType));
        private sealed class MarkerList : JsonConverter
        {
            public override bool CanRead=>false;
            public override bool CanConvert(Type type)=>ListTypes.Contains(type);
            public override object ReadJson(JsonReader reader,Type type,object existing,JsonSerializer serializer)=>throw new NotSupportedException();
            public override void WriteJson(JsonWriter writer,object value,JsonSerializer serializer)
            {
                var field=Array.Find(ListFields,f=>f.FieldType==value.GetType());
                writer.WriteRawValue(SnapshotPartCache.Marker(field.Name));
            }
        }
        // The world with every part list written as [] (the skeleton both sides compare and apply).
        public static string Skeleton(WorldState world)=>StateJson.ToJson(world,EmptyLists);
        // The same without the per-frame fields that have their own messages (level clocks, moving platforms, grenade
        // flights): it tells whether a fast tick must carry the skeleton; a slow tick compares the whole one.
        public static string StableSkeleton(WorldState world)=>StateJson.ToJson(world,EmptyStable);
        private static readonly HashSet<Type> Volatile=new() {typeof(List<LevelSimulationTime>),typeof(List<MovingPlatformState>),typeof(List<GrenadeState>)};
        private static readonly JsonConverter[] EmptyLists={new Empty(false)};
        private static readonly JsonConverter[] EmptyStable={new Empty(true)};
        private sealed class Empty : JsonConverter
        {
            private readonly bool volatileToo;
            public Empty(bool volatileToo) {this.volatileToo=volatileToo;}
            public override bool CanRead=>false;
            public override bool CanConvert(Type type)=>ListTypes.Contains(type) || volatileToo && Volatile.Contains(type);
            public override object ReadJson(JsonReader reader,Type type,object existing,JsonSerializer serializer)=>throw new NotSupportedException();
            public override void WriteJson(JsonWriter writer,object value,JsonSerializer serializer) {writer.WriteStartArray();writer.WriteEndArray();}
        }
    }

    internal sealed class ReferenceComparer : IEqualityComparer<object>
    {
        public static readonly ReferenceComparer Instance=new();
        public new bool Equals(object a,object b)=>ReferenceEquals(a,b);
        public int GetHashCode(object value)=>System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }
    // Host side: remembers each list's objects, keys and texts of the previous tick.
    public sealed class WorldTickComposer
    {
        private sealed class ListMemory {public object[] Objects=Array.Empty<object>();public string[] Keys=Array.Empty<string>(),Texts=Array.Empty<string>();public long[] Revisions=Array.Empty<long>();public bool[] Finished=Array.Empty<bool>();public uint[] Hashes=Array.Empty<uint>();}
        private readonly ListMemory[] memory=new ListMemory[WorldTickLists.Names.Length];
        private string worldId,skeleton,stable;
        private long stableRevision=long.MinValue;
        private long skeletonRevision;
        private long seq;
        public long Seq=>seq;
        public int LastChangedParts {get;private set;}
        // Marked parts this call serialized (the caller unmarks them: this composer is the marks' only consumer).
        public readonly List<object> Consumed=new();
        // Motion-marked actors this call serialized (the caller drops their motion marks).
        public readonly List<object> MotionConsumed=new();
        // A motion-only change (WorldChanges.MarkMotion: the sample already reached clients in its PoseMessage) is
        // refreshed in one call of MotionSlots by the key's slot, fast or slow: each moving actor reaches the
        // canonical copies within MotionSlots ticks and no tick carries every moving actor at once.
        // 100 ticks (~5 s): the text only serves recovery copies, and each refresh costs every client a whole actor.
        public const int MotionSlots=100;
        private long passes;
        private bool InSlot(uint hash)=>((ulong)hash+(ulong)passes)%MotionSlots==0;
        private static uint Hash(string key)=>(uint)StringComparer.Ordinal.GetHashCode(key);
        // Rolling audit (as SnapshotPartCache did): each slow tick re-serializes the unmarked parts of one slot in
        // AuditEvery; a changed text is a mutation without WorldChanges.Mark, reported and sent.
        public const int AuditEvery=30;
        // Passes per slow tick in the session cadence (50 ms ticks, 1 s slow ticks): the lists diffed by every tick
        // audit one slot of AuditEvery*SlowEvery per pass, so no slow tick audits a thirtieth of the world at once.
        public const int SlowEvery=20;
        private long round;
        public int LastUnmarked {get;private set;}
        private static readonly HashSet<string> warnedUnmarked=new(StringComparer.Ordinal);
        // The world at the last tick as a snapshot composition: the template and the remembered part texts.
        public SnapshotPartCache.Composition Composition(string template)
        {
            if(worldId==null) throw new InvalidOperationException("Состав тиков ещё не видел мир.");
            var sets=new SnapshotPartCache.PartSet[memory.Length];int parts=0;
            for(int i=0;i<memory.Length;i++) {sets[i]=new SnapshotPartCache.PartSet(WorldTickLists.Names[i],memory[i].Keys,memory[i].Texts);parts+=memory[i].Keys.Length;}
            SnapshotPartCache.OrderLists(template,sets);
            return new SnapshotPartCache.Composition(template,sets,parts,0);
        }

        public WorldTickComposer() {for(int i=0;i<memory.Length;i++) memory[i]=new ListMemory();}

        private static readonly int DoorList=Array.IndexOf(WorldTickLists.Names,"doors");

        // Publish one ordinary toggle between scheduled ticks. Do not advance the audit or
        // motion slots. Structural changes and concurrent state marks use the regular diff.
        public bool TryDoor(WorldState world,int slot,out WorldTick tick)
        {
            tick=null;
            if(worldId==null || worldId!=world.worldId || world.revision!=stableRevision+1 ||
                (uint)slot>=(uint)world.doors.Count)return false;
            var door=world.doors[slot];
            var before=memory[DoorList];
            if(!WorldChanges.IsOnlyMarked(world,door) || before.Objects.Length!=world.doors.Count ||
                !ReferenceEquals(before.Objects[slot],door) || before.Keys[slot]!=WorldTickLists.Key("doors",door,slot))return false;
            for(int i=0;i<memory.Length;i++)
                if(WorldTickLists.List(world,i).Count!=memory[i].Objects.Length)return false;
            string text=StateJson.ToJson(door);
            if(text==before.Texts[slot])return false;
            tick=new WorldTick {world=worldId,seq=seq+1,doorWorldRevision=world.revision};
            tick.lists.Add(new WorldTickList {name="doors",keys=new[]{before.Keys[slot]},texts=new[]{text}});
            // An in-flight recovery may still refer to the prior array.
            before.Texts=(string[])before.Texts.Clone();
            before.Texts[slot]=text;
            stableRevision=world.revision;
            Consumed.Clear();Consumed.Add(door);MotionConsumed.Clear();
            LastChangedParts=1;LastUnmarked=0;seq=tick.seq;
            return true;
        }

        // The first call (or a new world) remembers the world and returns null: the receiver starts from a full copy.
        // Afterwards: the tick since the previous call, or null when nothing changed.
        // slow=false skips the lists that have their own fast messages (actors: ActorMessage/PoseMessage, projectiles:
        // their flight messages); their state still reaches the receiver's world on the next slow tick. A fast tick
        // still refreshes the actors of its motion slot (motionMarked).
        public WorldTick Next(WorldState world,Func<object,bool> marked,bool slow=true,bool force=false,Func<object,bool> motionMarked=null)
        {
            if(world==null) throw new ArgumentNullException(nameof(world));
            bool fresh=worldId!=world.worldId;
            if(fresh) slow=true;
            var tick=new WorldTick {world=world.worldId,seq=seq+1};
            int changed=0;Consumed.Clear();MotionConsumed.Clear();LastUnmarked=0;
            if(slow) round++;
            passes++;
            for(int index=0;index<memory.Length;index++)
            {
                var list=WorldTickLists.List(world,index);
                WorldTickList entry;
                if(!slow && WorldTickLists.Slow(index))
                {
                    if(WorldTickLists.Names[index]!="actors" || motionMarked==null || fresh) continue;
                    entry=RefreshMotion(list,memory[index],marked,motionMarked,ref changed);
                }
                else entry=Diff(WorldTickLists.Names[index],list,memory[index],fresh,marked,motionMarked,slow,force && slow,ref changed);
                if(entry!=null) tick.lists.Add(entry);
            }
            // The skeleton travels whole; a fast tick sends it only when more than the per-frame fields changed, and
            // looks only after a world revision (shared operations commit one); anything else reaches the slow tick.
            if(slow || world.revision!=stableRevision)
            {
                string nextStable=WorldTickLists.StableSkeleton(world);
                if(slow || nextStable!=stable)
                {
                    string nextSkeleton=WorldTickLists.Skeleton(world);
                    if(nextSkeleton!=skeleton && !OnlySentDoorRevision(world))tick.skeleton=nextSkeleton;
                    skeleton=nextSkeleton;
                    skeletonRevision=world.revision;
                    stable=nextStable;
                }
                stableRevision=world.revision;
            }
            LastChangedParts=changed;
            if(fresh) {worldId=world.worldId;seq=0;tick.seq=1;if(!force) return null;}
            if(tick.skeleton==null && tick.lists.Count==0 && !force) return null;
            seq=tick.seq;
            return tick;
        }

        // A scheduled tick still checks all metadata after one or more door messages.
        // Compare at the last full revision without mutating the live world or copying its lists.
        private bool OnlySentDoorRevision(WorldState world)
        {
            if(worldId!=world.worldId || world.revision!=stableRevision || skeletonRevision==stableRevision)return false;
            var prior=new WorldState();
            foreach(var field in WorldTickLists.WorldFields)field.SetValue(prior,field.GetValue(world));
            prior.revision=skeletonRevision;
            return WorldTickLists.Skeleton(prior)==skeleton;
        }

        private bool Audited(bool slowList,uint hash,bool slow)=>slowList?slow && ((ulong)hash+(ulong)round)%AuditEvery==0:
            ((ulong)hash+(ulong)passes)%(AuditEvery*SlowEvery)==0;
        private void ReportUnmarked(string key,string was,string now)
        {
            LastUnmarked++;
            int at=0;while(at<was.Length && at<now.Length && was[at]==now[at]) at++;
            int quote=was.LastIndexOf("\":",Math.Max(0,at-1),StringComparison.Ordinal);
            int start=quote<0?-1:was.LastIndexOf('"',Math.Max(0,quote-1));
            string field=start<0?"?":was.Substring(start+1,quote-start-1);
            if(warnedUnmarked.Add(key.Substring(0,key.IndexOf(':'))+"."+field))
                UnityEngine.Debug.LogWarning($"Непомеченное изменение части мира (аудит тиков): {key}, поле {field} — нет WorldChanges.Mark в месте изменения; часть отправлена.");
        }
        private static void RememberJournals(ref Dictionary<string,string> bases,object item,string key,string text)
        {
            if(item is ActorState actor && (actor.resolvedAttacks?.Count??0)+(actor.resolvedExplosions?.Count??0)>=16)
                (bases??=new Dictionary<string,string>(StringComparer.Ordinal))[key]=text;
        }
        // Fast tick: the motion-slot actors of an unchanged actor list. Marked, revised or replaced actors wait for the
        // slow tick, which serializes them whole (their state keeps the timing it had).
        private WorldTickList RefreshMotion(System.Collections.IList list,ListMemory before,Func<object,bool> marked,Func<object,bool> motionMarked,ref int changed)
        {
            int count=list.Count;
            if(before.Objects.Length!=count || before.Revisions.Length!=count || before.Hashes.Length!=count) return null;
            for(int i=0;i<count;i++) if(!ReferenceEquals(before.Objects[i],list[i])) return null;
            Dictionary<string,string> bases=null;
            string[] texts=null;List<string> changedKeys=null,changedTexts=null;
            for(int i=0;i<count;i++)
            {
                var item=list[i];
                if(item==null || !InSlot(before.Hashes[i]) || !motionMarked(item) || marked(item) || ((ActorState)item).revision!=before.Revisions[i]) continue;
                MotionConsumed.Add(item);
                string text=StateJson.ToJson(item);
                if(text==before.Texts[i]) continue;
                RememberJournals(ref bases,item,before.Keys[i],before.Texts[i]);
                texts??=(string[])before.Texts.Clone();   // a returned composition may still hold the previous array
                texts[i]=text;
                (changedKeys??=new List<string>()).Add(before.Keys[i]);(changedTexts??=new List<string>()).Add(text);
            }
            if(texts==null) return null;
            before.Texts=texts;changed+=changedKeys.Count;
            return new WorldTickList {name="actors",journalBases=bases,keys=changedKeys.ToArray(),texts=changedTexts.ToArray()};
        }
        private WorldTickList Diff(string name,System.Collections.IList list,ListMemory before,bool fresh,Func<object,bool> marked,Func<object,bool> motionMarked,bool slow,bool recovery,ref int changed)
        {
            int count=list.Count;
            bool always=SnapshotPartCache.AlwaysSerialized(name);
            // Same objects at the same positions (the usual tick): only marked parts are serialized again.
            int prefix=before.Objects.Length;
            bool retained=!fresh && prefix<=count;
            for(int i=0;retained && i<prefix;i++) retained=ReferenceEquals(before.Objects[i],list[i]);
            bool aligned=retained && prefix==count;
            bool appended=retained && prefix<count;
            var objects=aligned?before.Objects:new object[count];
            var keys=aligned?before.Keys:new string[count];
            var hashes=aligned?before.Hashes:new uint[count];
            bool slowList=WorldTickLists.Slow(Array.IndexOf(WorldTickLists.Names,name));
            var texts=aligned?before.Texts:new string[count];
            List<string> changedKeys=null,changedTexts=null;
            // Actors also change through their own revision (ownership, health, generation) without a mark, as the
            // snapshot composition treats them (SnapshotPartCache.ComposeActor).
            bool actors=name=="actors";
            var revisions=actors?(aligned?before.Revisions:new long[count]):null;
            // Flights: serialized while flying and once more when they finish (the landing state), then no longer.
            var finished=always?(aligned?before.Finished:new bool[count]):null;
            Dictionary<string,string> previousText=null,bases=null;
            Dictionary<object,int> previousIndex=null;
            // Appends keep every old position. Copy the cached prefix once without building
            // lookup tables. Pending changes in it still go through the ordinary aligned path.
            if(appended)
            {
                Array.Copy(before.Objects,objects,prefix);
                Array.Copy(before.Keys,keys,prefix);
                Array.Copy(before.Hashes,hashes,prefix);
                Array.Copy(before.Texts,texts,prefix);
                if(actors) Array.Copy(before.Revisions,revisions,prefix);
                if(always) Array.Copy(before.Finished,finished,prefix);
            }
            else if(!aligned && !fresh)
            {
                previousText=new Dictionary<string,string>(before.Keys.Length,StringComparer.Ordinal);
                for(int i=0;i<before.Keys.Length;i++) previousText[before.Keys[i]]=before.Texts[i];
                // The same object elsewhere in the list keeps its text unless marked or revised (no re-serialization of a
                // whole list because one actor object was replaced).
                previousIndex=new Dictionary<object,int>(before.Objects.Length,ReferenceComparer.Instance);
                for(int i=0;i<before.Objects.Length;i++) if(before.Objects[i]!=null) previousIndex[before.Objects[i]]=i;
            }
            for(int i=0;i<count;i++)
            {
                var item=list[i];
                // On a recovery tick capture each connected player at the current authoritative pose.
                // Waiting for its motion slot can leave several consecutive saves with the same old
                // position. The most recent simulation step may also precede the next pose message.
                bool capturePlayer=recovery && actors && item is ActorState {player:true,connected:true};
                long revision=actors?((ActorState)item)?.revision??0:0;
                bool ended=always && item is ProjectileState done && done.finished;
                if(retained && i<prefix)
                {
                    bool revised=actors && revision!=before.Revisions[i];
                    if(revised) Change(ref revisions,before.Revisions,i,revision);
                    bool isMarked=item!=null && marked(item);
                    if(isMarked) Consumed.Add(item);
                    // Flights progress without marks; a finished flight no longer changes.
                    bool flying=always && !(ended && before.Finished[i]);
                    if(always && ended!=before.Finished[i]) Change(ref finished,before.Finished,i,ended);
                    // A motion-only change waits for its slot; its stale text is not an unmarked change.
                    bool moved=actors && item!=null && motionMarked!=null && motionMarked(item);
                    bool refresh=capturePlayer || moved && InSlot(hashes[i]);
                    bool audited=!capturePlayer && !isMarked && !revised && !flying && !moved && Audited(slowList,hashes[i],slow);
                    if(!flying && !revised && !isMarked && !audited && !refresh) continue;
                    if(moved) MotionConsumed.Add(item);
                    string text=item==null?"null":StateJson.ToJson(item);
                    if(text==texts[i]) continue;
                    if(audited) ReportUnmarked(keys[i],texts[i],text);
                    if(actors)RememberJournals(ref bases,item,keys[i],texts[i]);
                    Change(ref texts,before.Texts,i,text);
                    (changedKeys??=new List<string>()).Add(keys[i]);
                    (changedTexts??=new List<string>()).Add(text);
                    continue;
                }
                objects[i]=item;
                if(actors) revisions[i]=revision;
                if(always) finished[i]=ended;
                bool markedItem=item!=null && marked(item);
                if(markedItem) Consumed.Add(item);
                keys[i]=WorldTickLists.Key(name,item,i);hashes[i]=Hash(keys[i]);
                int at=-1;
                bool known=previousIndex!=null && item!=null && previousIndex.TryGetValue(item,out at);
                bool flyingItem=always && !(finished[i] && known && before.Finished.Length>at && before.Finished[at]);
                bool movedItem=actors && item!=null && motionMarked!=null && motionMarked(item);
                if(known && !capturePlayer && !flyingItem && !markedItem && !(movedItem && InSlot(hashes[i])) &&
                    (!actors || before.Revisions.Length>at && before.Revisions[at]==revisions[i]) && before.Keys[at]==keys[i])
                {texts[i]=before.Texts[at];continue;}
                if(movedItem) MotionConsumed.Add(item);
                texts[i]=item==null?"null":StateJson.ToJson(item);
                if(fresh) continue;
                if(previousText!=null && previousText.TryGetValue(keys[i],out var was))
                {
                    if(was==texts[i])continue;
                    if(actors)RememberJournals(ref bases,item,keys[i],was);
                }
                (changedKeys??=new List<string>()).Add(keys[i]);
                (changedTexts??=new List<string>()).Add(texts[i]);
            }
            string[] removed=null,order=null;
            if(!retained && !fresh)
            {
                var present=new HashSet<string>(keys,StringComparer.Ordinal);
                var gone=new List<string>();
                foreach(string key in before.Keys) if(!present.Contains(key)) gone.Add(key);
                if(gone.Count>0) removed=gone.ToArray();
                bool sameOrder=before.Keys.Length==keys.Length;
                for(int i=0;sameOrder && i<keys.Length;i++) sameOrder=before.Keys[i]==keys[i];
                if(!sameOrder) order=keys;
            }
            before.Objects=objects;before.Keys=keys;before.Hashes=hashes;before.Texts=texts;if(actors) before.Revisions=revisions;if(always) before.Finished=finished;
            changed+=changedKeys?.Count??0;
            if(fresh || changedKeys==null && removed==null && order==null) return null;
            return new WorldTickList {name=name,journalBases=bases,keys=changedKeys?.ToArray()??Array.Empty<string>(),
                texts=changedTexts?.ToArray()??Array.Empty<string>(),removed=removed,order=order,appended=appended?count-prefix:0};
        }

        // A prepared recovery may still hold the previous text array on the save worker.
        private static void Change<T>(ref T[] values,T[] previous,int index,T value)
        {
            if(ReferenceEquals(values,previous)) values=(T[])previous.Clone();
            values[index]=value;
        }
    }

    // Receiver side: the part texts of a world kept by its ticks, so a recovery copy is composed exactly as the host's
    // (the same texts and template) without serializing the world.
    public sealed class WorldTickTexts
    {
        private readonly List<string>[] keys=new List<string>[WorldTickLists.Names.Length];
        private readonly Dictionary<string,(string text,int position)>[] texts=new Dictionary<string,(string,int)>[WorldTickLists.Names.Length];
        // Published arrays may still be read by a background save. Collect changed slots until
        // the next recovery point, then copy only the affected text arrays, never the published keys.
        private readonly SnapshotPartCache.PartSet[] published=new SnapshotPartCache.PartSet[WorldTickLists.Names.Length];
        private readonly HashSet<int>[] changed=new HashSet<int>[WorldTickLists.Names.Length];
        private static readonly int ActorList=Array.IndexOf(WorldTickLists.Names,"actors");
        internal string ActorText(string key)=>texts[ActorList].TryGetValue(key,out var part)?part.text:null;
        internal bool Locate(int index,string key,out int position)
        {
            bool found=texts[index].TryGetValue(key,out var part);
            position=part.position;
            return found;
        }
        public WorldTickTexts(WorldState world):this(SnapshotPartCache.Split(world).Lists) {}
        internal WorldTickTexts(SnapshotPartCache.PartSet[] baseline)
        {
            foreach(var set in baseline)
            {
                int index=Array.IndexOf(WorldTickLists.Names,set.Name);
                published[index]=set;
                changed[index]=new HashSet<int>();
                keys[index]=new List<string>(set.Keys);texts[index]=new Dictionary<string,(string,int)>(set.Keys.Length,StringComparer.Ordinal);
                for(int i=0;i<set.Keys.Length;i++) texts[index][set.Keys[i]]=(set.Texts[i],i);
            }
        }
        public void Apply(WorldTick tick)
        {
            foreach(var entry in tick.lists)
            {
                int index=Array.IndexOf(WorldTickLists.Names,entry.name);
                if(entry.order!=null || entry.appended!=0 || entry.removed?.Length>0)
                {
                    published[index]=null;
                    changed[index].Clear();
                }
                if(entry.removed!=null) foreach(string key in entry.removed) texts[index].Remove(key);
                var parts=texts[index];
                var order=keys[index];
                int count=entry.keys?.Length??0;
                for(int i=0;i<count;i++)
                {
                    string key=entry.keys[i];
                    if(i>=count-entry.appended)
                    {
                        parts[key]=(entry.texts[i],order.Count);
                        order.Add(key);
                    }
                    else
                    {
                        int position=parts.TryGetValue(key,out var old)?old.position:-1;
                        if(published[index]!=null)
                        {
                            if(position<0)throw new System.IO.InvalidDataException("Тексты тиков: нет позиции "+key);
                            changed[index].Add(position);
                        }
                        parts[key]=(entry.texts[i],position);
                    }
                }
                if(entry.order==null) continue;
                order.Clear();
                foreach(string key in entry.order)
                {
                    parts[key]=(parts[key].text,order.Count);
                    order.Add(key);
                }
            }
        }
        public SnapshotPartCache.Composition Composition(string template)
        {
            var sets=new SnapshotPartCache.PartSet[keys.Length];int parts=0;
            for(int i=0;i<keys.Length;i++)
            {
                var previous=published[i];
                if(previous==null || changed[i].Count>0)
                {
                    var order=previous?.Keys??keys[i].ToArray();
                    var values=previous==null?new string[order.Length]:(string[])previous.Texts.Clone();
                    void CopySlot(int slot)
                    {
                        if(!texts[i].TryGetValue(order[slot],out var part) || part.position!=slot)
                            throw new System.IO.InvalidDataException("Тексты тиков: неверная позиция части "+order[slot]);
                        values[slot]=part.text;
                    }
                    if(previous==null)
                        for(int k=0;k<order.Length;k++)CopySlot(k);
                    else foreach(int k in changed[i])CopySlot(k);
                    published[i]=new SnapshotPartCache.PartSet(WorldTickLists.Names[i],order,values);
                    changed[i].Clear();
                }
                sets[i]=published[i];parts+=sets[i].Keys.Length;
            }
            SnapshotPartCache.OrderLists(template,sets);
            return new SnapshotPartCache.Composition(template,sets,parts,0);
        }
    }

    // Receiver side: applies a tick to a world by part keys. The whole tick is checked before anything changes.
    public static class WorldTickApplier
    {
        public sealed class Parsed
        {
            internal WorldState Skeleton;
            internal long? DoorWorldRevision;
            internal readonly List<(int index,WorldTickList entry,object[] items,int[] positions)> Lists=new();
            public int IndexedWrites {get;internal set;}
        }
        public static void Apply(WorldState world,WorldTick tick)=>Apply(world,Parse(world,tick),null);
        // Parse everything first: a malformed part leaves every world untouched.
        public static Parsed Parse(WorldState world,WorldTick tick,WorldTickTexts baseline=null)
        {
            if(world==null || tick==null) throw new ArgumentNullException(world==null?nameof(world):nameof(tick));
            if(tick.world!=world.worldId) throw new System.IO.InvalidDataException($"Тик другого мира: {tick.world}, ожидается {world.worldId}.");
            if(tick.doorWorldRevision is long revision &&
                (world.revision==long.MaxValue || revision!=world.revision+1 || tick.skeleton!=null || tick.recovery!=null ||
                 tick.lists?.Count!=1 || tick.lists[0] is not {name:"doors",appended:0,order:null,removed:null,keys:{Length:1}}))
                throw new System.IO.InvalidDataException($"Тик двери {tick.seq}: неверная ревизия {world.revision} → {revision} или состав изменений.");
            var result=new Parsed {Skeleton=tick.skeleton==null?null:StateJson.FromJson<WorldState>(tick.skeleton),
                DoorWorldRevision=tick.doorWorldRevision};
            var parsed=result.Lists;
            foreach(var entry in tick.lists)
            {
                int index=Array.IndexOf(WorldTickLists.Names,entry.name);
                if(index<0) throw new System.IO.InvalidDataException("Тик: неизвестный список мира "+entry.name);
                if((entry.keys?.Length??0)!=(entry.texts?.Length??0)) throw new System.IO.InvalidDataException("Тик: ключи и тексты списка "+entry.name+" не совпадают.");
                var type=WorldTickLists.ItemType(index);
                var items=new object[entry.keys?.Length??0];
                for(int i=0;i<items.Length;i++)
                {
                    items[i]=entry.texts[i]=="null"?null:StateJson.FromJson(entry.texts[i],type);
                    if(tick.doorWorldRevision.HasValue && (items[i] is not DoorState door || entry.keys[i]!="doors:"+door.id))
                        throw new System.IO.InvalidDataException("Тик двери: состояние не соответствует ключу "+entry.keys[i]);
                    if(type==typeof(ActorState) && (items[i] is not ActorState actor || entry.keys[i]!="actors:"+actor.id))
                        throw new System.IO.InvalidDataException("Тик: персонаж не соответствует ключу "+entry.keys[i]);
                    if(type==typeof(MechanismButtonState) && (items[i] is not MechanismButtonState button ||
                        string.IsNullOrWhiteSpace(button.id) || entry.keys[i]!="mechanismButtons:"+button.id))
                        throw new System.IO.InvalidDataException("Тик: кнопка механизма не соответствует ключу "+entry.keys[i]);
                    if(type==typeof(PaintPage))
                    {
                        if(items[i] is not PaintPage page || entry.keys[i]!="paintPages:"+page.id ||
                            !int.TryParse(page.id,out int ordinal))
                            throw new System.IO.InvalidDataException("Тик рисунков не соответствует ключу "+entry.keys[i]);
                        PaintPage.Validate(page,ordinal);
                    }
                    if(type!=typeof(WallBlockState)) continue;
                    if(items[i] is not WallBlockState block || entry.keys[i]!="wallBlocks:"+block.id)
                        throw new System.IO.InvalidDataException("Тик: запись разрушаемого блока не соответствует ключу "+entry.keys[i]);
                    try {block.Validate();}
                    catch(InvalidOperationException error)
                    {
                        throw new System.IO.InvalidDataException("Тик: некорректный разрушаемый блок "+entry.keys[i],error);
                    }
                }
                if(entry.appended==0)
                {
                    int[] positions=null;
                    if(baseline!=null && entry.order==null && entry.removed==null)
                    {
                        positions=new int[items.Length];
                        for(int i=0;i<items.Length;i++)
                            if(!baseline.Locate(index,entry.keys[i],out positions[i]))
                                throw new System.IO.InvalidDataException("Тик: отсутствует изменяемая часть "+entry.keys[i]);
                    }
                    parsed.Add((index,entry,items,positions));
                    continue;
                }
                // Restore the exact canonical order once. The live copy may have local predictions.
                if(entry.appended<0 || entry.appended>items.Length || entry.order!=null || entry.removed!=null)
                    throw new System.IO.InvalidDataException("Тик: неверное расширение списка "+entry.name);
                var current=WorldTickLists.List(world,index);
                var order=new string[current.Count+entry.appended];
                var known=new HashSet<string>(StringComparer.Ordinal);
                for(int i=0;i<current.Count;i++) known.Add(order[i]=WorldTickLists.Key(entry.name,current[i],i));
                int start=items.Length-entry.appended;
                for(int i=0;i<start;i++)
                    if(!known.Contains(entry.keys[i])) throw new System.IO.InvalidDataException("Тик: отсутствует изменяемая часть "+entry.keys[i]);
                for(int i=start;i<items.Length;i++)
                {
                    int position=current.Count+i-start;
                    string key=entry.keys[i];
                    if(!known.Add(key) || key!=WorldTickLists.Key(entry.name,items[i],position))
                        throw new System.IO.InvalidDataException("Тик: неверная новая часть "+key);
                    order[position]=key;
                }
                parsed.Add((index,new WorldTickList {name=entry.name,keys=entry.keys,texts=entry.texts,order=order},items,null));
            }
            return result;
        }
        private static bool Matches(System.Collections.IList list,WorldTickList entry,int[] positions)
        {
            for(int i=0;i<positions.Length;i++)
            {
                int slot=positions[i];
                if((uint)slot>=(uint)list.Count || WorldTickLists.Key(entry.name,list[slot],slot)!=entry.keys[i]) return false;
            }
            return true;
        }

        // copy=null: the parsed objects themselves (once); otherwise detached copies (a second world from one parse).
        public static void Apply(WorldState world,Parsed tick,Func<object,Type,object> copy)
            =>Apply(world,tick,copy,out _);

        // These slots belong to this particular application, never to the canonical list alone.
        // Null requires reconciliation by ID. Empty means the actor list was untouched.
        public static void Apply(WorldState world,Parsed tick,Func<object,Type,object> copy,out int[] actorSlots)
        {
            actorSlots=Array.Empty<int>();
            bool sawActors=false;
            WorldState skeleton=tick.Skeleton==null?null:copy==null?tick.Skeleton:(WorldState)copy(tick.Skeleton,typeof(WorldState));
            foreach(var (index,source,parts,positions) in tick.Lists)
            {
                var entry=source;var type=WorldTickLists.ItemType(index);
                var items=copy==null?parts:Array.ConvertAll(parts,item=>item==null?null:copy(item,type));
                var list=WorldTickLists.List(world,index);
                // Predictions can shift the live list. Verify every slot before writing any of them.
                bool aligned=positions!=null && Matches(list,entry,positions);
                if(entry.name=="actors")
                {
                    actorSlots=aligned && !sawActors?positions:null;
                    sawActors=true;
                    // Reconciliation must keep world order, including for nonstandard senders.
                    if(actorSlots!=null)
                        for(int i=1;i<actorSlots.Length;i++)
                            if(actorSlots[i]<=actorSlots[i-1]) {actorSlots=null;break;}
                }
                if(aligned)
                {
                    for(int i=0;i<items.Length;i++) list[positions[i]]=items[i];
                    tick.IndexedWrites+=items.Length;
                    continue;
                }
                var byKey=new Dictionary<string,object>(list.Count,StringComparer.Ordinal);
                for(int i=0;i<list.Count;i++) byKey[WorldTickLists.Key(entry.name,list[i],i)]=list[i];
                if(entry.removed!=null) foreach(string key in entry.removed) byKey.Remove(key);
                var added=new List<string>();
                for(int i=0;i<items.Length;i++) {if(!byKey.ContainsKey(entry.keys[i])) added.Add(entry.keys[i]);byKey[entry.keys[i]]=items[i];}
                if(entry.order!=null)
                {
                    list.Clear();
                    foreach(string key in entry.order)
                    {
                        if(!byKey.TryGetValue(key,out var item)) throw new System.IO.InvalidDataException("Тик: порядок списка "+entry.name+" ссылается на отсутствующую часть "+key);
                        list.Add(item);
                    }
                    continue;
                }
                if(added.Count>0) throw new System.IO.InvalidDataException("Тик: новые части списка "+entry.name+" без порядка: "+added[0]);
                for(int i=0;i<list.Count;i++)
                {
                    string key=WorldTickLists.Key(entry.name,list[i],i);
                    if(byKey.TryGetValue(key,out var item)) list[i]=item;
                }
            }
            if(skeleton!=null) foreach(var field in WorldTickLists.WorldFields) field.SetValue(world,field.GetValue(skeleton));
            else if(tick.DoorWorldRevision is long revision)world.revision=revision;
        }
    }
}
