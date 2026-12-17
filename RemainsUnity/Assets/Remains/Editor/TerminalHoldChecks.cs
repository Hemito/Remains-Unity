using System;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Networking;
using UnityEngine;
using UnityEngine.UI;
using System.Reflection;

namespace Remains.Editor
{
    public static class TerminalHoldChecks
    {
        public static void CheckGuestAndHud()
        {
            CheckTiming();
            ButtonRepairChecks.CheckContext();
            GameLocalization.Initialize();
            var root=new GameObject("Проверка прогресса терминала",typeof(RectTransform),typeof(Canvas));
            var camera=new GameObject("Камера проверки терминала",typeof(Camera));
            var apply=typeof(GameLocalization).GetMethod("Apply",BindingFlags.NonPublic|BindingFlags.Static);
            string original=GameLocalization.CurrentLanguage;
            try
            {
                camera.tag="MainCamera";camera.transform.position=new Vector3(0,0,-10);
                camera.GetComponent<Camera>().orthographic=true;
                root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
                using var hint=new InteractionHint(root.transform,new HudElements(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")));
                var label=root.GetComponentInChildren<Text>(true);
                var panel=new FactoryPanel("sample","factory:0",new Rect(-.5f,-.5f,1,1),PanelKind.Data,2);
                using var generator=new TextGenerator();
                int count=0,controls=0;
                var platform=new MechanismButtonState {repairState=MechanismRepairStates.Ready,platformId="moving"};
                var door=new MechanismButtonState {repairState=MechanismRepairStates.Ready,doors={"door"}};
                var wave=new MechanismButtonState {repairState=MechanismRepairStates.Ready,trial=new TrialSwitch {action="wave",manual=true,size=1}};
                foreach(var language in GameLocalization.Languages)
                {
                    apply.Invoke(null,new object[]{language.code});
                    LocalizationFonts.ApplyTree(root.transform);hint.InvalidateLanguage();
                    foreach(var (id,source) in new[]{("pip:done[0]/n[0]","выполнено"),("info:unFixLock[0]/n[0]","Снова работает")})
                    {
                        var reply=new MechanismReply {accepted=true,reason=id};
                        if(SessionMechanisms.ReplyText(reply)!=GameLocalization.Text(id,source,nameof(TerminalHoldChecks)))
                            throw new InvalidOperationException($"Подтверждение кнопки {language.code}, {id}");
                        reply.accepted=false;
                        if(SessionMechanisms.ReplyText(reply)!=id)throw new InvalidOperationException("Изменён отказ механизма.");
                    }
                    foreach(var key in new[]{"E","Num 5"})
                    {
                        hint.SetInteractKey(key);
                        string press=key+" · "+GameLocalization.Text("gui:press[0]/n[0]","нажать",nameof(TerminalHoldChecks));
                        string launch=GameLocalization.Format("source.InteractionHint.f3a609440565dc2a",$"{key} · Запустить платформу",nameof(TerminalHoldChecks));
                        if(press==launch)throw new InvalidOperationException("Совпали подписи кнопки и платформы "+language.code);
                        foreach(var button in new[]{platform,door,wave,platform})
                        {
                            hint.RefreshMechanism(button,panel.area,true,null,0,false);
                            Canvas.ForceUpdateCanvases();
                            generator.Populate(label.text,label.GetGenerationSettings(label.rectTransform.rect.size));
                            if(!label.gameObject.activeInHierarchy || label.text!=(button==platform?launch:press) ||
                                generator.characterCountVisible<label.text.TrimEnd().Length)
                                throw new InvalidOperationException($"Подсказка механизма {language.code}, {key}, {button.platformId}, {label.text}");
                            controls++;
                        }
                    }
                    foreach(var key in new[]{"E","Num 5"})
                    foreach(var percent in new[]{0,25,50,99})
                    {
                        hint.SetInteractKey(key);
                        hint.RefreshPanel(panel,true,null,percent/100d);
                        Canvas.ForceUpdateCanvases();
                        generator.Populate(label.text,label.GetGenerationSettings(label.rectTransform.rect.size));
                        if(!label.gameObject.activeInHierarchy || !label.text.Contains(key) || !label.text.Contains(percent.ToString()) ||
                            generator.characterCountVisible<label.text.TrimEnd().Length)
                            throw new InvalidOperationException($"Подсказка терминала {language.code}, {label.text}, {label.rectTransform.rect}, символов {generator.characterCountVisible}");
                        count++;
                    }
                }
                Debug.Log($"Terminal HUD PASS {count}, mechanism hints {controls}");
            }
            finally
            {
                apply.Invoke(null,new object[]{original});
                UnityEngine.Object.DestroyImmediate(camera);UnityEngine.Object.DestroyImmediate(root);
            }
            StableTerminalChecks.Run();
        }

        public static void CheckTiming()
        {
            var actor=new ActorState {id="user",level="factory:0",health=100,progression=new CharacterProgression()};
            var panel=new FactoryPanel("a",actor.level,default,PanelKind.Data,2);
            var other=new FactoryPanel("b",actor.level,default,PanelKind.Locks);
            var hold=new TerminalHold();
            var world=new WorldState {worldId="world",branchId="a"};
            void Check(bool success)
            {
                if(!success)throw new InvalidOperationException("Ошибка удержания терминала, прогресс "+hold.Progress);
            }
            bool Tick(double dt,bool pressed=false,bool held=true,bool frozen=false,int revision=0,FactoryPanel target=null)
            {
                bool done=hold.Step(world,actor,target??panel,revision,pressed,held,frozen,dt,out double seconds);
                Check(!done || panel.AcceptsDuration(actor,seconds));
                return done;
            }
            Check(!panel.AcceptsDuration(actor,.99) && !panel.AcceptsDuration(actor,double.NaN));
            Check(!Tick(1,true) && !Tick(.5) && hold.Progress==.5 && !Tick(5,frozen:true) && hold.Progress==.5);
            Check(!Tick(.5,held:false) && !Tick(1) && hold.Progress==0);
            Check(!Tick(0,true) && !Tick(1,target:other) && !Tick(1));
            Check(!Tick(0,true) && !Tick(1,revision:1));
            Check(!Tick(0,true));
            actor.lifecycleSequence++;
            Check(!Tick(1));
            Check(!Tick(0,true) && !Tick(.5));
            world=new WorldState {worldId="world",branchId="a"};
            Check(!Tick(.25) && hold.Progress==.75);
            world.branchId="b";
            Check(!Tick(.25) && hold.Progress==0);
            world.branchId="a";
            Check(!Tick(1) && !Tick(0,true) && !Tick(.5));
            world.worldId="other";
            Check(!Tick(1));
            foreach(int skill in new[]{2,3})
            foreach(int hz in new[]{30,60,120})
            {
                actor.progression.skills["science"]=skill;
                int steps=skill==2?hz:hz*3/5;
                Check(!Tick(0,true));
                for(int i=1;i<steps;i++) Check(!Tick(1d/hz));
                Check(Tick(1d/hz) && !Tick(2));
            }
            Check(!new FactoryPanel("switch",actor.level,default,PanelKind.Trigger).RequiresHold);
            UnityEngine.Debug.Log("Terminal timing PASS");
        }
        public static void Run()
        {
            CheckTiming();
            WorldCatalogUiAuthoring.RegisterStrings();
            LocalizationOwnAuthoring.Apply("panel.hold");
            LocalizationOwnAuthoring.ValidateCoverage();
            var ui=UnityEditor.Localization.LocalizationEditorSettings.GetStringTableCollection(GameLocalization.UiTable);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(ui.SharedData);
            foreach(var table in ui.StringTables)UnityEditor.AssetDatabase.SaveAssetIfDirty(table);
            UnityEngine.Debug.Log("Terminal hold PASS");
        }
    }
}
