using System;
using System.IO;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Persistence;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class WallPaintChecks
    {
        private static void Require(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException("Проверка красок. "+reason);
        }

        public static void Run()
        {
            ActorTypes.Load();Anatomy.Load();
            var actions=new StandardItemActions();
            int paints=0;
            foreach(var entry in ExportedContentCatalog.Load().items)
            {
                if(entry.ItemType!="paint")continue;
                paints++;
                var color=PaintPalette.Find(entry.key);
                Require(color?.Id==entry.key && PaintPalette.Find(entry.sourceId)==color &&
                    actions.Action(SharedInventory.Create(entry.key,1))==StandardItemActions.Paint,
                    "Неверное действие или цвет "+entry.key);
            }
            Require(paints==20 && PaintPalette.Find("p_black").Rgb==0 && PaintPalette.Find("item:p_red").Rgb==0xbb0000,
                "Проверьте палитру исходного каталога, цветов "+paints);
            Require(RoomTerrainView.DecorBackOrder+PaintPage.MaxPages<RoomTerrainView.RearOrder &&
                GameAssets.Load<Shader>(RoomDecorView.SpriteShaderResource)!=null,"Рисунки выходят за слой фона или не установлен шейдер декора.");

            var world=new WorldState {worldId=Guid.NewGuid().ToString("N")};
            string legacy=StateJson.ToJson(world).Replace(",\"paintPages\":[]","");
            Require(!legacy.Contains("\"paintPages\"") && RecoverySnapshot.FromReceived(legacy).CreateLiveWorld().paintPages.Count==0,
                "Старый снимок должен открыться без рисунков.");
            var actor=new ActorState {id="tester",player=true,connected=true,health=100,level="hub",x=2,y=0};
            var request=new InteractionAttempt(world,actor,1,0);
            actor.lifecycleSequence++;
            Require(!request.Current(world,actor),"Принят запрос от старого состояния персонажа.");
            var item=InventoryStacks.Add(actor,SharedInventory.Create("item:p_red",1));
            var room=new RoomLayout {id="hub",left=0,right=25,bottom=0,top=6,
                platforms=new[]{new RoomSurface {x=5,y=0,width=1,height=6}},ladders=Array.Empty<RoomLadder>()};
            RoomSurfaces.Prepare(room);
            bool Draw(params int[] xy)=>PaintPage.TryDraw(world,actor,room,item.id,true,xy);
            Require(!Draw(5000,100) && !Draw(650,120) && !Draw(320) && !Draw(-10,120) &&
                !PaintPage.TryDraw(world,actor,room,"missing",false,new[]{300,120}),"Принят некорректный мазок.");
            actor.inventoryReservations[item.id]=1;
            Require(!Draw(300,120) && world.paintPages.Count==0,"Зарезервированной краской можно рисовать.");
            actor.inventoryReservations.Clear();

            WorldChanges.Track(world);
            var composer=new WorldTickComposer();
            var replica=StateJson.Copy(world);
            var texts=new WorldTickTexts(replica);
            Require(composer.Next(world,p=>WorldChanges.IsMarked(world,p))==null,"Пустой мир выдал тик.");
            void Replicate()
            {
                var tick=composer.Next(world,p=>WorldChanges.IsMarked(world,p));
                Require(tick!=null && tick.lists.Count==1 && tick.lists[0].name=="paintPages" &&
                    tick.lists[0].keys.Length==1,"Тик должен нести одну страницу.");
                var wire=StateJson.FromJson<WorldTick>(StateJson.ToJson(tick));
                WorldTickApplier.Apply(replica,WorldTickApplier.Parse(replica,wire,texts),null);
                texts.Apply(wire);
                WorldChanges.Clear(world);
                string expected=StateJson.ToJson(world);
                Require(StateJson.ToJson(replica)==expected && texts.Composition(WorldTickLists.Template(replica)).Json==expected,
                    "Тик рисунков не воспроизвёл мир хоста.");
            }
            int[] path={300,120,350,125};
            Require(Draw(path) && item.count==1,"Кисть не сработала или истратила краску.");
            path[0]=0;
            Replicate();
            for(int i=1;i<PaintPage.Capacity;i++)Require(Draw(350,125),"Страница закрылась досрочно.");
            Replicate();
            actor.level="factory:0";
            Require(Draw(310,130),"Не создана следующая страница.");
            Replicate();
            var snapshot=RecoverySnapshot.FromReceived(SnapshotPartCache.Compose(world).Json).CreateLiveWorld();
            var first=snapshot.paintPages[0].strokes[0];
            Require(first.level=="hub" && first.rgb==0xbb0000 && first.wide && first.xy[0]==300 &&
                snapshot.paintPages[1].strokes[0].level==actor.level,"Снимок потерял цвет, положение или привязку рисунка.");
            first.xy=new[]{100};
            try {PaintPage.ValidateWorld(snapshot);}
            catch(InvalidDataException){return;}
            throw new InvalidOperationException("Журнал рисунков принял повреждённую точку.");
        }
    }
}
