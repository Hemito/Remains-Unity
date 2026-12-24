using System;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Persistence;
using Remains.Gameplay;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class NamedOpponentChecks
    {
        private static void Check(bool valid,string detail)
        {
            if(!valid)throw new InvalidOperationException("Именные противники. "+detail);
        }

        internal static void CheckJournal()
        {
            WeaponCatalog.Load();
            GameLocalization.Initialize();
            var journal=OpponentJournal.Original;
            var world=new WorldState();
            var receiver=new WorldTickReceiver();
            var ticks=new WorldTickComposer();
            receiver.Reset(StateJson.Copy(world),0);
            Check(ticks.Next(world,_=>false)==null,"Исходный снимок");
            void Defeat(string type,bool ally=false,float hp=0)=>journal.Record(world,
                new ActorState{actorType=type,down=true,health=hp,turretControl=ally?TurretControl.Allied:TurretControl.Normal});
            Defeat("bloat7");Defeat("bloat8");Defeat("bloat9");Defeat("dront");
            Defeat("turret2-1",true);Defeat("zombie1",hp:10);
            journal.Record(world,new ActorState{actorType="zombie1",down=true,health=0,
                creature=new NpcCreatureState{revival=new ZombieRevival()}});
            journal.Record(world,new ActorState{actorType="raider2-mach",player=true,down=true,health=0});
            Check(world.opponentDefeats==null,"Лишнее открытие справочника");
            Defeat("raider2-mach");Defeat("raider2-bat");Defeat("bloat10");Defeat("turret5-10");
            var defeats=world.opponentDefeats;
            Check(defeats?.Count==3 && defeats["raider2"]==2 && defeats["bloat10"]==1 && defeats["turret5"]==1,
                "Счётчик вида зависит от оружия или потомства");
            void Transfer()
            {
                world.revision++;
                var tick=ticks.Next(world,_=>false);
                Check(tick!=null,"Счётчик не попал в сетевой такт");
                var result=WorldTickReceiver.Result.Pending;
                WorldTickSender.Send(WorldTickSender.Encode(tick),tick,1024,
                    message=>result=receiver.Receive(message,out _));
                var copy=receiver.Texts.Composition(WorldTickLists.Template(receiver.Canonical));
                Check(result==WorldTickReceiver.Result.Applied && copy.Json==StateJson.ToJson(world) &&
                    StateJson.ToJson(RecoverySnapshot.FromReceived(copy.Json).CreateLiveWorld())==copy.Json,
                    "Расхождение справочника после смены хоста");
            }
            Transfer();
            var root=new GameObject("Проверка справочника",typeof(RectTransform));
            string previous=GameLocalization.CurrentLanguage;
            var apply=typeof(GameLocalization).GetMethod("Apply",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            int tested=0;
            try
            {
                var session=root.AddComponent<CoopSession>();
                typeof(CoopSession).GetProperty(nameof(CoopSession.World)).SetValue(session,receiver.Canonical);
                var view=InventoryWindowView.Create(root.transform).PersonalContents.Device;
                var panel=new PipInformation(view,session,null);
                string Label(int i)=>view.Rows[i].GetComponentInChildren<UnityEngine.UI.Text>(true).text;
                panel.Open(4);
                Check(!view.Rows[3].gameObject.activeSelf && view.Body.Content.text.Contains("2"),"Скрытый вид или неверный счётчик");
                Defeat("raider2-spear");Defeat("ant3");Transfer();
                panel.Refresh();
                Check(view.Rows[3].gameObject.activeSelf && view.Body.Content.text.Contains("3"),"Новое наблюдение не попало в открытое окно");
                foreach(var language in GameLocalization.Languages)
                {
                    apply.Invoke(null,new object[]{language.code});
                    panel.Refresh();
                    Check(Label(0)==GameLocalization.Original("unit:raider2[0]/n[0]") &&
                        view.Body.Content.text.Contains(GameLocalization.Original("unit:raider2[0]/info[0]")) &&
                        view.Body.Content.text.StartsWith(GameLocalization.Original("pip:frag[0]/n[0]")+" 3"),"Статья "+language.code);
                    view.Rows[2].onClick.Invoke();
                    Check(view.Body.Content.text==GameLocalization.Original("pip:frag[0]/n[0]")+" 1","Турель без статьи "+language.code);
                    foreach(var entry in CreatureCatalog.Load().Creatures)
                    {
                        string key=journal.TitleKey(entry.actorType);
                        if(entry.sourceId=="dront")Check(key==null,"У безымянного дрона появилось имя");
                        else
                        {
                            Check(key!=null && !GameLocalization.Original(key).StartsWith("["),"Нет подписи "+entry.actorType);
                            if(journal.HasEntry(entry.sourceId) && OpponentJournal.DescriptionKey(entry.sourceId) is {} article)
                                Check(!GameLocalization.Original(article).StartsWith("["),"Нет статьи "+article);
                        }
                        tested++;
                    }
                }
                typeof(CoopSession).GetProperty(nameof(CoopSession.World)).SetValue(session,new WorldState());
                panel.Refresh();
                Check(!view.Rows[0].gameObject.activeSelf && !view.Body.gameObject.activeSelf,"Статья осталась в другом мире");
                Check(journal.TitleKey("bloat7")==journal.TitleKey("bloat10"),"Имя потомка короля");
                var raider=new ActorState{id="unnamed",actorType="raider2-mach",health=60,level="factory:0"};
                CheckAnalysis(world,raider,GameLocalization.Original("unit:raider2[0]/n[0]"));
                Debug.Log($"OPPONENT_PASS {tested}, две передачи, восстановление, вкладка ПипБака и анализ цели.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                apply.Invoke(null,new object[]{previous});
            }
        }

        internal static void CheckRoom(WorldState world,FactoryLevelRoot room)
        {
            string level=room.Prepared.Level;
            var observer=new ActorState{level=level,player=true};
            foreach(var point in room.Objects)
            {
                if(point.Source.Params.TryGetValue("hero",out var assigned))
                {
                    var unit=world.Find(point.Id);
                    int rank=int.Parse(assigned);
                    int active=point.Source.Type is "remains:obj:necros" or "remains:obj:ebloat"?0:rank;
                    var scale=unit?.factoryEnemy;
                    Check(scale!=null && scale.rolledChampion==rank && scale.ActiveRank()==active,
                        $"Точка {point.Id}, {point.Source.Type}, ранг {assigned}, получен {scale?.rolledChampion}/{scale?.ActiveRank()}");
                    float health=scale.baseHealth*FactoryEnemyScaling.HealthFactor(scale.enemyLevel)*
                        (active switch {1=>2.5f,2 or 3=>3,4=>2,_=>1});
                    Check(Mathf.Approximately(scale.maxHealth,health),"Здоровье "+point.Id);
                    if(point.Source.Params.TryGetValue("ai",out var mood) && mood=="quiet" &&
                        ActorTypes.Get(unit.actorType).raider is {} brain)
                        Check(!RaiderBrain.CanStroll(brain,room.Prepared.Physics,unit),"Тихий пост начал прогулку "+unit.id);
                    var xp=ProgressionCatalog.Original;
                    int ordinary=xp.DefeatExperience(CreatureCatalog.Load().Require(unit.actorType).sourceId);
                    Check(xp.DefeatExperience(unit)==ordinary*(active==0?1:5),"Опыт за победу "+unit.id);
                    Debug.Log($"RoomRank PASS {point.Id} {unit.actorType} rank={rank} active={active} hp={health}");
                }
                if(!point.Source.Params.TryGetValue("name",out var key) ||
                    point.Source.Type is "remains:obj:instdoor" or "remains:obj:doorboss")continue;
                var actor=world.Find(point.Id);
                if(point.Source.Type==CampaignCast.ZebraType)
                {
                    Check(actor==null && key=="askari" && CampaignCast.Zebra(point).sprite &&
                        CampaignText.Speaker(ZebraEncounter.Dialogue,"ze1","",CampaignText.Read)==CampaignText.Read($"unit:{key}[0]/n[0]"),
                        "Участник встречи "+point.Id);
                    Debug.Log($"NamedOpponent PASS {point.Id} {key} NPC");
                    continue;
                }
                Check(actor!=null,"Не найден "+point.Id+" "+key);
                string expected=CampaignText.Read($"unit:{key}[0]/n[0]");
                Check(NamedOpponent.Name(world,actor)==expected,"Имя "+point.Id);
                bool special=assigned!=null;
                Check(NamedOpponent.Victory(world,observer,actor)==(special?
                    CampaignText.Read("info:killHero[0]/n[0]").Replace("@1",expected):null),"Объявление "+point.Id);
                Debug.Log($"NamedOpponent PASS {point.Id} {key} {expected} hero={special}");
                if(key=="sweet")CheckSweet(world,actor);
            }
        }

        private sealed class LethalHit : IDamageRule
        {
            public float Calculate(string weapon,float speed)=>100000;
        }

        private static void CheckSweet(WorldState source,ActorState original)
        {
            var world=StateJson.Copy(source);
            var actor=world.Find(original.id);
            var other=new ActorState{level=actor.level,id="other",actorType=actor.actorType};
            Check(actor.factoryEnemy?.trialHero==true && actor.character==original.character &&
                NamedOpponent.Name(world,other)==null && NamedOpponent.Name(world,actor)==CampaignText.Read("unit:sweet[0]/n[0]"),
                "Чужое имя или потеря ранга после загрузки "+actor.id);
            CheckAnalysis(world,actor);
            var receipts=new ActorDeathReceipts();
            receipts.Bind(world);
            var damage=new DamageReceiver(new LethalHit());
            DamageResult result=default;
            damage.Applied+=r=>result=r;
            Check(damage.Apply(actor,new AttackEvent{id="sweet-test",attacker="viewer",weapon="pistol",level=actor.level},true),"Удар");
            result.world=world.worldId;
            Check(actor.down && receipts.TryObserve(world,result) && !receipts.TryObserve(world,result),"Смерть или повтор");
            var viewer=new ActorState{level=actor.level,player=true};
            string notice=NamedOpponent.Victory(world,viewer,actor);
            Check(notice!=null && notice.Contains(NamedOpponent.Name(world,actor)) && !notice.Contains("@1"),"Имя в сообщении");
            viewer.level="hub";
            Check(NamedOpponent.Victory(world,viewer,actor)==null,"Видимость через карту");
            var late=new ActorDeathReceipts();
            Check(!late.TryObserve(StateJson.Copy(world),result),"Повтор после входа");
            CheckBodyLabel(world,actor);
            Debug.Log("NamedOpponent death PASS "+notice);
        }

        private static void CheckAnalysis(WorldState world,ActorState target,string expected=null)
        {
            var root=new GameObject("Проверка имени цели",typeof(RectTransform));
            try
            {
                var hud=new CombatHud(root.transform,_=>{});
                var viewer=new ActorState{id="viewer",player=true,health=100,mana=100,level=target.level,weapon=null,weaponInventoryVersion=1};
                var queue=new SatsQueue();
                typeof(SatsQueue).GetProperty("Inspected").SetValue(queue,target);
                string seen=null;
                hud.Observed+=(actor,title,details)=>seen=title;
                hud.Refresh(viewer,true,plan:queue,world:world);
                string name=expected??NamedOpponent.Name(world,target);
                Check(seen==name && root.GetComponentInChildren<CombatHudView>().ManaText.text.Contains(name),
                    "Разные имена на экране анализа и в журнале "+target.id);
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }

        private static void CheckBodyLabel(WorldState world,ActorState actor)
        {
            var root=new GameObject("Подпись добычи",typeof(RectTransform));
            try
            {
                using var hint=new InteractionHint(root.transform,new HudElements(LocalizationFonts.ForLanguage(GameLocalization.CurrentLanguage)));
                var source=InventorySource.FromBody(actor);
                Check(source!=null,"Нет доступа к телу "+actor.id);
                hint.RefreshSource(source,true,null,world:world);
                var text=root.GetComponentInChildren<UnityEngine.UI.Text>(true);
                string name=NamedOpponent.Name(world,actor);
                Check(text.text.Contains(name),"Нет имени у тела "+actor.id);
                hint.RefreshSource(source,true,null,world:world);
                Check(hint.TextRevisionCount==1,"Повторная перерисовка имени "+actor.id);
                var unnamed=StateJson.Copy(actor);
                unnamed.id="unnamed";
                hint.RefreshSource(InventorySource.FromBody(unnamed),true,null,world:world);
                Check(!text.text.Contains(name) && hint.TextRevisionCount==2,"Имя перешло на соседнее тело");
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
