using System;
using System.Collections.Generic;
using Remains.Domain;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace Remains.Editor
{
    internal static class OpponentSpeechChecks
    {
        public static void Run()
        {
            CheckEvents();
            var collection=LocalizationEditorSettings.GetStringTableCollection("Remains.Original");
            var voices=new[]{"raider","merc","ranger","encl","robobrain","protect","gutsy","eqd","sentinel"};
            if(OpponentSpeech.Voice("slaver3")!="raider" || OpponentSpeech.Voice("encl4")!="encl" ||
                OpponentSpeech.Voice("bossdron")!="sentinel" || OpponentSpeech.Voice("eqd")!="eqd" ||
                OpponentSpeech.Voice("hellhound1")!=null || OpponentSpeech.Group("eqd",SpeechCue.Idle,"ru").count!=0)
                throw new InvalidOperationException("Неверная группа реплик NPC.");
            int total=0,suppressed=0;
            foreach(string language in new[]{"ru","en","uk","pl","de","es","ja","zh-Hans","zh-Hant"})
            {
                var table=(StringTable)collection.GetTable(language);
                var keys=new HashSet<string>();
                int groups=0,hidden=0;
                foreach(string voice in voices)
                foreach(SpeechCue cue in Enum.GetValues(typeof(SpeechCue)))
                {
                    var (group,count)=OpponentSpeech.Group(voice,cue,language);
                    if(count==0)continue;
                    groups++;
                    for(int i=0;i<count;i++)
                    {
                        string key=OpponentSpeech.Key(voice,group,i);
                        string text=table.GetEntry(key)?.LocalizedValue;
                        if(!keys.Add(key) || string.IsNullOrWhiteSpace(text))
                            throw new InvalidOperationException($"Нет реплики NPC или повтор ключа {language}/{key}.");
                        bool filteredLine=OpponentSpeech.Filtered(voice,cue,i,language);
                        if(filteredLine)hidden++;
                        var stamp=new NpcSpeechState {cue=(byte)cue,variation=(ushort)i};
                        if(stamp.Key(voice,language)!=(filteredLine?null:key))
                            throw new InvalidOperationException($"Не совпал сетевой вариант реплики NPC {language}/{key}.");
                        string male=OpponentSpeech.Format(text,"raider3","@name");
                        string female=OpponentSpeech.Format(text,"raider2","@name");
                        CheckFormat(male,key,language);
                        CheckFormat(female,key,language);
                        if(text.Contains('#') && male==female)
                            throw new InvalidOperationException($"Совпали варианты пола NPC {language}/{key}.");
                    }
                }
                int filtered=language switch {"ru"=>25,"uk"=>28,"pl"=>27,"ja"=>16,"zh-Hans" or "zh-Hant"=>3,_=>18};
                if(groups!=81 || keys.Count!=(language=="uk"?754:746) || filtered!=hidden)
                    throw new InvalidOperationException($"Реплики NPC {language}, групп {groups}, строк {keys.Count}, отфильтровано {hidden}.");
                total+=keys.Count;
                suppressed+=hidden;
            }
            Debug.Log($"OpponentSpeechChecks PASS samples={total} filtered={suppressed}");
        }

        static void CheckEvents()
        {
            void Check(bool value,string label)
            {
                if(!value)throw new InvalidOperationException("Реплики противников. "+label);
            }
            var speaker=new ActorState {id="guard",actorType="encl1",Position=Vector2.right*2,health=100};
            var viewer=new ActorState {id="guest",player=true,Position=Vector2.left*2};
            var clock=new NpcSpeechClock(new System.Random(801));
            var mind=new RaiderMind {alert=RaiderBrain.MaxAlert-1};
            Check(clock.Observe(speaker,"encl1",mind,0,false,1,false,10),"Нет реакции на шум");
            var first=speaker.perception.speech;
            Check(first.cue==(byte)SpeechCue.Heard && first.delay>=110 && first.delay<260 &&
                first.Active(10) && !first.Active(9.9) && !first.Active(14),"Время и вид события");
            var copy=speaker.Copy();
            Check(copy.perception.speech.variation==first.variation && copy.perception.speech.at==10 &&
                !clock.Try(copy,"encl1",SpeechCue.Attack,11),"После передачи повторилась реплика");
            mind.alert=RaiderBrain.MaxAlert+10;
            Check(clock.Observe(copy,"encl1",mind,0,true,1,false,20) &&
                copy.perception.speech.cue==(byte)SpeechCue.Attack && copy.perception.speech.delay>=50 &&
                copy.perception.speech.delay<150,"Нет боевой реплики");
            mind.alert=29;mind.aware=true;
            Check(clock.Observe(copy,"encl1",mind,30,false,1,false,30) &&
                copy.perception.speech.cue==(byte)SpeechCue.Search,"Поиск после потери цели");
            copy.orders=NpcOrders.Quiet;
            Check(!clock.Try(copy,"encl1",SpeechCue.Idle,40) && clock.Try(copy,"encl1",SpeechCue.Attack,40) &&
                !clock.Try(copy,"gutsy",SpeechCue.Attack,50),"Приказ quiet");
            copy.orders=NpcOrders.PreplacedBody;
            Check(!clock.Try(copy,"encl1",SpeechCue.Death,60),"Заранее поставленное тело заговорило");
            var wall=new RoomLayout {id="wall",platforms=new[]{new RoomSurface {x=0,y=0,width=1,height=4}}};
            var clear=new RoomLayout {id="hall",platforms=Array.Empty<RoomSurface>()};
            var eye=viewer.Position+Vector2.up;
            Check(!Remains.Presentation.OpponentCaptions.Visible(speaker,viewer,wall,eye) &&
                Remains.Presentation.OpponentCaptions.Visible(speaker,viewer,clear,eye),"Видимость через стену");
            speaker.health=0;speaker.down=true;
            clock.Damage(speaker,_=>80);
            Check(speaker.perception.speech.cue==(byte)SpeechCue.Death,"Нет предсмертной реплики");
            Check(new NpcSpeechState {cue=(byte)SpeechCue.Idle,variation=25}.Key("raider","uk")==null,
                "Повторный выбор вместо фильтра");
            Debug.Log("OpponentSpeechChecks PASS events, transfer, visibility, filtering");
        }

        static void CheckFormat(string line,string key,string language)
        {
            if(string.IsNullOrWhiteSpace(line) || line.Contains('#') || line.Contains('|') || line.Contains("@lp"))
                throw new InvalidOperationException($"Ошибка разметки реплики NPC {language}/{key}.");
        }
    }
}
