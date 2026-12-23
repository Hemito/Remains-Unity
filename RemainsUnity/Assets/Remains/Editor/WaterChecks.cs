using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Editor
{
    internal static class WaterChecks
    {
        public static void Breathing()
        {
            CosmeticCatalog.Load();
            ArmorProtectionCatalog.Load();
            var actor=new ActorState {id="diver",owner="peer",player=true,connected=true,health=100,actorType="pony",anatomy="pony",
                character="check",level="sewer",inventory={new ItemStack{id="suit",definition="armor.antirad",count=1}}};
            PlayerBreathing.Step(actor,WaterDepth.Swimming,10);
            PlayerBreathing.Step(actor,WaterDepth.Swimming,0);
            actor=Remains.Serialization.StateJson.Copy(actor);
            if(PlayerBreathing.Remaining(actor)!=70)throw new InvalidOperationException("Расход воздуха без костюма");
            PlayerBreathing.Step(actor,WaterDepth.Shallow,1);
            if(actor.oxygenSpent!=0)throw new InvalidOperationException("Воздух на мелководье");
            if(!CosmeticEquipment.TryEquip(actor,"suit",false,out string reason))throw new InvalidOperationException(reason);
            PlayerBreathing.Step(actor,WaterDepth.Swimming,40);
            if(PlayerBreathing.Remaining(actor)!=70)throw new InvalidOperationException("Расход воздуха в костюме");
            actor.oxygenSpent=992.5f;
            float time=PlayerBreathing.Step(actor,WaterDepth.Swimming,2);
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            if(time!=1 || !receiver.Suffocate(actor,time) || actor.health!=94 || actor.damageSequence!=1)
                throw new InvalidOperationException("Неверный урон при исчерпании воздуха");
            receiver.Suffocate(actor,20);
            if(!actor.down || actor.health!=0)throw new InvalidOperationException("Нет нокдауна от удушья");
            Debug.Log("Breathing PASS");
        }

        public static void Shore()
        {
            var room=new RoomLayout {id="water-check",left=0,right=8,bottom=0,top=6,
                platforms=new[]{new RoomSurface {x=4,y=0,width=4,height=3}},
                ladders=Array.Empty<RoomLadder>(),water=RoomWater.Create(new[]{"~~~~....","~~~~....","~~~~...."},1)};
            RoomSurfaces.Prepare(room);
            var hull=Anatomy.Movement("pony");
            var feet=new Vector2(4-hull.width*.5f,3-hull.height*.8f);
            float Step(Vector2 input)
            {
                var actor=new ActorState {id="shore",level=room.id,anatomy="pony",health=100,connected=true,player=true,Position=feet};
                var controller=new MovementController(room,MovementSettings.Load());
                for(int i=0;i<15;i++)controller.Step(actor,input,false,1f/60);
                return actor.y;
            }
            if(Step(Vector2.one)<2.99f || Step(Vector2.right)>=3 || Step(Vector2.down)>=feet.y ||
                room.WaterAt(new Vector2(2,2.4f),hull.height)!=WaterDepth.Shallow ||
                room.WaterAt(new Vector2(5,2.4f),hull.height)!=WaterDepth.Dry)
                throw new InvalidOperationException("Ошибка выхода на берег, погружения или мелководья.");
            foreach(int rate in new[]{30,60,144})
            {
                float Peak(bool held)
                {
                    var swimmer=new ActorState {id="swimmer",level=room.id,anatomy="pony",health=100,
                        connected=true,player=true,Position=new Vector2(2,1.3f)};
                    var motion=new MovementController(room);
                    float peak=0;
                    for(int i=0;i<rate;i++)
                    {
                        motion.Step(swimmer,Vector2.up,held && i==0,1f/rate,jumpHeld:held);
                        peak=Mathf.Max(peak,swimmer.y);
                    }
                    return peak;
                }
                var swim=Peak(false);
                var jump=Peak(true);
                if(swim>=3 || jump<3.8f || jump>5)
                    throw new InvalidOperationException($"Прыжок из воды {rate} Гц, W={swim}, пробел={jump}");
            }
            Debug.Log("Water shore PASS");
        }

        public static void Check(RoomAuthoring source,bool requireSwim)
        {
            var room=source.CreateLayout();
            var prepared=source.GetComponent<FactoryLevelRoot>().Prepared;
            var grid=prepared.Grid.Level;
            var rows=grid.Layers[RoomLayers.Water];
            int cells=rows.Sum(row=>row.Count(c=>c=='~'));
            var water=room.water;
            if(room.radiationAt==null)throw new InvalidOperationException("Нет карты радиации "+room.id);
            if(room.id=="sewer" && (room.radiationAt(Vector2.one,true)!=3 || room.radiationAt(Vector2.one,false)!=0))
                throw new InvalidOperationException("Неверная доза воды канализации");
            if(prepared.Trial?.id=="lift" && room.radiationAt(Vector2.one,true)!=0)
                throw new InvalidOperationException("Неверная доза воды испытания lift");
            if(cells==0 && !requireSwim && water==null)return;
            if(water==null || water.Width!=grid.Width || water.Height!=grid.Height ||
                room.templateOptionAt==null || !ReferenceEquals(water,prepared.Physics.water))
                throw new InvalidOperationException("Потерян слой воды "+room.id);
            var view=RoomWaterView.Install(null,water);
            try
            {
                var mesh=view.GetComponent<MeshFilter>().sharedMesh;
                var vertices=mesh.vertices;
                double area=0;
                for(int i=0;i<vertices.Length;i+=4)
                {
                    Vector3 size=vertices[i+2]-vertices[i];
                    area+=size.x*size.y;
                    Vector3 center=(vertices[i+2]+vertices[i])*.5f;
                    if(!water.Wet(Mathf.FloorToInt(center.x/water.Cell),Mathf.FloorToInt(center.y/water.Cell)))
                        throw new InvalidOperationException("Вода вне исходной разметки "+center);
                }
                if(Math.Abs(area-cells*grid.Cell*grid.Cell)>.002*cells)
                    throw new InvalidOperationException($"Площадь воды {room.id}: {area}, клеток {cells}");
            }
            finally {UnityEngine.Object.DestroyImmediate(view.gameObject);}
            if(!requireSwim)return;
            RoomSurfaces.Prepare(room);
            var hull=Anatomy.Movement("pony");
            for(int y=1;y<grid.Height-3;y++)
            for(int x=1;x<grid.Width-1;x++)
            {
                if(!water.Wet(x,y) || !water.Wet(x,y+1) || !water.Wet(x,y+2))continue;
                var start=new Vector2((x+.5f)*water.Cell,y*water.Cell);
                if(!ActorTerrainMotion.IsClear(room,hull,start) || !ActorTerrainMotion.IsClear(room,hull,start+Vector2.up*.8f))continue;
                float Swim(float input,bool jump,int fps)
                {
                    var actor=new ActorState {id="swimmer",level=room.id,anatomy="pony",health=100,connected=true,player=true,Position=start};
                    var motion=new MovementController(room,MovementSettings.Load());
                    if(!DamageTargetContact.InRoom(actor,room).InWater)throw new InvalidOperationException("Цель не в воде "+room.id);
                    for(int i=0;i<fps/2;i++)motion.Step(actor,new Vector2(0,input),jump && i==0,1f/fps,jumpHeld:jump);
                    if(actor.spendingMovementMana)throw new InvalidOperationException("Плавание расходует ману");
                    return actor.y-start.y;
                }
                float up=Swim(1,false,60),jump=Swim(0,true,30),down=Swim(-1,false,60);
                if(up<.3f || Mathf.Abs(jump-up)>.05f || down>0)
                    throw new InvalidOperationException($"Плавание {room.id} {start}: вверх {up}, прыжок {jump}, вниз {down}");
                Debug.Log($"Water PASS {room.id}, cells={cells}, up={up}, jump={jump}, down={down}");
                return;
            }
            throw new InvalidOperationException("Нет затопленного прохода "+room.id);
        }
    }
}
