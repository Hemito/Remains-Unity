using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Remains.Editor
{
    public static class QuickControlChecks
    {
        private static void Require(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Быстрые действия: "+context);
        }

        public static void Run()
        {
            var keys=KeyboardBindings.Defaults;
            var expected=new[]{Key.I,Key.O,Key.K,Key.L,Key.M,Key.J,Key.LeftBracket,Key.RightBracket,Key.P,
                Key.B,Key.Y,Key.Semicolon,Key.Quote,Key.Enter,Key.LeftCtrl};
            for(int i=0;i<expected.Length;i++)
                Require(keys.KeyFor((PlayerBinding)((int)PlayerBinding.PipItems+i))==expected[i],"клавиша "+expected[i]);
            WeaponCatalog.Load();Anatomy.Load();
            CheckItems();
            CheckWheel();
            CheckMovement();
            Debug.Log("Быстрые действия PASS: клавиши, зелья, резерв, руна, перезагрузчик, оружие, патроны, шаг Ctrl.");
        }

        private static ActorState Player()=>new(){id="quick-test",player=true,connected=true,health=100,
            level="hub",progression=new CharacterProgression()};

        private static void CheckItems()
        {
            var actor=Player();
            ItemStack Add(string id)=>InventoryStacks.Add(actor,SharedInventory.Create(id,1));
            var large=Add("item:potm3");var medium=Add("item:potm2");var small=Add("item:potm1");
            Add("item:sparklecola");
            var list=new QuickConsumables(ExportedContentCatalog.Load());
            Require(list.ManaPotion(actor)==null,"полный запас магии");
            ManaHealth.Spend(actor.progression,300);
            Require(list.ManaPotion(actor)==small,"из одинаково подходящих доз нужна первая по каталогу");
            Require(list.Select(actor,-1)==large && list.Select(actor,1)==small,"обход по кольцу");
            actor.inventoryReservations[small.id]=1;
            Require(list.ManaPotion(actor)==medium && list.Select(actor,0)==null && list.Select(actor,1)==medium,
                "зарезервированная стопка");
            var rune=Add("item:runa");var reboot=Add("item:reboot");
            var world=new WorldState();
            var door=new DoorState{level=actor.level,id="door",width=1,height=2,revision=1,
                skillLock=new DoorSkillLock{kind=LockSkillRules.Mechanical,difficulty=1}};
            world.doors.Add(door);
            var target=new InteractionTarget(InteractionKind.Door,door.id);
            ItemStack Tool()=>LockTools.QuickTool(world,actor,target);
            Require(Tool()==null,"простой замок не требует предмета");
            door.skillLock.difficulty=4;
            Require(Tool()==rune,"сложный механический замок");
            door.skillLock.kind=LockSkillRules.Electronic;
            Require(Tool()==reboot,"сложный электронный замок");
            door.trialSealed=true;
            Require(Tool()==null,"запечатанная дверь");
        }

        private static void CheckWheel()
        {
            var actor=Player();PlayerStarterInventory.Give(actor);
            var pistol=actor.inventory.Single(i=>i.definition=="pistol");
            Require(WeaponInventory.Select(actor,pistol.id,out _),"пистолет");
            var wheel=new QuickWheel();
            Require(wheel.Scroll(actor,false,1) && wheel.At(0)==pistol,"открытие на выбранном экземпляре");
            Require(wheel.Count>1 && wheel.Scroll(actor,false,-1) && wheel.At(0)!=pistol,"предыдущее оружие");
            var candidate=wheel.At(0);
            actor.inventoryReservations[candidate.id]=1;
            Require(wheel.Confirm(actor)==null && !wheel.Active,"резерв во время выбора");
            actor.inventoryReservations.Clear();
            var ammo=InventoryStacks.Add(actor,SharedInventory.Create("item:p10_1",5));
            Require(wheel.Scroll(actor,true,1),"альтернативные патроны");
            if(wheel.At(0)!=ammo)wheel.Scroll(actor,true,1);
            Require(wheel.Confirm(actor)==ammo && WeaponInventory.Selected(actor)==pistol,"выбор совместимых патронов");
            wheel.Scroll(actor,false,1);wheel.Scroll(actor,false,1);
            actor.lifecycleSequence++;
            Require(wheel.Confirm(actor)==null,"устаревший выбор после изменения жизни");
        }

        private static void CheckMovement()
        {
            var room=new RoomLayout{left=-20,right=20,bottom=-1,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface{x=-20,y=-1,width=40,height=1}}};
            foreach(int hz in new[]{30,60,144})
            {
                var actor=Player();
                var movement=new MovementController(room);
                for(int i=0;i<hz;i++)movement.Step(actor,Vector2.right,false,1f/hz,careful:true);
                Require(Mathf.Abs(actor.vx-1.8f)<.001f,$"медленный шаг при {hz} Гц, vx={actor.vx}");
                for(int i=0;i<hz;i++)movement.Step(actor,Vector2.right,false,1f/hz);
                Require(actor.vx>1.8f,$"обычный шаг после отпускания Ctrl при {hz} Гц");
            }
        }
    }
}
