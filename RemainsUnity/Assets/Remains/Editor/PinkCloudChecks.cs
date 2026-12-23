using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PinkCloudChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Розовое Облако. "+detail);
        }

        public static void Run(WorldState world,string level)
        {
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            var field=root.Prepared.Physics.pinkClouds;
            var point=root.Objects.FirstOrDefault(x=>x.Source.Type==PinkCloudField.Type);
            Check(field!=null && point!=null,"Нет источника "+level);
            Check(root.Authoring.CreateLayout(false).pinkClouds==field,"Не передано в игровую геометрию "+level);
            Check(PinkCloudField.Strength(0)==25 && PinkCloudField.Strength(3)==25 &&
                PinkCloudField.Strength(3.5f)==12.5f && PinkCloudField.Strength(4)==0,"Спад на последнем метре");
            var visitor=new ActorState {id="visitor",actorType="pony",player=true,connected=true,level=level,health=100};
            visitor.Position=point.Position;
            var centre=visitor.Position+Vector2.up*(Anatomy.Movement(visitor).height*.75f);
            float strength=field.Dose(point.Room,centre);
            Check(strength>=25 && field.RoomAt(visitor.Position)==point.Room,"Якорь "+point.Id);
            var exposure=new PinkCloudExposure();
            Check(exposure.Advance(field,visitor,3,false)==0,"Льготные 90 кадров");
            Check(Mathf.Abs(exposure.Advance(field,visitor,.1f,false)-strength*.1f)<.001f,"Граница первого тика");
            float total=0;
            for(int i=0;i<31;i++)total+=exposure.Advance(field,visitor,1f/30,false);
            Check(Mathf.Abs(total-strength*31/30)<.001f,"Доза за 31 кадр "+total);
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            Check(receiver.ApplyContact(visitor,"cloud",DamageTypes.Pink,total) && visitor.health<100 && visitor.radiation==0,
                "Урон попал в радиацию или потерян");
            Check(exposure.Advance(field,visitor,8,true)==0,"Защита при возвращении к жизни");
            if(level=="canter")
            {
                Check(field.Generated.Count>0 && field.Generated.All(g=>g.room.Cell.X!=0 || g.room.Cell.Y!=0) &&
                    field.Generated.GroupBy(g=>g.room).All(g=>g.Count()<=(g.Key.Cell.Y==0?1:2)),"Границы дополнительных облаков");
                var repeat=PinkCloudField.Prepare(root.Prepared,root.Objects.ToList());
                Check(repeat.Generated.SequenceEqual(field.Generated),"Смена координат после восстановления");
                if(root.Rooms.childCount==0)root.InstantiateRooms();
                var pictures=root.Rooms.GetComponentsInChildren<RoomSpriteAuthoring>(true)
                    .Where(x=>x.Definition==PinkCloudField.Type).ToArray();
                Check(pictures.Length==field.Generated.Count+field.Authored && pictures.All(x=>x.GetComponent<SpriteRenderer>().enabled),
                    "Количество изображений "+pictures.Length);
                foreach(var cloud in field.Generated)
                {
                    var anchor=root.Offset(cloud.room)+cloud.local;
                    Check(pictures.Any(x=>Vector2.Distance(x.transform.position,anchor)<.001f) &&
                        field.Dose(cloud.room,anchor)>=25,"Расхождение изображения и урона "+anchor);
                }
            }
            else Check(field.Generated.Count==0,"Процедурные облака в Министерстве");
            Debug.Log($"Розовое Облако PASS — {level}, в шаблонах {field.Authored}, при генерации {field.Generated.Count}, доза {total}.");
        }
    }
}
