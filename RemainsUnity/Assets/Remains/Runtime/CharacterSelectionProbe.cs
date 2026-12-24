using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Mirror;
using Newtonsoft.Json.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Persistence;
using Remains.Networking;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Runtime
{
    // Isolated native menu regression. All decisions use Unity's virtual pointer;
    // the saved profiles/world are declared initial fixtures, never a live actor override.
    public sealed partial class CharacterSelectionProbe : MonoBehaviour
    {
        private const string First="pony-one",Second="pony-two";
        private PrototypeRuntime runtime;
        private MainMenuView menu;
        private BackgroundSaveOperation preparation;
        private CharacterLibrary library;
        private ActorState expected;
        private RecoverySnapshot selectedWorld,alternateWorld,branchAlternative;
        private readonly List<FileProof> firstFiles=new();
        private readonly Evidence evidence=new();
        private string firstDirectory,secondDirectory,secondSource;
        private float deadline;
        private bool finished,queueArmed;
        private IDisposable queueLease;
        private bool compareCopies,worldContent,cooperative;

        public void Initialize(PrototypeRuntime value)
        {
            runtime=value;deadline=Time.unscaledTime+110;
            try
            {
                compareCopies=value.Options.Smoke=="characters-copies";
                worldContent=value.Options.Smoke=="characters-world-content";
                cooperative=value.Options.Smoke=="characters-coop";
                bool guest=value.Options.Smoke=="characters-campaign-guest";
                string initial=guest && GroupHandoff && value.Options.Character=="pony-follower"
                    ?"pony-follower":guest?"pony-guest":First;
                Require((value.Options.Smoke is "characters-campaign" or "characters-campaign-host" or "characters-campaign-guest" or "characters-selection" or "characters-zoom" || compareCopies || worldContent || cooperative) && value.Options.Role=="menu" && value.Options.Character==initial,
                    "Пробе нужны --smoke characters-selection/characters-zoom/characters-copies/characters-world-content --role menu --character pony-one.");
                Require(!string.IsNullOrEmpty(value.Options.SaveDirectory) && !string.IsNullOrEmpty(value.Options.Report),
                    "Нужны отдельные --save-dir библиотеки и --report.");
                string root=Path.GetFullPath(value.Options.SaveDirectory);
                evidence.libraryRoot=root;
                library=new CharacterLibrary(Path.Combine(root,"Profiles"));
                firstDirectory=library.ProfilePath(initial);secondDirectory=library.ProfilePath(Second);
                Require(!HasProfileFiles(firstDirectory) && !HasProfileFiles(secondDirectory) &&
                    !File.Exists(Path.Combine(root,"WorldLibrary","world.json")),
                    "Каталог уже содержит проверяемые профили/мир. Проба не удаляет и не заменяет исходные файлы.");
                Require(Path.GetFullPath(value.Session.Saves.CharacterDirectoryPath)==Path.GetFullPath(firstDirectory) &&
                    SavePath.Absolute(value.Session.Saves.WorldDirectoryPath)==SavePath.Absolute(Path.Combine(root,"WorldLibrary")),
                    "Runtime не использует отдельную библиотеку Profiles/WorldLibrary.");
                Require(!NetworkServer.active && !NetworkClient.active,"Проба должна начинаться в меню без сессии.");
                var first=Profile(initial,0xA3A3A3,0x854609,File.Exists(value.Options.Report+".opening"));
                if(value.Options.Smoke=="characters-campaign" && (CheckChief || CheckButch || CheckSearch || CheckUltra || CheckDrone || CheckAlicorn || CheckMchavi))GiveChiefLoadout(first);
                expected=Profile(Second,0x2382BA,0xF4EFE0);
                // Valid saved metadata with an explicitly older pack version: normal consent is required.
                expected.weaponContent.packs[0].version="character-selection-fixture-old";
                expected.weaponContent.fingerprint=new string('A',64);
                Require(!PonyAppearance.Snapshot(first).Equals(PonyAppearance.Snapshot(expected)),"Внешности fixture совпали.");
                // Runtime pre-creates the selected profile directory. The explicit fixed-directory
                // creation contract accepts an empty directory while retaining no-overwrite publication.
                string replay=Environment.GetEnvironmentVariable("REMAINS_TEST_EPILOGUE_SAVE");
                if(value.Options.Smoke=="characters-campaign" && !string.IsNullOrEmpty(replay))
                {
                    var finished=new RecoverySnapshot(File.ReadAllText(Path.Combine(replay,"WorldLibrary","world.json")));
                    Require(finished.WorldId==Environment.GetEnvironmentVariable("REMAINS_TEST_EPILOGUE_WORLD"),
                        "Выбран другой тестовый мир для продолжения эпилога.");
                    Require(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("REMAINS_TEST_EPILOGUE_BOX")),
                        "Не указан ящик для проверки загрузки Мэйнхэттена.");
                    evidence.worldId=finished.WorldId;
                    File.Copy(Path.Combine(replay,"Profiles",initial,"character.json"),Path.Combine(firstDirectory,"character.json"));
                    value.Session.Saves.SelectContinuation(finished);
                }
                else new CharacterLibrary(Path.Combine(root,"Profiles"),firstDirectory).Create(first);
                if(value.Options.Smoke is "characters-campaign" or "characters-campaign-host" or "characters-campaign-guest")
                {
                    deadline=Time.unscaledTime+200;
                    value.Session.UseLobby=true;
                    menu=value.Hud.GetComponentInChildren<MainMenuView>(true);
                    Require(menu!=null && menu.Character.text==initial,"Кампания требует главного меню с профилем "+initial);
                    return;
                }
                new CharacterLibrary(Path.Combine(root,"Profiles"),secondDirectory).Create(expected);
                var initialTime=CharacterTimeRecord.Read(secondDirectory);
                evidence.playTimeBefore=initialTime.seconds;evidence.playTimeTrackedFrom=initialTime.trackedFrom;
                var world=NewGameWorld.Create();
                WorldHistory.BeginContinuation(world);
                if(compareCopies) world.branchId="11111111000000000000000000000000";
                world.extensions=new Dictionary<string,JToken> {{"menuFlowCopy","selected-complete-copy"}};
                var previous=first.Copy();CharacterPlacement.SpawnInHub(previous);
                previous.connected=false;previous.owner=null;world.actors.Add(previous);
                if(worldContent)
                {
                    world.weaponContent=WeaponCatalog.ManifestCopy();
                    world.weaponContent.packs[0].version="world-selection-fixture-old";
                    world.weaponContent.fingerprint=new string('B',64);
                    selectedWorld=new RecoverySnapshot(StateJson.ToJson(world));value.Session.Saves.SaveRecovery(selectedWorld);
                }
                else selectedWorld=value.Session.Saves.SaveWorld(world);
                var decoy=selectedWorld.CreateLiveWorld();WorldHistory.BeginContinuation(decoy);
                if(compareCopies)
                {
                    // Explicit initial fixture: two siblings have the same holder/revision
                    // and an eight-character prefix, with no inheritance from each other.
                    decoy.branchId="11111111100000000000000000000000";
                    decoy.ancestors=selectedWorld.CreateLiveWorld().ancestors;
                }
                decoy.extensions["menuFlowCopy"]="different-branch-same-world";
                branchAlternative=value.Session.Saves.SaveWorld(decoy);
                alternateWorld=value.Session.Saves.SaveWorld(NewGameWorld.Create());
                value.Session.Saves.SelectContinuation(selectedWorld);
                evidence.worldId=selectedWorld.WorldId;evidence.selectedSnapshot=selectedWorld.Id;
                secondSource=File.ReadAllText(Path.Combine(secondDirectory,"character.json"));
                foreach(string path in Directory.GetFiles(firstDirectory,"*",SearchOption.AllDirectories))
                    firstFiles.Add(new FileProof {relativePath=path.Substring(firstDirectory.Length+1),sha256=Hash(path)});
                firstFiles.Sort((a,b)=>string.CompareOrdinal(a.relativePath,b.relativePath));
                evidence.firstSource=firstFiles.ToArray();
                value.Session.UseLobby=true;
                value.Hud.HostRequested+=HostRequested;
                value.Session.SessionStopped+=SessionStopped;
                menu=value.Hud.GetComponentInChildren<MainMenuView>(true);
                Require(menu!=null,"Не найден настоящий MainMenuView.");
                Require(value.Session.CharacterId==First && menu.Character.text==First,"До карточки выбран не исходный pony-one.");
                preparation=menu.GetComponent<BackgroundSaveOperation>();
                Require(preparation!=null,"Меню не содержит штатную очередь подготовки BackgroundSaveOperation.");
                Debug.Log($"Проверка выбора: INITIAL saved fixture world={selectedWorld.WorldId}, actors={First}; profiles={First}/{Second}, библиотека={root}. UI выбирает второй; initial metadata второго требует согласия. Очередь задерживается только SaveAccess lease отдельной библиотеки.");
            }
            catch(Exception error) {Finish(false,error.ToString());}
        }

        private static bool HasProfileFiles(string directory)=>Directory.Exists(directory) &&
            Directory.GetFiles(directory,"*",SearchOption.AllDirectories).Length>0;

        private static ActorState Profile(string name,int fur,int hair,bool empty=false)
        {
            var actor=new ActorState {id="player:"+name,character=name,player=true,level="hub",controlStateVersion=1,
                appearance=new CharacterAppearance {version=1,fur=fur,hair=hair}};
            if(empty)PlayerStarterInventory.InitializeEmpty(actor);
            else PlayerStarterInventory.Give(actor);
            actor.weaponContent=WeaponCatalog.ManifestCopy();return actor;
        }
        private void HostRequested()=>evidence.hostCallbacks++;
        private void SessionStopped()
        {
            evidence.stopCallbacks++;
            if(NetworkClient.active || NetworkServer.active || runtime.Session.LocalActor!=null || runtime.Session.World!=null)
                evidence.stoppedTooEarly=true;
        }
        private IEnumerator Start()=>Drive(Run());
        private IEnumerator Run()
        {
            if(finished) yield break;
            if(Application.isBatchMode && runtime.Options.Smoke is ("characters-campaign-host" or "characters-campaign-guest") &&
                File.Exists(runtime.Options.Report+".tunnels"))
            {
                yield return TunnelPair(runtime.Options.Smoke=="characters-campaign-guest");
                yield break;
            }
            if(runtime.Options.Smoke=="characters-campaign-guest"){yield return CampaignGuest();yield break;}
            if(runtime.Options.Smoke is "characters-campaign" or "characters-campaign-host"){yield return Campaign();yield break;}
            evidence.stage="characters";
            yield return UiPointerProbe.Click(runtime.Hud.CharactersButtonRect);
            yield return Until(()=>runtime.Hud.Characters?.Ready==true);
            var view=runtime.Hud.Characters.View;
            int card=-1,firstCard=-1;
            for(int i=0;i<view.Names.Length;i++)
                if(view.Names[i].gameObject.activeInHierarchy)
                {if(view.Names[i].text==Second) card=i;if(view.Names[i].text==First) firstCard=i;}
            Require(card>=0 && firstCard>=0 && card!=firstCard,"Обе существующие карточки не представлены раздельно.");
            Capture("cards");
            yield return UiPointerProbe.Click(Rect(view.Cards[card]));
            yield return Until(()=>runtime.Hud.Characters==null && runtime.Hud.WorldDescriptionReady);
            CheckSelected("после карточки");CheckFirst();
            Require(runtime.Session.Saves.SelectedSnapshot()?.Id==selectedWorld.Id,"Выбор второго профиля сменил выбранную копию мира.");
            Require(File.ReadAllText(Path.Combine(secondDirectory,"character.json"))==secondSource,"Карточка изменила второй профиль.");
            evidence.cardSelected=true;
            yield return CaptureMenu("selected");

            evidence.stage="queued-host";
            queueLease=SaveAccess.Enter(runtime.Session.Saves.WorldDirectoryPath);
            queueArmed=true;
            yield return UiPointerProbe.Click(compareCopies?Rect(menu.CompareCopies):runtime.Hud.HostButtonRect);
            for(int i=0;i<8;i++)
            {
                CheckQueued();evidence.queuedFrames++;yield return null;
            }
            Require(evidence.busyObservedFrames>0,"Не наблюдалась действительная фоновая подготовка.");
            CheckFirst();Capture("queued");ReleaseQueue();

            evidence.stage="character-consent";
            yield return Until(()=>runtime.Hud.CharacterContent.ConfirmRect!=null);
            CheckSelected("перед согласием");CheckFirst();
            Require(evidence.hostCallbacks==1 && runtime.Session.LocalActor==null && runtime.Session.ServerWorld==null,
                "Host callback не единственный или мир запущен до решений.");
            Require(File.ReadAllText(Path.Combine(secondDirectory,"character.json"))==secondSource,
                "Подготовка изменила профиль до согласия с контентом.");
            Require(runtime.Session.CharacterContent.Differences.Count>0,"Сравнение контента не показало различие fixture.");
            Capture("content");yield return UiPointerProbe.Click(runtime.Hud.CharacterContent.ConfirmRect);
            evidence.characterConsent=true;

            if(compareCopies)
            {
                evidence.stage="lobby-selection";
                yield return Until(()=>runtime.Session.Lobby.ClientPlayers==1 && runtime.Session.Lobby.Copies.Count>0 &&
                    runtime.Hud.NetworkLobby.StartButtonRect!=null);
                Require(runtime.Session.LocalActor==null && runtime.Session.ServerWorld==null,"Мир начался до выбора в лобби.");
                string choice=null;
                foreach(var copy in runtime.Session.Lobby.Copies)
                    if(copy.summary.worldId==selectedWorld.WorldId && copy.summary.snapshot==selectedWorld.Id)
                    {Require(choice==null,"Лобби содержит повтор выбранной копии.");choice=copy.key;Require(copy.holder==Second,"Копия опубликована именем первого профиля.");}
                Require(choice!=null,"Лобби не содержит независимо записанную копию исходного мира.");
                yield return UiPointerProbe.Click(runtime.Hud.NetworkLobby.ChoiceRect(choice));
                yield return Until(()=>runtime.Session.Lobby.ClientSelected==choice && !runtime.Session.Lobby.ClientBusy);
                CheckCopyLabels();
                evidence.lobbySelected=true;Capture("lobby");
                yield return UiPointerProbe.Click(runtime.Hud.NetworkLobby.StartButtonRect);
            }
            else
            {
                evidence.stage="continue-selected";
                while(runtime.Session.LocalActor==null && runtime.Hud.NetworkLobby.ContentConfirmRect==null)
                {
                    Require(runtime.Hud.NetworkLobby.StartButtonRect==null,"Обычное продолжение показывает повторный выбор мира.");
                    yield return null;
                }
                evidence.directContinued=true;
                Require(runtime.Session.Lobby.Startup.Mode==SessionStartupMode.ContinueSelected &&
                    runtime.Session.Lobby.Startup.Selected.Id==selectedWorld.Id,"Продолжение не зафиксировало выбранный полный снимок.");
            }
            yield return Until(()=>runtime.Session.LocalActor!=null || runtime.Hud.NetworkLobby.ContentConfirmRect!=null);
            if(worldContent)
            {
                Require(runtime.Session.LocalActor==null && runtime.Hud.NetworkLobby.ContentConfirmRect!=null &&
                    runtime.Hud.NetworkLobby.StartButtonRect==null && !runtime.Hud.NetworkLobby.CopyPickerVisible,
                    "Сравнение контента мира пропущено или превратилось в повторный выбор.");
                Require(runtime.Session.Saves.SelectedSnapshot()?.Id==selectedWorld.Id,"Сравнение изменило исходник до решения.");
                Capture("world-content");yield return UiPointerProbe.Click(runtime.Hud.NetworkLobby.ContentConfirmRect);
                yield return Until(()=>runtime.Session.LocalActor!=null);evidence.worldConsent=true;
            }
            else Require(runtime.Hud.NetworkLobby.ContentConfirmRect==null,"Текущий fixture-мир неожиданно требует согласия с контентом.");
            string sourceArchive=Path.Combine(runtime.Session.Saves.WorldDirectoryPath,"Worlds",selectedWorld.WorldId,"Snapshots",selectedWorld.Id+".json");
            Require(File.ReadAllText(sourceArchive)==selectedWorld.Json,"Запуск изменил исходную полную копию мира.");
            evidence.worldSourceUnchanged=true;
            CheckLive();
            if(cooperative) File.WriteAllText(runtime.Options.Report+".world-ready",runtime.Session.World.worldId);
            if(cooperative)
            {
                evidence.stage="late-guest";
                yield return Until(()=>runtime.Session.World.actors.Exists(actor=>actor.player && actor.connected && actor.character=="pony-guest"));
                CheckLive();evidence.remoteJoinedSelected=true;
            }
            yield return new WaitForSecondsRealtime(3);
            CheckLive();CheckFirst();CheckRender();Capture("live");
            evidence.liveVerified=true;
            if(runtime.Options.Smoke=="characters-zoom")
            {
                var camera=runtime.WorldCamera;
                float initial=camera.orthographicSize;
                foreach(int value in new[]{60,50,75})
                {
                    runtime.Zoom.Save(value);
                    yield return new WaitForSecondsRealtime(.6f);
                    Require(Mathf.Approximately(camera.orthographicSize,initial*75/value),"Сброшен масштаб "+value);
                    Capture("zoom-"+value);
                }
            }

            evidence.stage="graceful-leave";
            runtime.Hud.ToggleMenu();yield return null;
            var pause=runtime.Hud.GetComponentInChildren<PauseMenuView>(true);
            Require(pause!=null && pause.Leave.gameObject.activeInHierarchy,"Нет доступной настоящей кнопки выхода из сессии.");
            Canvas.ForceUpdateCanvases();
            Require(pause.Controls!=null && pause.Controls.gameObject.activeInHierarchy &&
                pause.Controls.preferredHeight<=pause.Controls.rectTransform.rect.height+.1f,
                "Настоящее меню не показывает справку или обрезает её.");
            evidence.controlsVisible=true;evidence.controlsHeight=pause.Controls.preferredHeight;
            Capture("pause-menu");
            yield return UiPointerProbe.Click(Rect(pause.Leave));
            yield return Until(()=>!NetworkClient.active && !NetworkServer.active && runtime.Session.LocalActor==null &&
                evidence.stopCallbacks>0 && runtime.Hud.WorldDescriptionReady);
            CheckFirst();
            var saved=StateJson.FromJson<ActorState>(File.ReadAllText(Path.Combine(secondDirectory,"character.json")));
            Require(saved?.character==Second && saved.id=="player:"+Second && PonyAppearance.Snapshot(saved).Equals(PonyAppearance.Snapshot(expected)),
                "Завершение сессии записало чужую идентичность/внешность во второй профиль.");
            Require(runtime.Session.Saves.SelectedSnapshot()?.WorldId==selectedWorld.WorldId,"Сессия потеряла выбранный мир.");
            Require(!runtime.Session.CharacterSelectionLocked,"Выход не освободил зафиксированный выбор персонажа.");
            var savedTime=CharacterTimeRecord.Read(secondDirectory);
            Require(savedTime!=null && savedTime.completeHistory && savedTime.trackedFrom==evidence.playTimeTrackedFrom &&
                savedTime.seconds-evidence.playTimeBefore>=2,
                "Полный выход не сохранил время выбранного персонажа до разблокировки меню.");
            evidence.playTimeAfterStop=savedTime.seconds;evidence.playTimePersisted=true;
            evidence.savedVerified=true;
            evidence.stage="menu-after-stop";
            Require(evidence.stopCallbacks==1 && !evidence.stoppedTooEarly,"Полный выход уведомил меню до остановки сети или повторно.");
            CheckMenuUnlocked();
            yield return CaptureMenu("menu-after-stop");
            yield return UiPointerProbe.Click(Rect(menu.Worlds));
            yield return Until(()=>runtime.Hud.WorldPickerReady);
            Require(runtime.Hud.GetComponentInChildren<WorldPickerView>(true)!=null,"Кнопка миров не открыла список после выхода.");
            yield return UiPointerProbe.Click(runtime.Hud.WorldChoiceRect(alternateWorld.Id));
            yield return Until(()=>runtime.Hud.WorldDescriptionReady &&
                runtime.Session.Saves.SelectedSnapshot()?.WorldId==alternateWorld.WorldId);
            Require(runtime.Session.LocalActor==null && !runtime.Session.CharacterSelectionLocked,"Выбор мира после выхода снова заблокировал сессию.");
            evidence.worldChangedAfterStop=true;Capture("world-after-stop");
            yield return UiPointerProbe.Click(Rect(menu.Characters));
            yield return Until(()=>runtime.Hud.Characters?.Ready==true);
            var returnedView=runtime.Hud.Characters.View;int returnedCard=-1;
            for(int i=0;i<returnedView.Names.Length;i++)
                if(returnedView.Names[i].gameObject.activeInHierarchy && returnedView.Names[i].text==First) returnedCard=i;
            Require(returnedCard>=0,"Первый персонаж не представлен после выхода.");
            yield return UiPointerProbe.Click(Rect(returnedView.Cards[returnedCard]));
            yield return Until(()=>runtime.Hud.Characters==null && runtime.Hud.WorldDescriptionReady);
            Require(runtime.Session.CharacterId==First && menu.Character.text==First && runtime.Options.Character==First,
                "Кнопка персонажей после выхода не сменила профиль.");
            Require(runtime.Session.Saves.SelectedSnapshot()?.WorldId==alternateWorld.WorldId,"Смена персонажа после выхода сменила независимый мир.");
            CheckFirst();CheckMenuUnlocked();evidence.characterChangedAfterStop=true;Capture("character-after-stop");
            Finish(true,(compareCopies?"Явное сравнение копий сохранило выбор и подтверждение лобби.":"Продолжение запустило выбранную копию без повторного выбора мира.")+" Согласие/игра/выход использовали pony-two; после остановки сети выбран другой мир и pony-one, исходный профиль неизменён.");
        }

        private void CheckMenuUnlocked()
        {
            Require(menu.gameObject.activeInHierarchy && menu.Controls.activeInHierarchy,"После выхода главное меню скрыто.");
            foreach(var control in new Selectable[]{menu.Host,menu.Join,menu.Worlds,menu.NewGame,menu.Characters,menu.Character,menu.Address,menu.CompareCopies})
                Require(control.IsInteractable(),"После выхода заблокировано управление меню: "+control.name);
        }

        private void CheckCopyLabels()
        {
            var selected=runtime.Session.Lobby.Copies.Find(copy=>copy.summary.snapshot==selectedWorld.Id);
            var alternative=runtime.Session.Lobby.Copies.Find(copy=>copy.summary.snapshot==branchAlternative.Id);
            Require(selected!=null && alternative!=null && selected.holder==alternative.holder &&
                selected.summary.revision==alternative.summary.revision &&
                alternative.summary.CompareTo(selected.summary)==WorldRelation.Divergent,
                "Начальный fixture не содержит две разошедшиеся ветви у одного владельца с одинаковым состоянием.");
            var selectedLabel=runtime.Hud.NetworkLobby.ChoiceRect(selected.key).GetComponentInChildren<Text>();
            var alternativeLabel=runtime.Hud.NetworkLobby.ChoiceRect(alternative.key).GetComponentInChildren<Text>();
            Require(selectedLabel.text!=alternativeLabel.text && selectedLabel.text.Contains("111111110") &&
                alternativeLabel.text.Contains("111111111"),"Подписи не различают ветви с совпадающими короткими ID.");
            Require(selectedLabel.preferredHeight<=selectedLabel.rectTransform.rect.height+.1f &&
                alternativeLabel.preferredHeight<=alternativeLabel.rectTransform.rect.height+.1f,
                "Нативный список обрезает сведения о двух ветвях.");
            evidence.copyIdentityVisible=true;evidence.selectedCopyLabel=selectedLabel.text;evidence.alternativeCopyLabel=alternativeLabel.text;
        }

        private IEnumerator Until(Func<bool> ready)
        {while(!finished && !ready()) yield return null;if(finished) yield break;yield return null;}
        // Flatten nested pointer coroutines so exceptions produce a contextual report and
        // every enumerator's finally releases its virtual input device / fixture lease.
        private IEnumerator Drive(IEnumerator routine)
        {
            var pending=new Stack<IEnumerator>();pending.Push(routine);
            try
            {
                while(!finished && pending.Count>0)
                {
                    object next=null;bool advanced=false;Exception failure=null;
                    try {advanced=pending.Peek().MoveNext();if(advanced) next=pending.Peek().Current;}
                    catch(Exception error) {failure=error;}
                    if(failure!=null) {Finish(false,failure.ToString());yield break;}
                    if(!advanced) {(pending.Pop() as IDisposable)?.Dispose();continue;}
                    if(next is IEnumerator child) pending.Push(child);else yield return next;
                }
            }
            finally {while(pending.Count>0) (pending.Pop() as IDisposable)?.Dispose();ReleaseQueue();}
        }
        private void CheckSelected(string context)
        {
            evidence.sessionCharacter=runtime.Session.CharacterId;
            evidence.profilePath=runtime.Session.Saves.CharacterDirectoryPath;
            Require(runtime.Session.CharacterId==Second && menu.Character.text==Second &&
                Path.GetFullPath(evidence.profilePath)==Path.GetFullPath(secondDirectory),
                $"Выбор рассогласован ({context}): Session={runtime.Session.CharacterId}, UI={menu.Character.text}, profile={evidence.profilePath}.");
        }
        private void CheckQueued()
        {
            CheckSelected("очередь подготовки");
            Require(preparation.Busy && runtime.Session.CharacterSelectionLocked && !menu.Host.interactable && !menu.Join.interactable && !menu.Characters.interactable &&
                evidence.hostCallbacks==0 && !NetworkServer.active && !NetworkClient.active && runtime.Session.LocalActor==null,
                "Незавершённая PrepareConnection разрешила действия/сеть или потеряла Busy.");
        }
        private void CheckLive()
        {
            CheckSelected("live");var actor=runtime.Session.LocalActor;
            Require(actor!=null && actor.player && actor.connected && actor.character==Second && actor.id=="player:"+Second &&
                actor.owner==runtime.Session.LocalOwner && PonyAppearance.Snapshot(actor).Equals(PonyAppearance.Snapshot(expected)),
                $"Игровой актёр не выбранный профиль: id={actor?.id}, character={actor?.character}, owner={actor?.owner}.");
            Require(runtime.Session.World?.worldId==selectedWorld.WorldId && runtime.Session.ServerWorld?.worldId==selectedWorld.WorldId,
                "Запущен другой мир вместо отдельно записанного.");
            var source=selectedWorld.CreateLiveWorld();
            foreach(var live in new[]{runtime.Session.World,runtime.Session.ServerWorld})
                Require(live.ancestors.Exists(a=>a.branchId==source.branchId && a.sequence==source.checkpointSequence) &&
                    live.extensions!=null && live.extensions.TryGetValue("menuFlowCopy",out var sentinel) && (string)sentinel=="selected-complete-copy",
                    "Запущена другая полная копия того же мира: история или дополнительное поле не совпали с выбранным источником.");
            foreach(var candidate in runtime.Session.World.actors)
                Require(!candidate.player || !candidate.connected || candidate.character!=First,"В мире подключён первый персонаж вместо второго.");
            evidence.actorId=actor.id;evidence.actorCharacter=actor.character;evidence.actorOwner=actor.owner;
            evidence.appearance=StateJson.ToJson(actor.appearance);
        }
        private void CheckRender()
        {
            var actor=runtime.Session.LocalActor;
            var pony=runtime.FindActorVisual(actor.id) as PonyVisual;
            Require(pony!=null && pony.ActorId==actor.id && pony.TryGetDrawnBounds(out _),"Нет фактически отрисованной пони выбранного актёра.");
            var key=PonyAppearance.Snapshot(expected);
            var parts=PonyRenderSelection.Frames(key,pony.DrawnClip,pony.DrawnExpression)[pony.DrawnFrame];
            var renderers=pony.GetComponentsInChildren<MeshRenderer>(true);
            var property=new MaterialPropertyBlock();int actual=0;
            foreach(var renderer in renderers)
            {
                if(!renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy) continue;
                int index=renderer.sortingOrder-WorldVisualOrderPolicy.ActorPartOrder;
                Require(index>=0 && index<parts.Length && parts[index].visible,
                    $"Неожиданная часть пони: {renderer.name}, индекс {index}, всего {parts.Length}.");
                renderer.GetPropertyBlock(property);
                var part=parts[index];
                var mesh=renderer.GetComponent<MeshFilter>()?.sharedMesh;
                var material=renderer.sharedMaterial;
                // При движении взгляда PonyGaze рисует зрачок на геометрии белка.
                if(part.sourceShape=="202" && material && material.IsKeywordEnabled("REMAINS_PUPIL"))
                {
                    int white=Array.FindLastIndex(parts,index,p=>p.sourceShape=="201" && PonyNestedEyeFrames.IsEyePart(p));
                    Require(white>=0 && mesh==parts[white].mesh,$"Геометрия зрачка не совпадает с белком {white} у части {index}.");
                    Require(property.GetTexture("_EyeMask")==parts[white].material.mainTexture,"Маска зрачка не совпадает с белком.");
                    Require(PonyGaze.IsPupilMaterial(material),"Не подключён материал движущегося зрачка.");
                }
                else Require(mesh==part.mesh && material==part.material,
                    $"Графика пони не соответствует выбранной внешности: {part.slot}, индекс {index}, выражение {pony.DrawnExpression}, материал {material}.");
                var tint=PonyAppearance.Tint(part.slot,key);
                if(PonyMagicRenderRoles.Contains(part)) tint.a*=pony.DrawnMagicActivity.Opacity;
                Require(property.HasColor("_Color") && property.GetColor("_Color")==tint,
                    $"Цвет части пони отличается от второго профиля: {part.slot}, ожидался {tint}, получен {property.GetColor("_Color")}.");
                actual++;
            }
            Require(actual==pony.DrawnPartCount && actual>0,"Количество фактически видимых частей рассогласовано.");
            evidence.drawnParts=actual;evidence.drawnClip=pony.DrawnClip;evidence.drawnFrame=pony.DrawnFrame;
            evidence.renderVerified=true;
        }
        private void CheckFirst()
        {
            var paths=Directory.GetFiles(firstDirectory,"*",SearchOption.AllDirectories);
            Require(paths.Length==firstFiles.Count,"Изменился набор исходных файлов pony-one.");
            foreach(var file in firstFiles)
                Require(File.Exists(Path.Combine(firstDirectory,file.relativePath)) && Hash(Path.Combine(firstDirectory,file.relativePath))==file.sha256,
                    "Изменён исходный файл pony-one: "+file.relativePath);
            evidence.firstSourceUnchanged=true;
        }
        private static string Hash(string path)
        {using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
        private static RectTransform Rect(Selectable control)=>control.GetComponent<RectTransform>();
        private static void Require(bool condition,string reason) {if(!condition) throw new InvalidOperationException(reason);}
        private IEnumerator CaptureMenu(string suffix)
        {
            var background=menu.Background;
            Require(background.isActiveAndEnabled && background.material.GetFloat("_Power")>0,
                "Фон главного меню выключен: "+suffix);
            var before=background.material.GetVector("_Motion");
            yield return new WaitForSecondsRealtime(.12f);
            Require(before!=background.material.GetVector("_Motion"),"Костёр не движется: "+suffix);
            Capture(suffix);
        }

        private void Capture(string suffix)
        {
            var canvas=runtime.Hud.GetComponent<Canvas>();
            string path=runtime.Options.Report+"."+suffix+".png";
            if(!menu.gameObject.activeInHierarchy)
            {
                NetworkFrameCapture.Save(Camera.main,path,canvas,1920,1080);
                return;
            }
            // RoomPresentationGate закрывает игровую камеру до входа в мир.
            // Для проверки Overlay снимаем тот же Canvas отдельной камерой.
            var camera=new GameObject("Проверка главного меню").AddComponent<Camera>();
            camera.enabled=false;
            camera.clearFlags=CameraClearFlags.SolidColor;
            try { NetworkFrameCapture.Save(camera,path,canvas,1920,1080); }
            finally { Destroy(camera.gameObject); }
        }
        private void ReleaseQueue() {queueArmed=false;queueLease?.Dispose();queueLease=null;}
        private void Update()
        {
            if(finished || runtime==null) return;
            if(queueArmed && preparation!=null && preparation.Busy) evidence.busyObservedFrames++;
            if(Time.unscaledTime>deadline) Finish(false,$"Таймаут: stage={evidence.stage}, character={runtime.Session.CharacterId}, actor={runtime.Session.LocalActor?.id}, busy={preparation?.Busy}, lobby={runtime.Session.Lobby.ClientWaiting}/{runtime.Session.Lobby.ClientBusy}, error={runtime.Session.Lobby.ClientError}.");
        }
        private void OnDestroy()
        {Mirror.NetworkDiagnostics.OutMessageEvent-=RestoredPhoenixShot;ReleaseQueue();if(runtime!=null) {runtime.Hud.HostRequested-=HostRequested;runtime.Session.SessionStopped-=SessionStopped;}}
        private void Finish(bool success,string detail)
        {
            if(finished) return;finished=true;ReleaseQueue();
            evidence.success=success;evidence.detail=detail;
            evidence.sessionCharacter=runtime?.Session.CharacterId;evidence.profilePath=runtime?.Session.Saves?.CharacterDirectoryPath;
            Debug.Log((success?"PASS ":"FAIL ")+"characters-selection: "+detail);
            File.WriteAllText(runtime.Options.Report,StateJson.ToJson(evidence,true));Application.Quit(success?0:1);
        }
        [Serializable] private sealed class FileProof {public string relativePath,sha256;}
        [Serializable] private sealed class Evidence
        {
            public bool success,cardSelected,characterConsent,lobbySelected,liveVerified,renderVerified,savedVerified,firstSourceUnchanged,
                stoppedTooEarly,worldChangedAfterStop,characterChangedAfterStop,directContinued,worldConsent,worldSourceUnchanged,remoteJoinedSelected,
                controlsVisible,copyIdentityVisible,playTimePersisted;
            public string detail,stage,libraryRoot,worldId,selectedSnapshot,sessionCharacter,profilePath,actorId,actorCharacter,actorOwner,appearance,drawnClip;
            public int queuedFrames,busyObservedFrames,hostCallbacks,drawnParts,drawnFrame,stopCallbacks;
            public string selectedCopyLabel,alternativeCopyLabel;
            public float controlsHeight;
            public double playTimeBefore,playTimeAfterStop;
            public string playTimeTrackedFrom;
            public FileProof[] firstSource;
        }
    }
}
