using System;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;
using Remains.Content;

namespace Remains.Editor
{
    public static class DoorVisualChecks
    {
        public static void Run()
        {
            var root=new GameObject("Проверка представления двери");
            try
            {
                bool ready=true;
                var visuals=root.AddComponent<DoorVisuals>();visuals.SetOrders(new WorldVisualOrderTable(),()=>ready);
                var world=new WorldState();
                var door=new DoorState {id="visual-door",definition="door1",level="hub",x=2,y=1,width=.8f,height=1.6f,surfaceTexture="door:wood"};
                world.doors.Add(door);visuals.Reconcile(world,"hub");var view=visuals.Find(door.id);
                Require(view!=null && view.Artwork.sprite==view.Definition.Closed && visuals.SoundChanges==0,"Начальная загрузка не молчит или не рисует дверь.");
                foreach(string id in new[]{"door1","door2","door3"})
                {
                    var prefab=GameAssets.Load<DoorView>("Presentation/Doors/"+id);
                    Require(prefab!=null && prefab.Artwork.sortingOrder==ActorVisualLayers.RestingObjectOrder,
                        "Обычная дверь перекрывает персонажа: "+id);
                }
                var definition=view.Definition;var position=view.transform.position;door.open=true;door.revision++;
                visuals.Reconcile(world,"hub");visuals.Reconcile(world.Copy(),"hub");
                Require(view.Artwork.sprite==view.Definition.Opened && view.transform.position==position && visuals.SoundChanges==1,"Открытие смещает дверь или повторяет звук.");
                door.open=false;door.revision++;visuals.Reconcile(world,"hub");
                Require(view.Artwork.sprite==view.Definition.Closed && visuals.SoundChanges==2,"Закрытие не отражено.");
                visuals.Reconcile(world,"factory:0");Require(visuals.Count==0,"Дверь осталась в чужой локации.");
                visuals.Reconcile(world,"hub");Require(visuals.SoundChanges==2,"Возвращение повторило звук.");
                world.worldId="new-world";door.open=true;visuals.Reconcile(world,"hub");
                Require(visuals.SoundChanges==2 && visuals.Find(door.id).Artwork.sprite==definition.Opened,"Загрузка другого мира повторила звук.");
                CheckBranchSwitch(visuals,world,door,value=>ready=value);
                world.doors.Clear();visuals.Reconcile(world,"hub");Require(visuals.Count==0,"Удалённая дверь видима.");
                CheckPrediction(visuals);
                Debug.Log("Представление дверей: PASS — открытие/закрытие, повтор снимка, смена уровня/мира/ветки, ожидание света, удаление и тихая загрузка.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }
        private static void CheckPrediction(DoorVisuals visuals)
        {
            var world=new WorldState {worldId="door-prediction"};
            var door=new DoorState {id="cover",level=EnclaveBattle.Arena,definition="door3",width=.8f,height=2.4f,
                surfaceTexture="floor",revision=4,integrity=new DoorIntegrity {maxHealth=5000,health=5000}};
            world.doors.Add(door);
            void Show()=>visuals.Reconcile(world,door.level);
            Show();
            var view=visuals.Find(door.id);
            door.predictedFromRevision=4;
            door.revision=5;
            door.integrity.health-=12;
            Show();
            var copy=world.Copy();
            Require(copy.doors[0].predictedFromRevision==null,"Локальный прогноз попал в снимок.");
            world=copy;door=world.doors[0];
            door.open=true;
            Show();
            int sounds=visuals.SoundChanges;
            Show();
            Require(view.Artwork.sprite==view.Definition.Opened && visuals.SoundChanges==sounds,
                "Укрытие не приняло открытие хоста поверх локального попадания.");
            door.open=false;
            bool rejected=false;
            try{Show();}catch(InvalidOperationException error) when(error.Message.Contains("5/5")){rejected=true;}
            Require(rejected,"Два разных подтверждённых состояния одной версии не обнаружены.");
            door.revision=6;
            Show();
            var confirmed=world.Copy();
            door.predictedFromRevision=6;
            door.revision=8;
            door.integrity.health=0;
            Show();
            world=confirmed;door=world.doors[0];
            Show();
            Require(view.Artwork.sprite==view.Definition.Closed,"Не отменено предсказанное разрушение укрытия.");
            Debug.Log("Прогноз двери PASS, открытие одновременно с попаданием, откат разрушения и контроль версии хоста.");
        }

        private static void CheckBranchSwitch(DoorVisuals visuals,WorldState world,DoorState door,Action<bool> setReady)
        {
            var previous=visuals.Find(door.id);
            var older=world.Copy();
            older.branchId="older";
            var restored=older.doors[0];
            restored.open=false;restored.revision=0;
            visuals.Reconcile(older,"hub");
            var view=visuals.Find(door.id);
            Require(view.Artwork.enabled && view.Artwork.sprite==view.Definition.Closed && visuals.SoundChanges==2,
                "Старая ветка с меньшей ревизией оставила открытое изображение двери.");
            Require(previous==null || !previous.gameObject.activeSelf,"Видны обе ветки двери.");
            visuals.Reconcile(older.Copy(),"hub");
            Require(visuals.Find(door.id)==view,"Снимок той же ветки пересоздал дверь.");

            var other=older.Copy();
            other.branchId="parallel";other.doors[0].open=true;
            visuals.Reconcile(other,"hub");
            var parallel=visuals.Find(door.id);
            Require(parallel.Artwork.sprite==parallel.Definition.Opened && visuals.SoundChanges==2,
                "Две ветки с одинаковой ревизией смешали изображения или звуки.");

            setReady(false);
            other.doors[0].open=false;other.doors[0].revision++;
            visuals.Reconcile(other,"hub");
            Require(parallel.Artwork.sprite==parallel.Definition.Opened && visuals.SoundChanges==3,
                "До готовности света должна оставаться прежняя дверь.");
            visuals.Reconcile(world,"hub");
            var current=visuals.Find(door.id);
            visuals.PublishPreparedArtwork();
            Require(!current.Artwork.enabled && (parallel==null || !parallel.gameObject.activeSelf),
                "Во время загрузки видна дверь другой ветки.");
            setReady(true);visuals.PublishPreparedArtwork();
            Require(current.Artwork.enabled && current.Artwork.sprite==current.Definition.Opened && visuals.SoundChanges==3,
                "Отложенное закрытие перешло в другую ветку.");
        }

        private static void Require(bool condition,string reason) {if(!condition) throw new InvalidOperationException(reason);}
    }
}
