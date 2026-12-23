using Mirror;
using Remains.Content;
using Remains.Domain;

namespace Remains.Networking
{
    internal struct PhoenixPose : NetworkMessage
    {
        public string world,branch,friend,level;
        public int revision,deaths;
        public uint sequence;
        public UnityEngine.Vector2 position;
        public bool left,perched,inWater;

        internal bool Targets(string id)=>sequence!=0 && id?.StartsWith(PhoenixFriendship.Prefix,System.StringComparison.Ordinal)==true &&
            id==PhoenixTarget.Id(friend,revision,deaths);

        internal bool Touch(WorldState state,ActorState source,AttackEvent attack,RoomLayout room,uint sample,double now)=>
            sample!=0 && sample==sequence && Matches(state,attack.level) &&
            PhoenixTarget.Contact(state,source,attack,room,position,perched || inWater,now);

        internal bool Matches(WorldState state,string area)=>sequence!=0 && world==state.worldId &&
            branch==state.branchId && level==area &&
            state.campaign?.phoenix is {recalled:false,health:{fraction:>0}} pet &&
            pet.friend==friend && pet.whistleRevision==revision && pet.health.deaths==deaths;
    }

    // Exposure belongs to the player. The host owns the bird and its HP.
    internal struct PhoenixExposure : NetworkMessage
    {
        public InteractionAttempt interaction;
        public uint sample;
        public float rate;
        public double until;

        internal bool Apply(WorldState world,ActorState player,RoomLayout room,PhoenixPose pose,double now)
        {
            if(!interaction.Current(world,player) || !double.IsFinite(until) || until<=0 ||
                until>now+.5 || until<now-2.5 || interaction.heldSeconds is <=0 or >1 ||
                !float.IsFinite(rate) || rate<=0 || sample==0 || sample!=pose.sequence ||
                !pose.Matches(world,player.level) || pose.friend!=player.id ||
                pose.revision!=interaction.attempt || PhoenixHealth.Owner(world,player.level)!=player ||
                room==null || !PhoenixCompanion.CanFollow(player,room))return false;
            return world.campaign.phoenix.health.Expose(player,rate,interaction.heldSeconds,until);
        }
    }

    internal struct PhoenixRequest : NetworkMessage
    {
        public InteractionAttempt interaction;
        public string whistle,cookie;
    }

    internal struct PhoenixReply : NetworkMessage
    {
        public PhoenixCompanion.Result result;
    }

    public sealed partial class CoopSession
    {
        internal PhoenixPose PhoenixSample { get; private set; }
        // Keep the sampled position that each peer actually used for the collision.
        readonly PhoenixPose[] phoenixHistory=new PhoenixPose[32];
        uint phoenixSequence;
        string phoenixNoticeWorld,phoenixNoticeActor;
        bool phoenixRecovering;
        void ObservePhoenixHealth()
        {
            if(World?.campaign?.phoenix is not {health:{} hp} pet || pet.friend!=LocalActorId)
            {phoenixNoticeActor=null;return;}
            bool recovering=hp.remaining>0;
            if(phoenixNoticeWorld==World.worldId && phoenixNoticeActor==pet.friend && phoenixRecovering!=recovering)
                PhoenixNotice(recovering?"petDie":"petRes");
            phoenixNoticeWorld=World.worldId;
            phoenixNoticeActor=pet.friend;
            phoenixRecovering=recovering;
        }

        internal void AcceptPhoenixContact(ProjectileState flight,uint sample,float traveled,float previous)
        {
            if(sample==0 || flight.phoenixHit || !float.IsFinite(traveled) || traveled<previous-.001f ||
                traveled>flight.traveled+.001f || flight.launch.sourcePlayer)return;
            var pose=phoenixHistory[sample%phoenixHistory.Length];
            if(pose.sequence!=sample || !pose.Matches(ServerWorld,flight.launch.level) ||
                PhoenixHealth.Owner(ServerWorld,pose.level) is not {} owner ||
                !PhoenixHealth.Hostile(ServerWorld,flight.launch))return;
            var bounds=PhoenixHealth.Bounds(pose.position);
            var point=flight.Path().PositionAt(traveled);
            if(!SurfaceContact.Entry(bounds,point,point,.05f).HasValue)
            {
                UnityEngine.Debug.LogWarning($"Вне границ жар-феникса: выстрел {flight.launch.id}, поза {sample}, точка {point}, границы {bounds}.");
                return;
            }
            flight.phoenixHit=true;
            var pet=ServerWorld.campaign.phoenix;
            pet.health.Hit(pet,owner,flight.launch,grounded:pose.perched || pose.inWater);
            ServerWorld.revision++;
        }
        double phoenixPoseAt;
        void ReceivePhoenixPose(PhoenixPose pose)
        {
            if(World==null || World.worldId!=pose.world || World.branchId!=pose.branch ||
                PhoenixSample.sequence!=0 && unchecked((int)(pose.sequence-PhoenixSample.sequence))<=0)return;
            PhoenixSample=pose;
        }

