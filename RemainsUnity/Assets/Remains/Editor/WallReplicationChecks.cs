using System;
using System.Linq;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Persistence;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class WallReplicationChecks
    {
        public static void Check(WorldState original,string level,string id,Func<RoomLayout> load,string viewerId=null,Vector2? ordinary=null)
        {
            var host=StateJson.Copy(original);
            if(!host.actors.Any(a=>a.player && a.connected && a.level==level))
                host.actors.Add(new ActorState {id="wall-viewer",owner="guest",level=level,player=true,connected=true,
                    health=100,actorType="pony",anatomy="pony"});
            var live=StateJson.Copy(host);
            using var geometry=new SimulationGeometry(_=>load());
            geometry.Reconcile(live);
            var room=geometry.Get(level);
            bool Present()=>room.platforms.Any(s=>ordinary.HasValue
                ? !s.oneWay && new Rect(s.x,s.y,s.width,s.height).Contains(ordinary.Value):s.sourceWallBlockId==id);
            if(!Present())throw new InvalidOperationException("У гостя нет исходной стены "+id);
            var revision=geometry.OcclusionRevision(level);
            var field=new ExplorationField();
            Color32[] fog=null,map=null;
            if(viewerId!=null)
            {
                field.Refresh(live,live.Find(viewerId),room,revision);
                fog=field.Fog.ToArray();map=field.Map.ToArray();
            }
            var sender=new WorldTickComposer();
            var receiver=new WorldTickReceiver();
            WorldChanges.Track(host);
            sender.Next(host,part=>WorldChanges.IsMarked(host,part));
            receiver.Reset(StateJson.Copy(host),sender.Seq);
            if(!TerrainDurability.Damage(host,room,id,"wall-sync",float.MaxValue))
                throw new InvalidOperationException("Не разрушен блок "+id);
            host.revision++;
            var tick=sender.Next(host,part=>WorldChanges.IsMarked(host,part));
            var delta=tick?.lists.SingleOrDefault(l=>l.name=="wallBlocks");
            if(delta==null || !WorldTickReceiver.Changes(tick).Any(WorldChangeKind.WallBlocks) ||
                delta.appended!=(ordinary.HasValue?1:0) || delta.order!=null || delta.keys.Length!=1 ||
                delta.keys[0]!="wallBlocks:"+id)
                throw new InvalidOperationException("Ожидалось частичное обновление одного блока "+id);
            int applied=0;
            void Deliver(WorldTick message,bool replay=false)
            {
                WorldTickSender.Send(WorldTickSender.Encode(message),message,192,part=>
                {
                    var result=receiver.Receive(part,out var received);
                    if(replay && result!=WorldTickReceiver.Result.Ignored)
                        throw new InvalidOperationException("Повторная доставка изменила мир "+id);
                    if(result!=WorldTickReceiver.Result.Applied)return;
                    applied++;
                    live=WorldTickLists.ShallowCopy(live);
                    WorldTickApplier.Apply(live,receiver.LastParsed,ValidatedStateCopy.Copy);
                    geometry.Reconcile(live,WorldTickReceiver.Changes(received));
                });
            }
            Deliver(tick);
            Deliver(tick,true);
            var replica=live.wallBlocks.Single(b=>b.id==id);
            if(applied!=1 || !replica.Destroyed || ReferenceEquals(replica,receiver.Canonical.wallBlocks.Single(b=>b.id==id)) ||
                !ReferenceEquals(room,geometry.Get(level)) || Present() || geometry.OcclusionRevision(level)!=revision+1)
                throw new InvalidOperationException("У гостя не обновлены препятствия "+id);
            if(viewerId!=null)
            {
                if(!field.Refresh(live,live.Find(viewerId),room,geometry.OcclusionRevision(level)) ||
                    !field.Fog.Where((pixel,i)=>pixel.a<fog[i].a).Any() || field.Map.SequenceEqual(map))
                    throw new InvalidOperationException("После пролома нет нового обзора у гостя "+id);
                Debug.Log($"Обзор гостя: PASS — изменились туман и миникарта без движения у {id}.");
            }
            WorldChanges.Clear(host);
            var recovery=sender.Next(host,part=>WorldChanges.IsMarked(host,part),force:true);
            recovery.recovery=WorldTickLists.Template(host);
            Deliver(recovery);
            var json=receiver.Texts.Composition(recovery.recovery).Json;
            if(applied!=2 || json!=StateJson.ToJson(host) || geometry.OcclusionRevision(level)!=revision+1)
                throw new InvalidOperationException("Расхождение при восстановлении стены "+id);
            Debug.Log($"Передача пролома: PASS — {id}, один блок, повтор, обновление коллизии и восстановление.");
        }
    }
}
