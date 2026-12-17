using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Remains.Presentation
{
    internal sealed class WallBlockArtwork : IDisposable
    {
        private readonly Dictionary<string, SpriteRenderer> renderers = new(StringComparer.Ordinal);
        private readonly Dictionary<string, bool> pending = new(StringComparer.Ordinal);
        private Material material;
        private Action<IReadOnlyDictionary<Vector2Int,bool>> refresh;
        private readonly Dictionary<string,Vector2Int> cells=new(StringComparer.Ordinal);
        private readonly HashSet<Vector2Int> removed=new();
        private readonly Dictionary<Vector2Int,bool> changes=new();
        public void Bind(Action<IReadOnlyDictionary<Vector2Int,bool>> action)=>refresh=action;
        public void Begin()
        {
            changes.Clear();
            foreach(var p in removed)changes[p]=true;
        }
        public void Cell(string id,Vector2Int p,bool intact)
        {
            cells[id]=p;
            if(removed.Contains(p)==intact)changes[p]=intact;
            else changes.Remove(p);
        }

        public void Stage(string id, RoomWallBlock block, bool intact, RoomTileArtAsset art, Transform parent)
        {
            if (!renderers.TryGetValue(id, out var renderer))
            {
                if (!intact) return;
                var texture = art.Texture(block.texture);
                if (texture == null)
                    throw new InvalidOperationException($"Нет текстуры {block.texture} для разрушаемого блока {id}.");
                material ??= WorldArtworkMaterial.CreateForSpriteRenderer();
                var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    Vector2.zero, 1, 0, SpriteMeshType.FullRect);
                var node = new GameObject(id){layer=ExplorationMemory.SceneryLayer};
                node.transform.SetParent(parent, false);
                node.transform.localPosition = new Vector3(block.x, block.y, 0);
                node.transform.localScale = new Vector3(block.width / texture.width, block.height / texture.height, 1);
                renderer = node.AddComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.sharedMaterial = material;
                renderer.sortingOrder = RoomTerrainView.FrontOrder;
                renderer.enabled = false;
                renderers.Add(id, renderer);
            }
            if (renderer.enabled != intact) pending[id] = intact;
            else pending.Remove(id);
        }

        internal bool Visible(string id) => cells.TryGetValue(id,out var p)?!removed.Contains(p):renderers.TryGetValue(id, out var renderer) && renderer.enabled;

        public void Publish()
        {
            if(changes.Count>0)
            {
                refresh(changes);
                foreach(var change in changes)
                    if(change.Value)removed.Remove(change.Key);else removed.Add(change.Key);
                changes.Clear();
            }
            foreach (var change in pending)
                renderers[change.Key].enabled = change.Value;
            pending.Clear();
        }

        public void Dispose()
        {
            foreach (var renderer in renderers.Values)
            {
                renderer.enabled = false;
                Release(renderer.sprite);
                Release(renderer.gameObject);
            }
            refresh=null;cells.Clear();changes.Clear();removed.Clear();
            renderers.Clear();
            pending.Clear();
            Release(material);
            material = null;
        }

        private static void Release(Object item)
        {
            if (item == null) return;
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }
    }
}
