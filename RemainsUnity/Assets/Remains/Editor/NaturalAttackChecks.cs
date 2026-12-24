using System;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class NaturalAttackChecks
    {
        private sealed class ForbiddenWeapon : IDamageRule {public float Calculate(string weapon,float speed)=>throw new InvalidOperationException("Естественная атака попала в оружейное правило.");}
        private sealed class OverrideDamage : INaturalAttackDamageRule {public float Calculate(string type)=>7;}
        public static void RunBatch()
        {
            ActorTypes.Load();Anatomy.Load();WeaponCatalog.Load();
            Run();
        }

        public static void Run()
        {
            ControllerCompletion();
            var source=new ActorState {id="natural-source",actorType="radroach",anatomy="radroach",level="check",health=8,facing=1,owner="one",weapon=null};
            var player=new ActorState {id="natural-player",actorType="pony",anatomy="pony",level="check",player=true,connected=true,owner="one",x=.8f,health=100};
            var other=player.Copy();other.id="natural-other";other.owner="two";other.x=2;
            var world=new WorldState {worldId="natural-check"};world.actors.AddRange(new[]{source,player,other});
            var clear=new RoomLayout {platforms=Array.Empty<RoomSurface>()};
            Require(!NpcAttackRules.TryBegin(source,source) && !source.attackBusy && source.attackId==null,"Естественная атака начала кусать себя.");
            var invalidTarget=player.Copy();invalidTarget.id="";bool badTarget=false;
            try {NpcAttackRules.TryBegin(source,invalidTarget);} catch(InvalidOperationException) {badTarget=true;}
            Require(badTarget && !source.attackBusy && source.attackId==null,"Цель без ID принята или успела изменить действие.");
            Require(NpcAttackRules.TryBegin(source,player) && source.npcWeaponAction.kind==NpcNaturalAttack.Kind && source.weapon==null,"Не начата безоружная атака.");
            string id=source.attackId;float remaining=source.attackRemaining;source.target=other.id;
            var ownership=new OwnershipService();ownership.Reassign(world,new[]{"one","two"});Require(source.owner=="one" && source.attackId==id,"Владелец сменился в середине естественной атаки.");
            source=StateJson.Copy(source);Require(source.npcWeaponAction.naturalAttackType=="radroach" && source.attackRemaining==remaining,"Save/restore потерял действие.");
            Require(NpcAttackRules.Complete(source,player,clear)==null && source.attackBusy,"Подготовка завершилась раньше времени.");
            source.attackRemaining=0;var attack=NpcAttackRules.Complete(source,player,clear);Require(attack!=null && attack.naturalAttackType=="radroach" && attack.weapon=="","Создано фиктивное оружие/потеряно действие.");
            Require(attack.naturalAttackTarget==player.id && StateJson.Copy(attack).naturalAttackTarget==player.id,"Событие или сериализация потеряли адресата укуса.");
            foreach(string invalid in new[]{"",source.id})
            {
                var malformed=StateJson.Copy(attack);malformed.naturalAttackTarget=invalid;bool refused=false;
                try {NpcNaturalAttack.ValidateEvent(malformed);} catch(InvalidOperationException) {refused=true;}
                Require(refused,"Событие укуса допускает отсутствующего или собственного адресата.");
            }
            var neighbor=new ActorState {id="natural-neighbor",actorType="radroach",anatomy="radroach",level="check",health=8,x=.3f};
            world.actors.Add(neighbor);
            var contacts=NpcNaturalAttack.Contacts(world,attack,clear);Require(contacts.Count==1 && contacts[0].id==player.id,"Укус перенаправился на соседнее живое тело.");
            neighbor.down=true;neighbor.health=0;
            contacts=NpcNaturalAttack.Contacts(world,attack,clear);
            Require(contacts.Count==1 && contacts[0].id==player.id,"Труп соседа перехватил адресный укус.");
            Require(!AttackScope.CanAffect(attack,neighbor,true) && !new DamageReceiver(new ForbiddenWeapon()).Apply(neighbor,attack,true),"Адресный укус принял посторонний адресат.");
            neighbor.down=false;neighbor.health=8;
            Require(!new DamageReceiver(new ForbiddenWeapon()).Apply(neighbor,attack,true) && neighbor.health==8 && neighbor.resolvedAttacks.Count==0,"Прямой вызов урона повредил живого соседа.");
            var receiver=new DamageReceiver(new ForbiddenWeapon());int feedback=0;DamageResult confirmed=default;
            receiver.Applied+=result=>{feedback++;confirmed=result;};
            Require(!receiver.Apply(player,attack,false) && feedback==0 && player.health==100,"Промах создал подтверждённое попадание.");
            Require(receiver.Apply(player,attack,true) && player.health==96 && !receiver.Apply(player,attack,true),"Урон не применён ровно один раз через отдельный контракт.");
            Require(feedback==1 && confirmed.naturalContact && confirmed.attack==attack.id && confirmed.amount==4,
                "Подтверждение естественной атаки отсутствует либо повторено.");
            attack.id="override-natural";receiver=new DamageReceiver(new ForbiddenWeapon(),null,null,new OverrideDamage());Require(receiver.Apply(player,attack,true) && player.health==89,"Не заменяется модовое правило естественного урона.");
            var wall=new RoomLayout {platforms=new[]{new RoomSurface {x=.45f,y=0,width=.1f,height=1}}};
            player.x=1.25f; // The victim's hull is behind the wall, not overlapping it.
            Require(NpcNaturalAttack.Contacts(world,attack,wall).Count==0,"Укус проходит через стену.");
            source.attackCooldown=0;source.x=0;source.target=player.id;player.x=3;Require(!NpcAttackRules.TryBegin(source,player),"Контактная атака начинается издалека.");
            player.x=.8f;Require(NpcAttackRules.TryBegin(source,player),"Не начата повторная атака.");world.actors[0]=source;
            player.connected=false;ownership.Reassign(world,new[]{"two"});Require(!source.attackBusy && source.attackId==null && source.owner=="two","Потеря владельца не отменила незавершённую атаку.");
            attack.naturalAttackTarget=other.id;attack.naturalAttackType="missing-natural-type";bool rejected=false;try {receiver.Apply(other,attack,true);} catch(InvalidOperationException) {rejected=true;}
            Require(rejected,"Неизвестный natural ID скрыт оружейным fallback.");
            Debug.Log("Естественные атаки: PASS — адресная капсула/terrain/contact, сосед и его труп не перехватывают укус, без предмета оружия, отдельный модовый урон, durable дедуп, finish-before-handoff и disconnect-cancel.");
        }
        // Exercise the controller-to-session route, including Mirror serialization, without opening a socket.
        private static void ControllerCompletion()
        {
            Require(!Mirror.NetworkClient.active && !Mirror.NetworkServer.active,"Проверка контроллера требует отключённую сеть.");
            var root=new GameObject("Проверка завершения укуса NPC");
            var connection=typeof(Mirror.NetworkClient).GetProperty("connection");
            var state=typeof(Mirror.NetworkClient).GetField("connectState",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            var previousConnection=connection.GetValue(null);var previousState=state.GetValue(null);var previousTransport=Mirror.Transport.active;
            AttackEvent sent=null;int sentCount=0;uint phoenixSample=0;
            void Observe(Mirror.NetworkDiagnostics.MessageInfo info)
            {
                if(info.message is Remains.Networking.AttackMessage message) {sent=message.Read();sentCount++;phoenixSample=message.phoenixSample;}
            }
            using var geometry=new Remains.Gameplay.SimulationGeometry(_=>new RoomLayout {id="check",left=-10,right=10,bottom=-10,top=10,
                platforms=Array.Empty<RoomSurface>(),ladders=Array.Empty<RoomLadder>()});
            try
            {
                var session=root.AddComponent<Remains.Networking.CoopSession>();session.ConfigureRules(WeaponCatalog.Rules);
                var world=new WorldState {worldId="controller-natural-check"};
                var source=new ActorState {id="biter",actorType="radroach",anatomy="radroach",level="check",owner="one",health=8,facing=1};
                var target=new ActorState {id="victim",actorType="pony",anatomy="pony",level="check",owner="one",player=true,connected=true,x=.8f,health=100};
                world.actors.AddRange(new[]{source,target});
                typeof(Remains.Networking.CoopSession).GetProperty("World").SetValue(session,world);
                typeof(Remains.Networking.CoopSession).GetProperty("LocalOwner").SetValue(session,"one");
                geometry.Reconcile(world);var controller=new Remains.Gameplay.NpcController(session,geometry);
                typeof(Remains.Networking.CoopSession).GetMethod("RaiseChanged",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                    .Invoke(session,new object[]{WorldChangeKind.All,null});
                Require(NpcAttackRules.TryBegin(source,target),"Контроллер: укус не начался.");
                string attackId=source.attackId;source.attackRemaining=0;
                typeof(Remains.Networking.CoopSession).Assembly.GetType("Mirror.GeneratedNetworkCode").GetMethod("InitReadWriters").Invoke(null,null);
                var transport=root.AddComponent<kcp2k.KcpTransport>();
                typeof(kcp2k.KcpTransport).GetMethod("Awake",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(transport,null);
                Mirror.Transport.active=transport;
                connection.SetValue(null,new Mirror.NetworkConnectionToServer());
                state.SetValue(null,Enum.Parse(state.FieldType,"Connected"));
                Mirror.NetworkDiagnostics.OutMessageEvent+=Observe;
                controller.Step(1f/60);
                Require(sentCount==1 && sent!=null && sent.id==attackId && NpcNaturalAttack.IsNatural(sent) && !source.attackBusy,
                    "Контроллер не отправил ровно одно завершённое естественное действие.");
                NpcNaturalAttack.ValidateEvent(sent,source);
                Require(new DamageReceiver(new ForbiddenWeapon()).Apply(target,sent,true) && target.health==96,
                    "Отправленный контроллером укус не наносит исходный урон.");
                controller.Step(1f/60);Require(sentCount==1 && phoenixSample==0,"Контроллер повторно отправил завершённый укус или подменил цель.");
                var room=geometry.Get(source.level);
                var pet=new PhoenixFriendship {friend=target.id,combat=new PhoenixCombat()};
                world.campaign=new CampaignState {phoenix=pet};
                PhoenixHealth.Call(pet,target);
                pet.combat.Step(world,target,room,world.actors,1,0,_=>throw new InvalidOperationException());
                var pose=new Remains.Networking.PhoenixPose {sequence=9,level=room.id,world=world.worldId,branch=world.branchId,
                    friend=target.id,position=source.Position+Vector2.right*.6f};
                const System.Reflection.BindingFlags instance=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                typeof(Remains.Networking.CoopSession).GetMethod("ReceivePhoenixPose",instance).Invoke(session,new object[]{pose});
                controller.LevelBrightness=(_,_)=>1;
                source.attackCooldown=0;source.facing=1;
                typeof(Remains.Gameplay.NpcController).GetMethod("Alarm",instance)
                    .Invoke(controller,new object[]{source,new AttackEvent {sourcePlayer=true,attacker=target.id,weapon=PhoenixFlame.Weapon}});
                Require(pose.Targets(source.target),"Видимый жар-феникс не стал целью после попадания.");
                controller.Step(.11f);
                Require(source.attackBusy && pose.Targets(source.attackTarget),"Контроллер потерял адресата укуса при поиске игрока.");
                source.attackRemaining=0;
                controller.Step(1f/60);
                Require(sentCount==2 && phoenixSample==pose.sequence && pose.Targets(sent.naturalAttackTarget),
                    "Контроллер потерял номер позы жар-феникса.");
                PhoenixContactChecks.Run(world,source,pose,sent,room);

                // A ghoul's touch is generated in parallel with its brain, outside Begin/Complete.
                var ghoul=new ActorState {id="ghoul",actorType="zombie0",anatomy="zombie0",level=room.id,
                    owner=source.owner,health=100,facing=1,attackId="previous-action"};
                source.down=true;source.health=0;
                world.actors.Add(ghoul);
                typeof(Remains.Networking.CoopSession).GetMethod("RaiseChanged",instance)
                    .Invoke(session,new object[]{WorldChangeKind.All,null});
                typeof(Remains.Gameplay.NpcController).GetMethod("Alarm",instance)
                    .Invoke(controller,new object[]{ghoul,new AttackEvent {sourcePlayer=true,attacker=target.id,weapon=PhoenixFlame.Weapon}});
                Require(pose.Targets(ghoul.target),"Гуль проигнорировал попавшего по нему феникса.");
                controller.Step(1f/30);
                Require(sentCount==3 && sent.attacker==ghoul.id && sent.id!=ghoul.attackId &&
                    phoenixSample==pose.sequence && pose.Targets(sent.naturalAttackTarget),
                    "Контакт гуля не передан отдельным действием с позой феникса.");
                PhoenixContactChecks.BodyHits(world,ghoul,pose,sent,room);
                typeof(Remains.Gameplay.NpcController).GetMethod("Alarm",instance)
                    .Invoke(controller,new object[]{ghoul,new AttackEvent {sourcePlayer=true,attacker=target.id,weapon="npc-shot"}});
                Require(!pose.Targets(ghoul.target),"Гуль не сменил цель после попадания игрока.");
            }
            finally
            {
                Mirror.NetworkDiagnostics.OutMessageEvent-=Observe;
                connection.SetValue(null,previousConnection);state.SetValue(null,previousState);
                UnityEngine.Object.DestroyImmediate(root);Mirror.Transport.active=previousTransport;
            }
        }
        private static void Require(bool valid,string reason)
        {if(!valid) throw new InvalidOperationException("Естественная атака: "+reason);}
    }
}
