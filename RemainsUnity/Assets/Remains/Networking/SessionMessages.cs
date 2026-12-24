using Mirror;
using Remains.Persistence;

namespace Remains.Networking
{
    public struct ZombieQuakeMessage : NetworkMessage
    {
        public string source,level;
        public int serial;
        public UnityEngine.Vector2 position,roomMin,roomMax;
        public float strength;
        public bool start;
    }

    // One reliable pulse. Each simulation owner applies it only to its own living ghouls.
    public struct ZombieFlareMessage : NetworkMessage
    { public string level; public UnityEngine.Vector2 position; public float radius,amount; public UnityEngine.Vector2 roomMin,roomMax; }

    // Cosmetic cue only. The host publishes the actual impulse with each affected body.
    public struct GuardBlastMessage : NetworkMessage
    { public string id,level; public UnityEngine.Vector2 position; }

    // The profile carries the same packed UTF-8 text as a full actor update.
    public struct JoinMessage : NetworkMessage
    { public string character; public string displayName; public byte[] characterUtf8; public string modFingerprint; public bool acceptMismatch; }
    public static class JoinCharacter
    {
        private static readonly System.Text.UTF8Encoding Utf8=new(false,true);
        internal const int MaximumBytes=4*1024*1024;

        public static byte[] Encode(string json)=>json==null?null:Pack(Utf8.GetBytes(json));
        internal static byte[] Pack(byte[] bytes)
        {
            if(bytes.Length>MaximumBytes)
                throw new System.IO.InvalidDataException($"Данные персонажа занимают {bytes.Length} байт при пределе {MaximumBytes}.");
            return PayloadCodec.Pack(bytes);
        }
        public static string Decode(byte[] packed)=>packed==null?null:Utf8.GetString(PayloadCodec.Unpack(packed,MaximumBytes));
        // The whole message must fit one reliable transport message; fail with a clear reason before sending.
        public static void RequireFits(JoinMessage message,int maxBytes)
        {
            int size=(message.characterUtf8?.Length??0)+(message.character?.Length??0)*3+(message.displayName?.Length??0)*3+(message.modFingerprint?.Length??0)*3+64;
            if(size>maxBytes)
                throw new System.InvalidOperationException($"Профиль персонажа слишком велик для подключения: около {size} байт при пределе транспорта {maxBytes}. Персонаж={message.character}.");
        }
    }
    public struct ModMismatchMessage : NetworkMessage { public byte[] manifest; }
    public struct WelcomeMessage : NetworkMessage { public string owner; public string actor; public string worldJson; }
    public struct WorldMessage : NetworkMessage { public string json; }
    // An actor's state: whole (json), or, after a previous message of the same stream, as its template plus the
    // changed cold texts (ActorPiecesSender); actor/sequence/baseSequence identify the stream position.
    public struct ActorMessage : NetworkMessage
    {
        public string json;
        public string actor;
        public uint baseSequence,sequence;
        public string template;
        public string[] cold;
        public bool appendAttacks,appendExplosions;
    }
    public struct PoseMessage : NetworkMessage
    {
        public string actor;
        public int throwEpoch;
        public int generation;
        public int lifecycleSequence;
        public uint sequence;
        public double sentAt;
        public float x, y, vx, vy;
        public int facing;
        public string pose;
        public float poseTime;
        public uint poseSequence;
        public bool climbing;
        public bool crouched;
        public float jumpSupportRemaining;
        public float stamina;
        public bool staminaExhausted;
        public float dashCooldown;
        public bool airJumpUsed,flightActive;
        public string weapon;
        public float weaponAngle,weaponTipX,weaponTipY;
        public float weaponReach,weaponLift;
        public bool weaponFlipY;
        public long weaponSelectionRevision;
        public Remains.Domain.WeaponRecoilPose weaponRecoil;
        public float heldItemPoseX,heldItemPoseY;
        public bool heldItemPoseValid;
        public string attackId;
        public bool attackBusy;
        public float attackRemaining,attackCooldown;
        public string target;
        public Remains.Domain.NpcPerceptionMemory perception;
        public Remains.Domain.HellhoundTimers hound;
        public Remains.Domain.DroneMotion drone;
        public Remains.Domain.AlicornPatrol patrol;
    }
    // Every sender and receiver goes through From/Read (StateJson). UnityEngine.JsonUtility writes an absent string as ""
    // and an absent object as a default one: a re-sent grenade explosion arrived as a natural attack of type "".
    public struct AttackMessage : NetworkMessage
    {
        public string json;
        public uint phoenixSample;
        public static AttackMessage From(Remains.Domain.AttackEvent attack)=>new() {json=Remains.Serialization.StateJson.ToJson(attack)};
        public Remains.Domain.AttackEvent Read()=>Remains.Serialization.StateJson.FromJson<Remains.Domain.AttackEvent>(json);
    }
    public struct ClearWeaponJamMessage : NetworkMessage
    {
        public string item;
        public int generation,lifecycle;
    }
    public struct NpcHitMessage : NetworkMessage { public string target; public int generation; public string attackJson; }
    public struct FriendlyHitMessage : NetworkMessage {public string target;public int generation,lifecycle;public string attackJson;}
    public struct ClaimMessage : NetworkMessage { public string transaction; public string container;public string item;public int quantity;public int actorGeneration,actorLifecycle; }
    // Acceptance means a prepared reservation, never an already awarded item.
    public struct ClaimReplyMessage : NetworkMessage {public string transaction;public bool accepted;public string reason;}
    // healer: empty for the sender's player; else a sapient NPC the sender owns (an NPC revival).
    public struct ReviveMessage : NetworkMessage { public string target; public string transaction; public bool selfHeal,module; public int healerGeneration,healerLifecycle,targetGeneration,targetLifecycle,damageSequence; public string item; public string healer; }
    public struct HealingReplyMessage : NetworkMessage {public string transaction;public bool success,module;public string reason;}
    public struct CampaignDefeatMessage : NetworkMessage { public string actor; public int lifecycle; }
    public struct NoticeMessage : NetworkMessage { public string text; public Remains.Content.WeaponRequirementFailure weaponRequirement; }
    public struct BackupAckMessage : NetworkMessage { public string world; public long revision; public string snapshot; }
}
