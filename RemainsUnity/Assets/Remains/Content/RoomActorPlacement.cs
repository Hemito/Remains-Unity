using System;
using UnityEngine;

namespace Remains.Content
{
    // Placement data is independent of the preview and of network actor instances.
    public sealed class RoomActorPlacement : MonoBehaviour
    {
        [SerializeField,InspectorName("Устойчивый ID объекта")] private string stableId;
        [SerializeField,InspectorName("ID типа персонажа")] private string actorType;
        [SerializeField,InspectorName("Направление (−1 влево, 1 вправо)")] private int facing=1;
        [SerializeField,InspectorName("Закреплённая мишень (исходное свойство)")] private bool fixedPlacement;
        [SerializeField,InspectorName("Предпросмотр, не игровой персонаж")] private SpriteRenderer preview;
        public bool FixedPlacement=>fixedPlacement;
        [SerializeField,InspectorName("Начальное состояние NPC (для обычных персонажей)")] private NpcSpawnAsset spawn;
        public void SetSpawn(NpcSpawnAsset value)=>spawn=value;
        // A zombie placed buried (UnitZombie.setPos → zakop at the level's creation): its first state is hidden.
        [SerializeField,InspectorName("Зомби закопан (zakop)")] private bool buried;
        private bool concealedSlime;
        [NonSerialized] internal float healthMultiplier=1f;
        [NonSerialized] internal Remains.Domain.NpcOrders orders;
        public void SetConcealedSlime()=>concealedSlime=true;
        public void SetBuried(bool value)=>buried=value;
        [NonSerialized] internal ContainerLootEntry[] placedItems;
        public ContainerLootTable ReadInventory()=>Inventory(spawn,placedItems,stableId);
        internal static ContainerLootTable Inventory(NpcSpawnAsset spawn,ContainerLootEntry[] placedItems,string stableId)
        {
            var table=spawn?.ReadInventory();
            if(placedItems==null || placedItems.Length==0)return table;
            if(table==null)throw new InvalidOperationException($"Нет исходной таблицы для вложений NPC {stableId}");
            int count=table.entries.Length;
            Array.Resize(ref table.entries,count+placedItems.Length);
            placedItems.CopyTo(table.entries,count);
            table.Validate();
            return table;
        }
        public Remains.Domain.ActorState ReadNpc(RoomAuthoring room,string level)
        {
            if(fixedPlacement || spawn==null) throw new InvalidOperationException("Для NPC нужна обычная расстановка и начальное состояние: "+name);
            var actor=spawn.Create(Read(room),level);
            actor.health*=healthMultiplier;
            actor.orders=orders;
            if(concealedSlime) Remains.Domain.ConcealedSlime.Initialize(actor);
            if(buried) actor.creature=new Remains.Domain.NpcCreatureState {mode=Remains.Domain.ZombieBrain.BuriedMode};
            return actor;
        }
        public void Configure(string id,string type,int direction,bool anchored,SpriteRenderer view)
        {stableId=id;actorType=type;facing=direction;fixedPlacement=anchored;preview=view;RefreshPreview();}
        public TrainingPlacement Read(RoomAuthoring room)
        {
            var rect=RoomAuthoring.ReadRect(transform,room.transform);
            if(string.IsNullOrWhiteSpace(stableId) || string.IsNullOrWhiteSpace(actorType) || Math.Abs(facing)!=1 ||
                Mathf.Abs(rect.width-1)>.00001f || Mathf.Abs(rect.height-1)>.00001f)
                throw new InvalidOperationException($"Расстановка {name}: нужны ID, направление ±1 и единичный масштаб.");
            return new TrainingPlacement {id=stableId,type=actorType,x=rect.x,y=rect.y,facing=facing};
        }
        private void RefreshPreview() {if(preview!=null) preview.flipX=facing<0;}
        private void OnValidate()
        {
            RefreshPreview();
            if(Math.Abs(facing)!=1) Debug.LogWarning($"Расстановка {name}: неверное направление {facing}; ожидается −1 или 1.",this);
        }
    }
}
