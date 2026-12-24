using System;
using UnityEngine;
using Remains.Domain;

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
        // Only change this placement's copied inventory. Ordinary NPCs share the same spawn asset.
        [NonSerialized] internal string upgradedWeapon;
        private string Upgrade(string weapon)
        {
            string requested=OriginalWeaponIds.Runtime(upgradedWeapon,1);
            if(weapon==requested)return weapon;
            if(weapon!=OriginalWeaponIds.Runtime(upgradedWeapon,0))
                throw new InvalidOperationException($"У {stableId} ожидалось оружие {upgradedWeapon}, получено {weapon}.");
            return requested;
        }
        public ContainerLootTable ReadInventory()
        {
            var table=Inventory(spawn,placedItems,stableId);
            if(upgradedWeapon==null)return table;
            var gun=table?.entries==null?null:Array.Find(table.entries,e=>e.id=="weapon");
            if(gun?.weaponState==null)
                throw new InvalidOperationException($"Нет оружия {upgradedWeapon} в инвентаре {stableId}.");
            gun.definition=Upgrade(gun.definition);
            gun.weaponState.rounds=WeaponCatalog.Get(gun.definition).magazineSize;
            table.Validate();
            return table;
        }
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
            if(upgradedWeapon!=null)actor.weapon=Upgrade(actor.weapon);
            actor.health*=healthMultiplier;
            actor.orders=orders;
            // Location.createUnit applies home/atk to both authored and random spawns, including back rooms.
            string parent=WorldFactories.ParentLevel(level);
            if(parent=="pi")actor.orders|=NpcOrders.PlayerFaction;
            else if(parent=="pi_atk" && NpcCreatureBehaviours.Fixed(ActorTypes.Get(actor.actorType).behavior))
            {
                actor.orders|=NpcOrders.PlayerFaction;
                actor.turretControl=TurretControl.Allied;
            }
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