        internal void StepPhoenix(ActorFrameIndex actors,Gameplay.SimulationGeometry geometry,float delta)
        {
            ObservePhoenixHealth();
            if(!NetworkServer.active || ServerWorld?.campaign?.phoenix is not {friend:{Length:>0}} pet)return;
            var owner=ServerWorld.Find(pet.friend);
            if(pet.recalled || pet.health is {remaining:>0} || owner is not {connected:true,down:false,health:>0} ||
                geometry.Find(owner.level) is not {} room || !PhoenixCompanion.CanFollow(owner,room))
            {
                pet.combat?.Suspend();
                return;
            }
            if(Pause.IsServerPaused(owner.level))return;
            // Worlds through 176 had no HP field. Initialize them once on the first active call.
            if(pet.health==null)PhoenixHealth.Call(pet,owner);
            var combat=pet.combat??=new PhoenixCombat();
            combat.Step(ServerWorld,owner,room,actors.Frame,LevelTime.ReadServer(owner.level),delta,LaunchPhoenix);
            if(NetworkTime.time<phoenixPoseAt && PhoenixSample.Matches(ServerWorld,owner.level))return;
            if(++phoenixSequence==0)++phoenixSequence;
            var pose=new PhoenixPose {world=ServerWorld.worldId,branch=ServerWorld.branchId,friend=owner.id,level=owner.level,
                revision=pet.whistleRevision,deaths=pet.health.deaths,sequence=phoenixSequence,position=combat.flight.Position,left=combat.flight.Left,
                perched=combat.flight.Perched,inWater=combat.flight.InWater};
            PhoenixSample=pose;
            phoenixHistory[pose.sequence%phoenixHistory.Length]=pose;
            phoenixPoseAt=NetworkTime.time+1d/15;
            BroadcastState(pose,Channels.Unreliable);
        }

        void LaunchPhoenix(AttackEvent shot)
        {
            if(!Projectiles.Launch(shot))throw new System.InvalidOperationException("Повтор атаки жар-феникса "+shot.id);
            NetworkServer.SendToAll(AttackMessage.From(shot));
        }

        internal void ReportPhoenixExposure(float dose,float elapsed)
        {
            var owner=LocalActor;
            if(owner==null || World?.campaign?.phoenix is not {recalled:false,health:{fraction:>0 and <1}} pet ||
                pet.friend!=owner.id || !NetworkClient.isConnected || Travel.Pending ||
                !PhoenixSample.Matches(World,owner.level) || !LevelTime.HasLocal(owner.level))return;
            SendToServer(new PhoenixExposure {interaction=new InteractionAttempt(World,owner,pet.whistleRevision,elapsed),
                sample=PhoenixSample.sequence,rate=dose,until=LevelTime.ReadLocal(owner.level)});
        }

        void ReceivePhoenixExposure(NetworkConnectionToClient connection,PhoenixExposure message)
        {
            var owner=ConnectedActor(connection);
            if(owner==null || Pause.IsServerPaused(owner.level) || !message.interaction.Current(ServerWorld,owner))return;
            var pose=phoenixHistory[message.sample%phoenixHistory.Length];
            if(message.Apply(ServerWorld,owner,CurrentServerInteractionRoom(owner.level),pose,LevelTime.ReadServer(owner.level)))
                ServerWorld.revision++;
        }

        internal void FeedPhoenix(ItemStack item)
        {
            var player=LocalActor;
            var pet=World?.campaign?.phoenix;
            if(!NetworkClient.isConnected || Travel.Pending || !PhoenixHealth.CanFeed(pet,player,item) ||
                Pause.IsPaused(player.level))return;
            SendToServer(new PhoenixRequest {cookie=item.id,
                interaction=new InteractionAttempt(World,player,pet.health.meals,0)});
        }

        internal void CallPhoenix(ItemStack item)
        {
            var player=LocalActor;
            var pet=World?.campaign?.phoenix;
            if(!NetworkClient.isConnected || Travel.Pending || !PhoenixCompanion.OwnsWhistle(pet,player,item) ||
                Pause.IsPaused(player.level))return;
            SendToServer(new PhoenixRequest {whistle=item.id,
                interaction=new InteractionAttempt(World,player,pet.whistleRevision,0)});
        }

        void ReceivePhoenix(NetworkConnectionToClient connection,PhoenixRequest request)
        {
            var player=ConnectedActor(connection);
            var pet=ServerWorld?.campaign?.phoenix;
            if(!request.interaction.Current(ServerWorld,player) || pet?.friend!=player.id ||
                Pause.IsServerPaused(player.level))return;
            if(request.cookie!=null)
            {
                if(request.whistle==null && PhoenixHealth.Feed(ServerWorld,player,request.cookie,request.interaction.attempt,
                    CurrentServerInteractionRoom(player.level)))
                {
                    CommitWorld();
                    if(SharedHostWorld)RaiseChanged(WorldChangeKind.Skeleton,null);
                }
                else connection.Send(new PhoenixReply {result=PhoenixCompanion.Result.Unavailable});
                return;
            }
            var result=PhoenixCompanion.Toggle(pet,player,request.whistle,request.interaction.attempt,
                CurrentServerInteractionRoom(player.level));
            if(result is PhoenixCompanion.Result.Called or PhoenixCompanion.Result.Recalled)
            {
                CommitWorld();
                if(SharedHostWorld)RaiseChanged(WorldChangeKind.Skeleton,null);
            }
            connection.Send(new PhoenixReply {result=result});
        }

        void ShowPhoenixResult(PhoenixReply reply)
        {
            string key=reply.result switch
            {
                PhoenixCompanion.Result.Called=>"petCall",
                PhoenixCompanion.Result.Recalled=>"petRecall",
                PhoenixCompanion.Result.Forbidden=>"noPetCall",
                PhoenixCompanion.Result.Recovering=>"petNot",
                _=>"petNot2"
            };
            PhoenixNotice(key);
        }

        void PhoenixNotice(string key)
        {
            ShowNotice(GameLocalization.Text($"info:{key}[0]/n[0]",null,nameof(CoopSession))
                .Replace("@2",PhoenixHealth.RevivalSeconds.ToString())
                .Replace("@1",GameLocalization.Text("unit:phoenix[0]/n[0]","Жар-феникс",nameof(CoopSession))));
        }
    }
}
