using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.Serialization;

namespace Remains.Content
{
    // Private staging format for a synchronous room install. Each page goes through
    // StateJson's strict parser at the same nesting depth as the original list.
    internal static class RoomContentSnapshot
    {
        private const int PageSize=32;
        private sealed class Page<T> { public List<T> rows; }

        private abstract class Section
        {
            public readonly string Name;
            protected Section(string name)=>Name=name;
            public abstract void Copy(WorldState source,WorldState destination);
            public abstract IEnumerable<string> Text(WorldState source);
        }

        private sealed class Section<T> : Section
        {
            private readonly Func<WorldState,List<T>> list;
            public Section(string name,Func<WorldState,List<T>> list):base(name)=>this.list=list;

            public override IEnumerable<string> Text(WorldState source)
            {
                var entries=list(source);
                if(entries==null)yield break;
                for(int start=0;start<entries.Count;start+=PageSize)
                    yield return StateJson.ToJson(new Page<T>{rows=entries.GetRange(start,Math.Min(PageSize,entries.Count-start))});
            }

            public override void Copy(WorldState source,WorldState destination)
            {
                var from=list(source);
                var to=list(destination);
                if(from==null && to==null)return;
                if(from==null || to==null || to.Count!=0)
                    throw new InvalidOperationException($"Не удалось отделить список {Name} при подготовке мира {source.worldId}.");
                to.Capacity=from.Count;
                foreach(string text in Text(source))to.AddRange(StateJson.FromJson<Page<T>>(text).rows);
            }
        }

        // These lists dominate campaign saves. All other fields, including new ones
        // and mod extensions, stay in the header and are copied and checked as usual.
        private static readonly Section[] sections={
            new Section<ActorState>(nameof(WorldState.actors),w=>w.actors),
            new Section<ContainerState>(nameof(WorldState.containers),w=>w.containers),
            new Section<DoorState>(nameof(WorldState.doors),w=>w.doors),
            new Section<PropState>(nameof(WorldState.props),w=>w.props),
            new Section<LampState>(nameof(WorldState.lamps),w=>w.lamps),
            new Section<ExplosionState>(nameof(WorldState.explosions),w=>w.explosions),
            new Section<ProjectileState>(nameof(WorldState.projectiles),w=>w.projectiles),
            new Section<MineState>(nameof(WorldState.mines),w=>w.mines),
            new Section<HazardState>(nameof(WorldState.hazards),w=>w.hazards),
            new Section<WallBlockState>(nameof(WorldState.wallBlocks),w=>w.wallBlocks)
        };
        private static readonly string[] fields=sections.Select(section=>section.Name).ToArray();

        private static string Header(WorldState source)
        {
            string template=StateJson.ToJsonWithHoles(source,fields,out var holes,(_,_)=>"[]");
            return StateJson.FillHoles(template,holes);
        }

        internal static WorldState Copy(WorldState source)
        {
            var result=StateJson.FromJson<WorldState>(Header(source));
            foreach(var section in sections)section.Copy(source,result);
            return result;
        }

        // Compare the normalized copy exactly, without assembling another world-sized string.
        internal static IEnumerable<string> Text(WorldState source)
        {
            yield return Header(source);
            foreach(var section in sections)
            {
                yield return section.Name;
                foreach(string page in section.Text(source))yield return page;
            }
        }
    }
}
