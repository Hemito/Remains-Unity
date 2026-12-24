using System;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Content
{
    public sealed class RoomDoorAuthoring : MonoBehaviour
    {
        [SerializeField,InspectorName("Устойчивый ID размещения")] private string stableId;
        [SerializeField,InspectorName("Начальное состояние: открыта")] private bool initiallyOpen;
        [SerializeField,InspectorName("Ключ поверхности для попаданий")] private string surfaceTexture;
        [SerializeField,InspectorName("Настройки замка")] private DoorSkillLock skillLock;
        public void Configure(string id,bool open,string surface)
        {stableId=id;initiallyOpen=open;surfaceTexture=surface;GetComponent<DoorView>().Show(open);}
        public string StableId=>stableId;
        private bool requiresSignal,remoteOnly;
        internal void RequireSignal(bool remote=false){requiresSignal=true;remoteOnly=remote;}
        private int alarmLevel;
        private double closeDelay;
        internal void ConfigureCloseDelay(double seconds)=>closeDelay=seconds;
        internal void ConfigureAlarm(int difficulty)=>alarmLevel=difficulty;
        public void ConfigureSkillLock(DoorSkillLock value)=>skillLock=value;
        public DoorState Read(RoomAuthoring room,string level)
        {
            var view=GetComponent<DoorView>();
            if(view==null || view.Definition==null) throw new InvalidOperationException($"Размещение проёма {name}: нет DoorView или определения.");
            var rect=RoomAuthoring.ReadRect(transform,room.transform);var size=view.Definition.Size;view.Definition.Validate();
            var result=new DoorState {id=stableId,switchLocked=requiresSignal,alarmLevel=alarmLevel,closeDelay=closeDelay,definition=view.Definition.Id,level=level,
                x=rect.x-size.x*rect.width*.5f,y=rect.y,width=size.x*rect.width,height=size.y*rect.height,
                surfaceTexture=surfaceTexture,open=initiallyOpen,interactive=!remoteOnly && view.Definition.Interactive};
            if(view.Definition.MaxHealth>0)
                result.integrity=new DoorIntegrity {maxHealth=view.Definition.MaxHealth,health=view.Definition.MaxHealth};
            if(view.Definition.CapabilityVersion==1)
            {
                var interaction=view.Definition.InteractionSize;
                float width=interaction.x*rect.width,height=interaction.y*rect.height;
                result.interaction=new DoorInteractionVolume {offsetX=(result.width-width)*.5f,offsetY=0,width=width,height=height};
            }
            if(skillLock!=null && skillLock.difficulty>0)
                result.skillLock=new DoorSkillLock {kind=skillLock.kind,difficulty=skillLock.difficulty,
                    masterRank=skillLock.masterRank,blocksRune=skillLock.blocksRune,unlocked=initiallyOpen || skillLock.unlocked,lockHealth=skillLock.lockHealth};
            result.Validate();return result;
        }
        private void OnValidate()
        {
            if(GeneratedRoomComponent.Adding(this))return;
            if(string.IsNullOrWhiteSpace(stableId) || string.IsNullOrWhiteSpace(surfaceTexture))
                Debug.LogWarning($"Размещение двери {name}: задайте устойчивый ID и ключ поверхности.",this);
            if(TryGetComponent<DoorView>(out var view) && view.Definition!=null) view.Show(initiallyOpen);
        }
    }
}
