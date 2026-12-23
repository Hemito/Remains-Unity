using System;
using System.Reflection;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Editor
{
    public static class CombatMusicChecks
    {
        public static void Run()
        {
            var catalog=GameAssets.Load<MusicCatalogAsset>("Content/area-music");
            var map=new AreaMusicMap(catalog.CreateTracks());
            foreach(var pair in new (string level,string track)[] {
                ("begin","music_begin"),("surf","music_surf"),(ZebraEncounter.Road,"music_surf"),("campBar","hub"),("campStore","hub"),
                ("nio:back:1","music_plant_2"),("raiders","music_raiders"),("stable:exit:1,11","music_stable_1"),
                ("core","music_stable_2"),("garages","music_surf"),("mane:stage:1:exit:0,0","music_mane_1"),
                ("mtn:back:1","music_mane_2"),("canter","music_cat_1"),("minst","music_minst"),
                ("src","hub"),("mbase:back:4,2","music_mbase"),("bunker:stage:1","music_mbase"),
                ("covert","music_covert"),("workshop","music_workshop"),("hql","music_hql"),
                ("post","music_encl_1"),("encl:stage:1","music_encl_1"),("comm","music_encl_1"),
                ("pi","music_pi"),("pi_atk","music_red"),("art","music_red"),("pis","music_encl_2"),
                ("thunder","music_encl_2"),("grave","music_end"),("sewer","music_sewer_1")})
                Require(map.Select(pair.level,null,out _)==pair.track,"Нет музыки земли "+pair.level);
            var room=new RoomFormat.RoomFile {Template="remains:thunder:room_0_0"};
            room.Options["music"]="boss_5";
            Require(map.Select("thunder",room,out _)=="boss_5","У Тандерхеда не звучит boss_5.");
            room.Options["music"]="music_plant_1";
            Require(map.Select("stable:trial:1",room,out _)=="factory","Не выбран исходный трек испытания.");
            room.Options["music"]="";
            Require(map.Select("raiders",room,out var silence)==null && silence==null,"Пустой music не отключил фон.");
            room.Options["music"]="absent";
            Require(map.Select("thunder",room,out var unknown)==null && unknown.Contains(room.Template),"Скрыта неверная ссылка на музыку.");
            var state=new CombatMusicState(catalog.CreateCombatTracks());
            var world=new WorldState();
            var player=new ActorState {id="player",player=true,connected=true,level="factory:0"};
            var enemy=new ActorState {id="enemy",actorType="raider",target=player.id,level=player.level};
            world.actors.Add(player);world.actors.Add(enemy);
            state.SetContext(world.worldId,player.level);
            state.ObservePreparation(world,enemy);
            Require(state.Track==null,"Назначение сетевой цели включило бой.");
            enemy.perception.hasKnownPosition=true;state.ObservePreparation(world,enemy);
            Require(state.Track=="raider-combat","Подтверждённый контакт не включил музыку до атаки.");
            enemy.attackBusy=true;enemy.attackTarget=player.id;
            state.ObservePreparation(world,enemy);
            Require(state.Track=="raider-combat","Подготовка атаки не включила бой.");
            state.Step(100,true);Require(state.Track!=null,"Пауза расходует боевую выдержку.");
            state.Step(6,false);Require(state.Track!=null,"Боевая музыка завершилась раньше выдержки.");
            Require(state.Step(1.01f,false) && state.Track==null,"Не восстановлена фоновая музыка.");
            enemy.level="factory:1";state.ObservePreparation(world,enemy);
            Require(state.Track==null,"Бой другого уровня переключил музыку.");
            enemy.level=player.level;enemy.down=true;state.ObserveAttack(enemy);
            Require(state.Track==null,"Лежащий противник запустил бой.");
            enemy.down=false;state.ObserveAttack(enemy);state.SetContext(world.worldId,"hub");
            Require(state.Track==null,"Бой перешёл за игроком в хаб.");
            state.SetContext(world.worldId,player.level);state.ObserveAttack(enemy);
            state.SetContext("other-world",player.level);Require(state.Track==null,"Бой сохранился между сессиями.");

            var boss=new ActorState {id="boss",actorType="bossdron",level=player.level,health=100};
            world.actors.Add(boss);
            state.SetContext(world.worldId,player.level);
            state.ObserveAttack(boss);
            state.ObserveAttack(enemy);
            Require(state.Track=="boss_3" && !state.Step(10,false),"Обычный бой перебил тему Мега-Дрона.");
            boss.down=true;boss.health=0;
            MachineDestruction.Begin(boss);
            state.CheckBoss(world);
            Require(!state.Step(4,false),"Тема закончилась при разрушении Мега-Дрона.");
            MachineDestruction.Step(boss,5);
            state.CheckBoss(world);
            Require(!state.Step(2.9f,false) && state.Step(.11f,false),"После гибели босса музыка должна звучать ещё 90 тактов.");
            var root=new GameObject("Проверка музыкальных переходов");
            try
            {
                var session=root.AddComponent<CoopSession>();
                typeof(CoopSession).GetProperty("World").SetValue(session,world);
                typeof(CoopSession).GetProperty("LocalActorId").SetValue(session,player.id);
                enemy.attackBusy=false;enemy.perception.hasKnownPosition=false;
                var music=root.AddComponent<AreaMusic>();music.Initialize(session);
                Require(music.CurrentTrack=="factory","Нет фоновой музыки завода.");
                enemy.attackBusy=true;
                var refresh=typeof(AreaMusic).GetMethod("Refresh",BindingFlags.Instance|BindingFlags.NonPublic);
                refresh.Invoke(music,null);
                Require(music.CurrentTrack=="raider-combat","AreaMusic не выбрал боевую запись.");
                int changes=music.Changes;refresh.Invoke(music,null);
                Require(music.Changes==changes,"Повторное событие перезапускает дорожку.");
                player.level="hub";refresh.Invoke(music,null);
                Require(music.CurrentTrack=="hub","После выхода осталась боевая музыка.");
                typeof(CoopSession).GetProperty("LocalActorId").SetValue(session,null);refresh.Invoke(music,null);
                Require(music.CurrentTrack=="menu","Отключение не вернуло музыку меню.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
            Debug.Log("Проверены боевая музыка, разделение уровней, пауза и возврат к фону.");
        }
        private static void Require(bool value,string message) {if(!value) throw new InvalidOperationException(message);}
    }
}
