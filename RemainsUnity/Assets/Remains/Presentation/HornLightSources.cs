using System;
using System.Collections.Generic;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    // Explicit initial visual tuning: small magic-coloured direct light, independent of the AI's carried-light rule.
    // The completed PonyVisual supplies both exact horn pose and its confirmed activity; no world/item scans here.
    public sealed class HornLightSources
    {
        public const float Reach=1.5f,EmitterWidth=.1f,RadianceScale=1;
        private sealed class Entry {public string Id;public readonly Vector4[] Points=new Vector4[1];}
        private readonly Dictionary<string,Entry> entries=new(StringComparer.Ordinal);
        private readonly HashSet<string> retained=new(StringComparer.Ordinal);
        private readonly List<string> gone=new();
        public void Append(IReadOnlyDictionary<string,ActorVisual> visuals,List<WorldLightEmission> output,Rect? visibleArea=null,RoomLayout room=null)
        {
            if(visuals==null || output==null)throw new ArgumentNullException(visuals==null?nameof(visuals):nameof(output));
            retained.Clear();
            foreach(var pair in visuals)
            {
                Vector2 position;
                Color color;
                float opacity;
                var pony=pair.Value as PonyVisual;
                if(pony!=null)
                {
                    if(!pony.TryGetHornLightPose(out position,out color,out opacity))continue;
                }
                else if(pair.Value is AtlasActorVisual atlas && atlas.TryGetFormLight(out position))
                {
                    // The potion leaves a small light inside the transformed body. Same occlusion as the horn.
                    color=new Color(.90f,.96f,1f);
                    opacity=.85f;
                }
                else continue;
                var affected=new Rect(position-Vector2.one*Reach,Vector2.one*(Reach*2));
                if(visibleArea.HasValue && !visibleArea.Value.Overlaps(affected))continue;
                // The moving rig may carry the horn past the body hull and into or beyond a wall.
                if(pony!=null)
                {
                    bool obstructed=pony.HornObstructed(room,position);
                    pony.SetHornObstructed(obstructed);
                    if(obstructed)continue;
                }
                if(string.IsNullOrEmpty(pair.Value.ActorId) || pair.Key!=pair.Value.ActorId)
                    throw new InvalidOperationException($"Свет персонажа: ID представления не совпал с ключом: actor={pair.Value.ActorId}, key={pair.Key}.");
                retained.Add(pair.Key);
                if(!entries.TryGetValue(pair.Key,out var entry))
                {entry=new Entry{Id="horn:"+pair.Key};entries.Add(pair.Key,entry);}
                entry.Points[0]=new Vector4(position.x,position.y,1,0);
                var bounds=new Rect(position-Vector2.one*.02f,Vector2.one*.04f);
                output.Add(new WorldLightEmission(entry.Id,entry.Points,bounds,color*RadianceScale,EmitterWidth,Reach,opacity));
            }
            gone.Clear();foreach(var id in entries.Keys)if(!retained.Contains(id))gone.Add(id);
            foreach(var id in gone)entries.Remove(id);
        }
        public void Clear(){entries.Clear();retained.Clear();gone.Clear();}
    }
}
