using System;
using System.Collections.Generic;
using Remains.Networking;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{

    public sealed class AreaMusic : MonoBehaviour
    {
        private CoopSession session;
        private AreaMusicMap map;
        private RoomFormat.RoomFile listenerRoom;
        private float fadeSeconds;
        private CombatMusicState combat;
        private string areaTrack;
        private string graveWorld,graveBranch;
        private string sceneWorld,sceneBranch,sceneTrack;
        private AudioClip endingTrack;
        private AudioClip cinematic;
        private bool repeatCinematic;
        private readonly Dictionary<string,AudioClip> clips=new();
        private readonly HashSet<string> missing=new();
        private readonly AudioSource[] sources=new AudioSource[2];
        private readonly float[] weights=new float[2];
        private int active;
        private bool initialized;
        public string CurrentTrack {get;private set;}
        public string BackgroundTrack=>areaTrack;
        public int Changes {get;private set;}
        public float Volume {get;set;}
        public void Initialize(CoopSession session)
        {
            this.session=session;
            var asset=GameAssets.Load<MusicCatalogAsset>("Content/area-music");
            if(asset==null) throw new InvalidOperationException("Нет каталога Content/area-music.");
            var tracks=asset.CreateTracks();map=new AreaMusicMap(tracks);fadeSeconds=asset.FadeSeconds;Volume=asset.Volume;
            foreach(var track in tracks) clips.Add(track.id,track.clip);
            var combatTracks=asset.CreateCombatTracks();combat=new CombatMusicState(combatTracks);
            foreach(var track in combatTracks) clips.Add(track.id,track.clip);
            for(int i=0;i<2;i++)
            {
                var source=new GameObject("Музыка "+i).AddComponent<AudioSource>();source.transform.SetParent(transform,false);
                source.playOnAwake=false;source.loop=true;source.spatialBlend=0;source.volume=0;source.mute=Application.isBatchMode;sources[i]=source;
            }
            initialized=true;session.Changed+=Refresh;session.AttackReceived+=OnAttack;Refresh();
        }
        private void Refresh()
        {
            string level=session.LocalActor?.level;
            combat.SetContext(session.World?.worldId,level);
            combat.CheckBoss(session.World);
            if(level!=null && !session.Pause.IsPaused(level))
                foreach(var actor in session.World.actors) combat.ObservePreparation(session.World,actor);
            RefreshBackground(level,FactoryContentSources.ListenerRoom(session.World,session.LocalActor));
        }
        private void RefreshBackground(string level,RoomFormat.RoomFile room)
        {
            var world=session.World;
            if(listenerRoom!=room || sceneWorld!=world?.worldId || sceneBranch!=world?.branchId)
            {
                sceneTrack=null;
                sceneWorld=world?.worldId;
                sceneBranch=world?.branchId;
            }
            listenerRoom=room;
            string trackId=map.Select(level,room,out var unknown);
            if(unknown!=null && missing.Add(unknown))
                Debug.LogWarning($"Нет музыкальной привязки для локации {unknown}. Музыка выключена.",this);
            // Script.music continues after the last line until World.setLoc or combat restores the room track.
            if(combat.Track!=null)sceneTrack=null;
            else if(FactoryContentSources.SceneMusic(world,level,room) is {} cue)
            {
                if(!clips.ContainsKey(cue))throw new InvalidOperationException($"Нет музыки {cue} для встречи в {level}, {room.Template}.");
                sceneTrack=cue;
            }
            if(sceneTrack!=null)trackId=sceneTrack;
            // RoomsSerial2: crossing either music_rep area starts the good ending track
            // for the local listener. Keep it playing through the exit, even outside the area.
            if(level!="grave" || world?.campaign==null || !CampaignFinal.GoodEnding(world.campaign.reputation))
                graveWorld=graveBranch=null;
            else
            {
                if(graveWorld!=world.worldId || graveBranch!=world.branchId)
                {
                    if(!endingTrack)
                    {
                        var prefab=GameAssets.Load<GameObject>(CampaignEndingView.AssetKey);
                        if(!prefab || !prefab.TryGetComponent<CampaignEndingView>(out var view) || !view.GoodMusic)
                            throw new InvalidOperationException("Не задана музыка эпилога "+CampaignEndingView.AssetKey);
                        endingTrack=view.GoodMusic;
                        clips.Add(endingTrack.name,endingTrack);
                    }
                    if(FactoryContentSources.InEndingMusicZone(world,session.LocalActor))
                    {
                        graveWorld=world.worldId;
                        graveBranch=world.branchId;
                    }
                }
                if(graveWorld==world.worldId && graveBranch==world.branchId)trackId=endingTrack.name;
            }
            areaTrack=trackId;SelectTrack(combat.Track??areaTrack);
        }
        private void OnAttack(AttackEvent attack)
        {
            var local=session.LocalActor;
            if(local==null || attack.level!=local.level || session.Pause.IsPaused(local.level)) return;
            combat.ObserveAttack(session.World.Find(attack.attacker));
            if(sceneTrack!=null && combat.Track!=null)RefreshBackground(local.level,listenerRoom);
            else SelectTrack(combat.Track??areaTrack);
        }
        internal void Cinematic(AudioClip clip,bool repeat)
        {
            cinematic=clip;
            repeatCinematic=repeat;
            SelectTrack(combat.Track??areaTrack);
        }
        private void SelectTrack(string trackId)
        {
            if(cinematic)trackId=cinematic.name;
            if(trackId==CurrentTrack) return;
            CurrentTrack=trackId;Changes++;
            active=1-active;sources[active].Stop();weights[active]=0;sources[active].volume=0;
            sources[active].loop=!cinematic || repeatCinematic;
            sources[active].clip=cinematic?cinematic:trackId==null?null:clips[trackId];
            if(trackId!=null) sources[active].Play();
        }
        private void Update()
        {
            if(!initialized) return;
            // The local player can cross a room seam between session notifications.
            var actor=session.LocalActor;
            var room=FactoryContentSources.ListenerRoom(session.World,actor);
            if(room!=listenerRoom)RefreshBackground(actor?.level,room);
            if(combat.Step(Time.unscaledDeltaTime,session.Pause.IsPaused(session.LocalActor?.level))) SelectTrack(areaTrack);
            for(int i=0;i<2;i++)
            {
                float target=i==active && CurrentTrack!=null?1:0;
                weights[i]=Mathf.MoveTowards(weights[i],target,Time.unscaledDeltaTime/fadeSeconds);
                sources[i].volume=weights[i]*Mathf.Clamp01(Volume);
                if(target==0 && weights[i]==0 && sources[i].isPlaying) sources[i].Stop();
            }
        }
        private void OnDestroy() {if(session!=null) {session.Changed-=Refresh;session.AttackReceived-=OnAttack;}}
    }
}
