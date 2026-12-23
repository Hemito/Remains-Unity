using System;
using System.IO;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Domain
{
    // GameData, Script.step. Only the host advances commands. A busy frame can cross several commands.
    [Serializable]
    public sealed class CampaignMeeting : ExtensibleState
    {
        public string visitor;
        public double started;
        public int tick;
        public float focusX,focusY;

        internal static string Dialogue(string level)=>level switch
        {
            CampaignSearch.SharpLevel=>CampaignSearch.SharpDialogue,
            CampaignCaptives.Level=>FallsSprings.Butch,
            GraveOpening.Level=>GraveOpening.Dialogue,
            MentorVisit.Level=>MentorVisit.First,
            "begin"=>TutorialStation.Dialogue,
            Transmitter.IntroLevel=>Transmitter.Intro,
            "mtn"=>"dialAlicorn1",
            CampaignProgress.AlicornHall=>"dialAlicorn2",
            CampaignProgress.MinistryHall=>"dialMinst1",
            "mbase"=>"dialRanger2",
            CampaignProgress.CommandPost=>"dialRanger4",
            CampaignStorm.PersonalRoom=>"roomLP",
            "covert"=>"dialVelvet1",
            _=>null
        };

        // Music is the first command. Control and dialogue follow on their own ticks.
        internal static bool ImmediateMusic(string level)=>level is CampaignProgress.CommandPost or CampaignStorm.PersonalRoom or CampaignCaptives.Level;

        internal static int LinesAt(string level)=>level switch
        {
            "mtn"=>4,CampaignProgress.AlicornHall=>3,CampaignProgress.MinistryHall=>33,"mbase"=>32,
            CampaignCaptives.Level=>3,
            GraveOpening.Level=>GraveOpening.FirstLine,
            MentorVisit.Level=>MentorVisit.FirstLine,
            "covert" or "begin" or CampaignSearch.SharpLevel or Transmitter.IntroLevel=>2,
            _ when ImmediateMusic(level)=>1,
            _=>throw new InvalidOperationException("Нет постановки встречи в "+level)
        };

        // A show command captures the point once. The rest of the dialogue does not follow the NPC.
        static (int at,string target) ShowCommand(string level)=>level switch
        {
            CampaignProgress.MinistryHall=>(3,CampaignProgress.Mchavi),
            CampaignSearch.SharpLevel=>(1,CampaignSearch.Sharp),
            CampaignCaptives.Level=>(2,CampaignSearch.Butch),
            _=>(int.MaxValue,null)
        };

        static double Clock(string level,double? now)=>now is double time && double.IsFinite(time) && time>=0?time:
            throw new InvalidOperationException("Нет часов для встречи в "+level);

        internal static bool Begin(CampaignState state,ActorState actor,double? now,Vector2? target=null)
        {
            var level=actor.level;
            if(string.IsNullOrEmpty(actor.id))throw new InvalidOperationException("Нет участника встречи в "+level);
            var scene=new CampaignMeeting {visitor=actor.id,started=Clock(level,now)};
            if(target is Vector2 point){scene.focusX=point.x;scene.focusY=point.y;}
            else if(level==Transmitter.IntroLevel)throw new InvalidOperationException("Не задана цель показа передатчика.");
            return (state.meetings??=new()).TryAdd(level,scene);
        }

        internal static CampaignMeeting Find(CampaignState state,string level)=>
            level!=null && state?.meetings!=null && state.meetings.TryGetValue(level,out var data)?data:null;

        internal bool Advance(WorldState world,string level,double? now,string[] hallGuards)
        {
            if(level==MentorVisit.Level && tick>=MentorVisit.Interlude)
                return tick==MentorVisit.Interlude && MentorVisit.Advance(world.campaign,this,Clock(level,now));
            int end=LinesAt(level);
            if(tick>=end)return level=="begin" && tick is TutorialStation.First or TutorialStation.Second or TutorialStation.Activating &&
                TutorialStation.Advance(this,Clock(level,now));
            double time=Clock(level,now);
            int before=tick;
            // Do not publish intermediate frames during the one-second wait.
            while(tick<end)
            {
                int next=(level,tick) switch
                {
                    (GraveOpening.Level,_)=>GraveOpening.Next(tick),
                    ("mbase",1)=>31,
                    (CampaignProgress.MinistryHall,3)=>33,
                    _=>tick+1
                };
                if(time<started+next/30d)break;
                if(level==GraveOpening.Level && next==GraveOpening.Dress)GraveOpening.DressVisitor(world,visitor);
                var turn=TurnCommand(level);
                if(next==turn.at)ApplyTurn(world,level,turn.direction);
                if(level=="mtn" && next==2)
                {
                    if(!world.campaign.Done("storyMane",3))world.campaign.objectives["storyMane"].Add(3);
                }
                if(level=="mtn" && next==3)
                    Content.AlicornFields.WakeHall(world,hallGuards);
                var show=ShowCommand(level);
                if(next==show.at)
                {
                    var boss=world.Find(show.target);
                    if(boss==null || boss.level!=level)
                        throw new InvalidOperationException($"Нет цели показа {show.target} для {Dialogue(level)} в {level}.");
                    focusX=boss.x;focusY=boss.y;
                }
                if(next==end)world.campaign.pending.Add(level,Dialogue(level));
                tick=next;
            }
            if(level=="begin" && tick==end)TutorialStation.Advance(this,time);
            return tick!=before;
        }

        internal static CampaignMeeting Local(CampaignState state,ActorState actor,string openDialogue=null)
        {
            if(actor==null || actor.down || actor.health<=0)return null;
            var meeting=Find(state,actor.level);
            if(meeting==null || meeting.visitor!=actor.id || meeting.tick==0 && ImmediateMusic(actor.level))return null;
            // Opening the journal later or dismissing the dialogue must not lock movement.
            if(actor.level==MentorVisit.Level && meeting.tick>=MentorVisit.Interlude)
                return meeting.tick==MentorVisit.Interlude || openDialogue==MentorVisit.Second?meeting:null;
            return meeting.tick<LinesAt(actor.level) || openDialogue==Dialogue(actor.level)?meeting:null;
        }

        static (int at,int direction) TurnCommand(string level)=>level switch
        {
            CampaignProgress.AlicornHall=>(2,-1),
            CampaignProgress.MinistryHall or MentorVisit.Level=>(2,1),
            GraveOpening.Level=>(GraveOpening.Turn,-1),
            "mbase"=>(31,1),
            _=>(int.MaxValue,0)
        };

        // Script.turn добавляет 3 пикселя за такт. Только хост при переходе через
        // команду меняет скорость. Сохранённый tick исключает повтор при загрузке.
        void ApplyTurn(WorldState world,string level,int direction)
        {
            var actor=world.Find(visitor);
            if(actor is not {player:true,connected:true,down:false,health:>0} || actor.level!=level)return;
            actor.facing=direction;
            if(actor.hold==null && !BedRest.Active(actor))
            {
                actor.vx+=direction*3*PropImpactRules.MetresPerOriginalVelocity;
                // Тот же барьер, что у GuardBlast. Пакеты владельца до команды
                // не могут заменить выданную хостом скорость.
                actor.throwEpoch=++actor.holdEpoch;
            }
            actor.revision++;
            WorldChanges.Mark(world,actor);
        }

        internal static void Turn(CampaignState state,ActorState actor,string openDialogue)
        {
            var meeting=Local(state,actor,openDialogue);
            if(meeting==null)return;
            var turn=TurnCommand(actor.level);
            if(meeting.tick>=turn.at)actor.facing=turn.direction;
        }

        internal static Vector2? Focus(CampaignState state,ActorState actor,string openDialogue,int page=-1)
        {
            var scene=Local(state,actor,openDialogue);
            if(scene==null)return null;
            // Each reader turns pages locally. The host owns the point and the one-shot trigger.
            bool show=actor.level==Transmitter.IntroLevel
                ?openDialogue==Transmitter.Intro && page==Transmitter.FocusPage
                :scene.tick>=ShowCommand(actor.level).at;
            return show?new Vector2(scene.focusX,scene.focusY):null;
        }

        internal static void Validate(CampaignState state)
        {
            if(state.meetings==null)return;
            foreach(var pair in state.meetings)
            {
                var meeting=pair.Value;
                string level=pair.Key,id=Dialogue(level);
                bool pending=state.pending.TryGetValue(level,out var line);
                if(id==null || meeting==null || string.IsNullOrEmpty(meeting.visitor) ||
                    !double.IsFinite(meeting.started) || meeting.started<0 || !float.IsFinite(meeting.focusX) ||
                    !float.IsFinite(meeting.focusY))
                    throw new InvalidDataException("Повреждена постановка встречи в "+level);
                if(level==MentorVisit.Level && meeting.tick>=MentorVisit.Interlude)
                {
                    if(!MentorVisit.Valid(state,meeting,line))
                        throw new InvalidDataException("Неверная последовательность бесед в Стойле Пи.");
                    continue;
                }
                if(state.conversations.Contains(id) ||
                    (level=="begin" ? !TutorialStation.Valid(meeting.tick) : meeting.tick<0 || meeting.tick>LinesAt(level)) ||
                    level==GraveOpening.Level && !GraveOpening.Valid(state,meeting.tick) ||
                    level=="mbase" && meeting.tick is >1 and <31 ||
                    level==CampaignProgress.MinistryHall && meeting.tick is >3 and <33 ||
                    level=="mtn" && meeting.tick>=2 && !state.Done("storyMane",3) ||
                    pending!=(meeting.tick>=LinesAt(level)) || pending && line!=id)
                    throw new InvalidDataException("Повреждена постановка встречи в "+level);
            }
        }
    }
}
