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
        private static void CheckResults(InteractionHint hint,Text label)
        {
            void Equal(string text,string expected)
            {
                if(text!=expected || string.IsNullOrEmpty(text) || text.Contains("@1"))
                    throw new InvalidOperationException($"Подсказка {GameLocalization.CurrentLanguage} «{text}», ожидалось «{expected}».");
            }
            string Notice(PanelKind kind,FactoryPanel.Result result=FactoryPanel.Result.Success,int? left=null)=>
                CoopSession.PanelNotice(new PanelReply{kind=kind,result=result,remaining=left});
            var blocked=GameLocalization.Original("info:unLockBlock[0]/n[0]");
            var jammed=GameLocalization.Original("info:unLockZhopa[0]/n[0]");
            if(blocked==jammed || Notice(PanelKind.Alarm)==Notice(PanelKind.Alarm,FactoryPanel.Result.Triggered))
                throw new InvalidOperationException("Совпали сообщения о разных исходах "+GameLocalization.CurrentLanguage);
            Equal(Notice(PanelKind.Alarm),GameLocalization.Original("info:signalOff[0]/n[0]"));
            Equal(Notice(PanelKind.Alarm,FactoryPanel.Result.Triggered),GameLocalization.Original("info:signalZhopa[0]/n[0]"));
            Equal(Notice(PanelKind.Alarm,FactoryPanel.Result.Retry),GameLocalization.Original("info:signalFail[0]/n[0]"));
            Equal(Notice(PanelKind.Cell),GameLocalization.Original("info:robocellOff[0]/n[0]"));
            Equal(Notice(PanelKind.Data),GameLocalization.Original("info:unTermLock[0]/n[0]"));
            Equal(Notice(PanelKind.Robots),GameLocalization.Original("info:term1Act[0]/n[0]"));
            Equal(Notice(PanelKind.Locks),GameLocalization.Original("info:term2Act[0]/n[0]"));
            Equal(CoopSession.LockAttemptNotice(false,true,null),jammed);
            Equal(Notice(PanelKind.Data,FactoryPanel.Result.Locked,0),blocked);
            foreach(int n in new[]{11,10,2,1,0})
            {
                string expected=n==0?blocked:n==1?GameLocalization.Original("info:unTermLockFail1[0]/n[0]"):
                    n>10?GameLocalization.Original("info:unTermLockFail2[0]/n[0]"):
                    GameLocalization.Original("info:unTermLockFail[0]/n[0]").Replace("@1",n.ToString());
                Equal(Notice(PanelKind.Data,FactoryPanel.Result.Retry,n),expected);
                Equal(CoopSession.LockAttemptNotice(false,n==0,n),expected);
            }
            foreach(bool electronic in new[]{false,true,false})
            {
                int? attempts=electronic?0:null;
                float? integrity=electronic?null:0;
                hint.Refresh(new DoorState{skillLock=new DoorSkillLock{kind=electronic?LockSkillRules.Electronic:LockSkillRules.Mechanical,
                    difficulty=1,hackAttemptsRemaining=attempts,lockHealth=integrity}},true,null);
                Equal(label.text,electronic?blocked:jammed);
            }
            foreach(bool electronic in new[]{false,true,false})
            {
                hint.Refresh(new ContainerState{lockLevel=1,hackAttemptsRemaining=electronic?0:null,lockHealth=electronic?null:0,
                    extensions=new System.Collections.Generic.Dictionary<string,Newtonsoft.Json.Linq.JToken>
                    {["sourceLockType"]=electronic?LockSkillRules.Electronic:LockSkillRules.Mechanical}},true);
                Equal(label.text,electronic?blocked:jammed);
            }
            hint.SetInteractKey("Num 5");
            var trap=new HazardState{definition="mtrap"};
            foreach(bool closed in new[]{false,true,false})
            {
                trap.closed=closed;
                hint.RefreshHazard(trap,default,true,null,false);
                var action=closed?GameLocalization.Original("gui:rearm[0]/n[0]"):GameLocalization.Original("gui:disarm[0]/n[0]");
                Equal(label.text,"Num 5 · "+action+" · "+GameLocalization.Original("unit:mtrap[0]/n[0]"));
            }
            hint.RefreshHazard(new HazardState{definition="damexpl1"},default,true,null,false);
            Equal(label.text,"Num 5 · "+GameLocalization.Original("gui:disarm[0]/n[0]")+" · "+GameLocalization.Original("unit:damexpl1[0]/n[0]"));
        }

        public static void CheckGuestAndHud()
        {
            CheckTiming();
            ButtonRepairChecks.CheckContext();
            GameLocalization.Initialize();
            HazardCatalog.Load();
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
                    CheckResults(hint,label);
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
