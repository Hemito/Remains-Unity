using System;
using System.Collections.Generic;
using System.Linq;
using Mirror;
using UnityEngine;

namespace Remains.Networking
{
    // Keep these envelopes stable when versioning gameplay messages.
    public struct ProtocolHello : NetworkMessage {public int version;}
    public struct ProtocolReply : NetworkMessage {public int version;public bool accepted;public string reason;}
    public static class SessionProtocol
    {
        public const int Version=222;  // 222: личный подбор фонарика в начале сюжета.
        // 219: направление отхода от угрозы и срок по часам уровня.
        // 218: событие реплики в памяти NPC.
        // 217: ранги противников из комнаты влияют на урон, защиту и движение.
        // 216: отдельное обращение к Каламити перед вылетом с поверхности Стойла Пи.
        // 215: личный экран поражения пилотов при общем нокдауне.
        // 214: сложность обеих фаз Стойла Пи и состав штурма.
        // 211: такты полёта, уклонения и стрельбы дронов в PoseMessage.
        // 209: общие попытки снабжения и номер поставки в цене товара.
        // 206: синхронное притяжение к Тандерхеду и высадка группы.
        // 204: переходы к рейнджерам, в Анклав и к Тандерхеду после диалогов.
        // 203: переход группы на совет общины и обратно.
        // 200: повторные участки Стойла и отдельный проход к ядру.
        // 198: общие контакты гончих и гулей-солдат с преградами.
        // 197: переход между фазами Мчави.
        // 196: полёт игрока в позе для преследования Мега-Дроном.
        // 195: встреча с Шарп Шутером в ядре Стойла 88.
        // 194: кнопки механизмов передаются отдельными частями мира.
        // 193: поза жар-феникса при контактной атаке.
        // 192: независимые добавления в журналы попаданий и взрывов.
        // 191: упаковка профиля и крупных частей персонажа, отдельный журнал взрывов.
        // 190: состав встречи в гаражах и наблюдательность рейнджеров.
        // 189: разговоры с жителями и торговцами, говорящий zetr.
        // 188: общая сцена на кладбище после падения Тандерхеда.
        // 187: общая сцена первого визита в Стойло Пи.
        // 186: общее время пробуждения в учебных тоннелях.
        // 183: подтверждение третьей реплики у учебной станции МТН.
        // 182: лазание гончих. 181: столкновения гончих с преградами. 180: возврат группы при передаче мира. 179: передача мира при выходе хоста. 178: посадка жар-феникса. 177: здоровье жар-феникса. 176: атака жар-феникса. 175: приручение жар-феникса. 174: толчки гуля. 173: телекинез гулей. 172: лечебный импульс светящегося гуля. 171: визуальная волна МТН. 170: фиксированная дистанция подрыва залпа Тандерхеда.  // 169: guided projectile bearings.  // 168: trial door hold duration. 167: Enclave wing and cover signals. 166: timed gas contacts.  // 165: UTF-8 actor parts and append-only hit receipts.
        // 163: end the transformation potion on the host.
        // 162: campaign dialogue acknowledgements.
        // 161: trial laser signals and shared plate magazines.
        // 160: authenticated lift destination in TravelRequest.  // 159: paint pages, progression, trade and item state.  // 158: return rune stack in TravelRequest.  // 157: targeted lock tools, carried item effects.  // 156: sparse material cell damage changes shared collision.  // 155: branch-bound container inspection. 154: mechanism interaction context. 153: shared slime contact. 152: isolated door tick carries world revision instead of skeleton. 151: scoped panel and container interactions. 150: Vortex wall contacts. 149: shared can chime occupancy. 148: persistent factory nests. 147: compact list appends. 146: shared terminal alarm action. 145: shared information terminal hold. 144: terminal hold duration.  // 143: regional travel, shared trial progress and reward locks.  // 142: reanimation and shared module loot.  // 141: crafting request.  // 140: door and container alarms.  // 139: factory panel actions and turret allegiance.  // 138: factory devices. 137: SATS reservations. 136: organ reserves. 135: personal timed effects. 134: held flight power throw. 133: thrown body impact window. 132: actor power throw and post-release motion epoch. 131: per-NPC progression multipliers in explosion snapshots. 130: magic unavailable weapon rejection. 129: projectile accuracy against mines. 128: projectile accuracy before contact stops. 127: host projectile mana debit. 126: projectile interception by mines. 125: mine damage and blast chains. 124: player dash cooldown samples. 123: player stamina motion samples. 122: equipped armor durability. 121: host weapon repair kit requests. 120: host weapon wear and ammunition. 119: weapon impact and stun state. 118: confirmed projectile accuracy. 117: confirmed projectile disintegration chance. 116: localized weapon requirement rejections. 115: mechanical lock jam feedback. 114: electronic lock attempt feedback. 113: skill book requests. 112: progression purchase lifecycle. 111: explicit door skill locks. 110: shared container lock attempts. 109: perk-gated shared loot. 108: mine disarm attempts and outcomes. 107: hazard skill checks and expected trap state. 106: host-authoritative progression purchases. 105: wall contact segment. 104: wall block snapshot parts. 103: compact batched swept Box samples and obstacle-gated revival. 102: starting flashlight and utility light loot. 101: directed held flashlight and non-explosive throwable lights, swept one-point ball impact. 100: grenade cover frozen at detonation, host-planned incendiary droplet paths with timed landing, fire contacts on walls and ceilings, NPC tacticalProne pose. 99: grenade hold requests and persisted holder; DamageResult.naturalContact for the shared natural hit effect. 98: buttons and areas drive door groups (MechanismButtonState.doors, areaWidth, areaHeight). 97: factory layouts of generator 3 (a build before it rejects them on load). 96: numbered factories (the hub map names any number, the host creates it). 95: hidden item menu (DebugGrantRequest). 94: grenade contact prediction no longer bounces on world-coordinate rounding. 93: a molotov is lit when thrown (GrenadePoseMessage.fuel, FireState.fuel), no fuse. 92: fire (WorldState.fires, GrenadePoseMessage.shattered/impact, ActorState burning). 91: beds (ActorState.rest/restPose, RoomLayout.beds). 90: NPC grenades (ThrowRequest.thrower: sapient NPCs throw with GrenadeAim). 89: NPC self-healing (HealingRules: sapient NPCs heal themselves with a medkit). 88: NPC revival (ReviveMessage.healer: sapient NPCs revive allies with a medkit). 87: zombies (buried ones hidden from hits, glowing radiation, radioactive touch). 86: player radiation (ActorState.radiation, PlayerRadiation). 85: creature cling (spider mines on ceilings/walls), spider mine death blasts, spritebot. 84: authoritative contact for airborne electric damage. 83: typed armor. 82: snapshot-delta transport removed. 81: packed ticks and world parts.
        public static string Rejection(int offered)=>offered==Version?null:
            $"Несовместимый сетевой протокол: у клиента {offered}, у хоста {Version}. Используйте совместимые сборки. Сохранения не загружены.";
    }
    public sealed class ProtocolAdmission
    {
        private readonly CoopSession session;
        private readonly HashSet<int> approved=new();
        private readonly Dictionary<int,float> waiting=new();
        private readonly Dictionary<int,float> closing=new();
        private bool pending;
        private float deadline;
        internal int OfferedVersion {get;set;}=SessionProtocol.Version;
        public int RejectedCount {get;private set;}
        public bool ClientApproved {get;private set;}
        public string LastError {get;private set;}
        public bool IsApproved(int connection)=>approved.Contains(connection);
        public ProtocolAdmission(CoopSession session) {this.session=session;}
        public void RegisterServer()
        {
            approved.Clear();waiting.Clear();closing.Clear();RejectedCount=0;
            session.RegisterServerHandler<ProtocolHello>(Remains.Networking.MessageTiming.Server<ProtocolHello>((connection,message)=>
            {
                if(closing.ContainsKey(connection.connectionId)) return;
                string reason=SessionProtocol.Rejection(message.version);
                if(reason!=null) {Reject(connection,reason);return;}
                approved.Add(connection.connectionId);waiting.Remove(connection.connectionId);
                session.Handoff.Identify(connection);
                connection.Send(new ProtocolReply {version=SessionProtocol.Version,accepted=true});
            }));
        }
        public void RegisterClient()
        {
            ResetClient();
            NetworkClient.RegisterHandler<ProtocolReply>(Remains.Networking.MessageTiming.Client<ProtocolReply>(message=>
            {
                // Admission may still fail after the protocol handshake (for example, a taken character name).
                if(!pending && (!ClientApproved || message.accepted)) return;
                pending=false;
                if(!message.accepted || message.version!=SessionProtocol.Version)
                {LastError=string.IsNullOrEmpty(message.reason)?$"Хост использует несовместимый сетевой протокол {message.version}.":message.reason;session.ShowNotice(LastError);session.StopClient();return;}
                if(session.Handoff.CheckDestination() is string error)
                {LastError=error;session.ShowNotice(error);session.StopClient();return;}
                ClientApproved=true;session.ProtocolAccepted();
            }));
        }
        // Startup can spend seconds loading a room within one frame. The cached frame time
        // must not make a newly opened connection appear older than it actually is.
        public void Connected(NetworkConnectionToClient connection)=>waiting[connection.connectionId]=Time.realtimeSinceStartup+10;
        public void Disconnected(int id) {approved.Remove(id);waiting.Remove(id);closing.Remove(id);}
        public void Begin()
        {
            pending=true;ClientApproved=false;LastError=null;deadline=Time.realtimeSinceStartup+10;
            session.SendToServer(new ProtocolHello {version=OfferedVersion});
        }
        public void ResetClient() {pending=false;ClientApproved=false;}
        public void EndClient()
        {
            if(pending)
            {LastError="Соединение закрыто до согласования протокола. Проверьте совместимость сборок и сеть.";session.ShowNotice(LastError);}
            ResetClient();
        }
        public void Reject(NetworkConnectionToClient connection,string reason)
        {
            if(closing.ContainsKey(connection.connectionId)) return;
            approved.Remove(connection.connectionId);waiting.Remove(connection.connectionId);RejectedCount++;
            connection.Send(new ProtocolReply {version=SessionProtocol.Version,accepted=false,reason=reason});
            closing[connection.connectionId]=Time.realtimeSinceStartup+1;
            Debug.LogWarning($"Подключение отклонено: connection={connection.connectionId}, причина={reason}");
        }
        public void RejectDuplicateCharacter(NetworkConnectionToClient connection,string character)=>
            Reject(connection,$"Персонаж с именем «{character}» уже находится в сессии. Выберите другое имя в главном меню и подключитесь снова.");
        public void Step()
        {
            if(pending && Time.realtimeSinceStartup>deadline)
            {pending=false;LastError="Хост не подтвердил версию протокола. Проверьте соединение и совместимость сборок.";session.ShowNotice(LastError);session.StopClient();}
            if(!NetworkServer.active) return;
            foreach(var pair in waiting.ToArray())
                if(Time.realtimeSinceStartup>pair.Value && NetworkServer.connections.TryGetValue(pair.Key,out var connection))
                    Reject(connection,"Клиент не выполнил согласование сетевого протокола.");
            foreach(var pair in closing.ToArray())
                if(Time.realtimeSinceStartup>pair.Value)
                {closing.Remove(pair.Key);if(NetworkServer.connections.TryGetValue(pair.Key,out var connection)) connection.Disconnect();}
        }
    }
}
