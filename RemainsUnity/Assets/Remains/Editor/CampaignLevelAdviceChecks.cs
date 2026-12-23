using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Presentation;
using Remains.RoomFormat;
using Remains.Runtime;
using Remains.Serialization;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Editor
{
    internal static class CampaignLevelAdviceChecks
    {
        private static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Рекомендации перед переходом. "+detail);
        }

        internal static void Run()
        {
            GameLocalization.Initialize();
            Anatomy.Load();WeaponCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            world.campaign.objectives.Add("storyMain",new(){1,2});
            var actor=new ActorState{id="guest",owner="guest",player=true,connected=true,anatomy="pony",
                actorType="pony",health=100,progression=new CharacterProgression(),level="hub"};
            world.actors.Add(actor);
            var peer=new ActorState{id="host",owner="host",player=true,connected=true,anatomy="pony",
                actorType="pony",health=100,progression=new CharacterProgression(),level="hub"};
            world.actors.Add(peer);
            var root=new GameObject("Рекомендация уровня",typeof(RectTransform));
            // Mirror разрешает только один NetworkManager в каждой иерархии.
            var clients=new System.Collections.Generic.List<GameObject>(2);
            try
            {
                MechanismPersistence.Prepare(world,()=>{});
                ContainerAppearancePersistence.Prepare(world,()=>{});
                CoopSession Connect(ActorState reader)
                {
                    var child=new GameObject(reader.id);
                    clients.Add(child);
                    var client=child.AddComponent<CoopSession>();
                    typeof(CoopSession).GetProperty("World").SetValue(client,world);
                    typeof(CoopSession).GetProperty("LocalActorId").SetValue(client,reader.id);
                    return client;
                }
                var session=Connect(actor);
                var ui=new HudElements(LocalizationFonts.ForLanguage(GameLocalization.CurrentLanguage));
                var panel=new CampaignDialoguePanel(root.transform,ui,session);
                var other=new CampaignDialoguePanel(root.transform,ui,Connect(peer));
                bool Visible(string value)=>root.GetComponentsInChildren<Text>().Any(t=>t.text==value);
                string warning=CampaignText.Read("pip:wrLevel[0]/n[0]");
                string Low(string destination,int level)
                {
                    string value=CampaignText.LevelAdvice(destination,1);
                    Check(value.Contains("["+level+"]") && value.Contains("[1]") && value.EndsWith(warning) &&
                        !CampaignText.LevelAdvice(destination,level).Contains(warning),destination);
                    return value;
                }
                FactoryPreparation.CreateRegion(world,"nio");
                var map=new WorldMapPanel(root.transform,session);
                var view=root.GetComponentInChildren<WorldMapView>(true);
                var point=RoomTravelPointAuthoring.ReadAll(RoomAuthoring.Load("hub",world),"hub").Single(p=>p.kind==TravelPointKind.Map);
                actor.Position=point.Bounds.center;
                map.Open(point);
                var target=map.CampaignRect("nio").GetComponent<Button>();
                Check(target.isActiveAndEnabled && target.interactable,"Нет кнопки отдела");
                target.onClick.Invoke();
                Check(map.CanTravel && view.Description.text.Contains(Low("nio",7)),"Поездка в отдел");
                map.Close();

                foreach(var (land,destination,level) in new[]{("stable","core",15),("mane","mtn",17),("canter","minst",20),("encl","comm",29)})
                for(int i=0;i<2;i++)
                {
                    string parent=WorldFactories.StageLevel(land,i);
                    var record=FactoryPreparation.CreateRegion(world,parent);
                    var layout=FactoryLayoutReader.Read(record.layout,parent);
                    string exit=layout.Cells.Select(cell=>WorldFactories.ExitRoom(parent,layout,cell)).First(x=>x!=null);
                    LevelTimeMigration.Prepare(world,new[]{exit});
                    FactoryContentSources.Prepare(world,exit);
                    actor.level=exit;
                    var advice=FactoryContentSources.LevelAdvice(world,actor);
                    if(i==0){Check(advice==null,"Преждевременная подсказка "+exit);continue;}
                    Check(advice?.Destination==destination,"Зона "+exit);
                    var room=FactoryContentSources.Require(world,exit).GetComponent<FactoryLevelRoot>();
                    string before=StateJson.ToJson(world.campaign);
                    actor.Position=advice.Bounds.center+Vector2.right*(advice.Bounds.width+1);
                    panel.Observe(true);
                    Check(!panel.IsOpen,"Вне зоны "+exit);
                    actor.Position=CharacterSelectionProbe.Approach(room,advice.Marker,actor);
                    panel.Observe(false);
                    Check(!panel.IsOpen,"Занятый интерфейс "+exit);
                    panel.Observe(true);
                    Check(panel.IsOpen && panel.Current==null && panel.AdviceDestination==destination &&
                        Visible(WorldMapPanel.RegionName(destination)) && Visible(Low(destination,level)),"Первое посещение "+exit);
                    panel.Continue.onClick.Invoke();
                    panel.Observe(true);
                    Check(!panel.IsOpen && before==StateJson.ToJson(world.campaign),"Повтор или изменение задания "+exit);
                    peer.level=exit;
                    peer.Position=actor.Position;
                    peer.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(level-1);
                    other.Observe(true);
                    Check(peer.progression.Level==level && other.IsOpen && Visible(CampaignText.LevelAdvice(destination,level)),"Уровень "+exit);
                    other.Escape();
                    Check(!other.IsOpen && before==StateJson.ToJson(world.campaign),"Закрытие "+exit);
                    other.Observe(true);
                    Check(!other.IsOpen,"Повтор для второго игрока "+exit);
                }
                Debug.Log("CampaignLevelAdviceChecks PASS nio, core, mtn, minst, comm");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                foreach(var child in clients)UnityEngine.Object.DestroyImmediate(child);
                FactoryContentSources.Clear();
            }
        }
    }
}
