using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Presentation
{
    // One pass per composition. Keep first-source order and the original draw order within each source.
    public sealed class ProjectedShadowGroups
    {
        public sealed class Group
        {
            public string SourceId {get;internal set;}
            public Rect Bounds {get;internal set;}
            internal readonly List<ProjectedLightShadow> masks=new();
            public IReadOnlyList<ProjectedLightShadow> Masks=>masks;
        }

        private readonly Dictionary<string,Group> bySource=new(StringComparer.Ordinal);
        private readonly List<Group> groups=new();
        private readonly Stack<Group> spare=new();
        private readonly HashSet<string> flashes=new(StringComparer.Ordinal);
        public int Count=>groups.Count;
        public Group this[int index]=>groups[index];
        public Group Find(string id)=>bySource.TryGetValue(id,out var group)?group:null;
        public bool IsFlash(string id)=>flashes.Contains(id);

        public void Prepare(IReadOnlyList<ProjectedLightShadow> masks,IReadOnlyList<string> flashIds)
        {
            foreach(var group in groups)
            {
                group.masks.Clear();
                group.SourceId=null;
                spare.Push(group);
            }
            groups.Clear();bySource.Clear();flashes.Clear();
            if(flashIds!=null)for(int i=0;i<flashIds.Count;i++)flashes.Add(flashIds[i]);
            if(masks==null)return;
            for(int i=0;i<masks.Count;i++)
            {
                var shadow=masks[i];
                var b=shadow.WorldBounds;
                if(!bySource.TryGetValue(shadow.SourceId,out var group))
                {
                    group=spare.Count>0?spare.Pop():new Group();
                    group.SourceId=shadow.SourceId;
                    group.Bounds=b;
                    groups.Add(group);
                    bySource.Add(group.SourceId,group);
                }
                else
                {
                    var r=group.Bounds;
                    group.Bounds=Rect.MinMaxRect(Mathf.Min(r.xMin,b.xMin),Mathf.Min(r.yMin,b.yMin),
                        Mathf.Max(r.xMax,b.xMax),Mathf.Max(r.yMax,b.yMax));
                }
                group.masks.Add(shadow);
            }
        }
    }
}
