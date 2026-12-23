using Mirror;
using Remains.Content;
using Remains.Domain;

namespace Remains.Networking
{
    public struct SkillBookRequest : NetworkMessage
    {
        public string world,item,operation;
        public int generation,lifecycle;
    }

    public struct SkillSphereUsed : NetworkMessage { }
    public struct SkillBookCombatDenied : NetworkMessage { }

    public struct ContainerUnlockMessage : NetworkMessage
    {
        public string container;
        public InteractionAttempt interaction;
    }

    public struct ContainerUnlockReply : NetworkMessage { public bool unlocked,jammed; public int? hackAttemptsRemaining; }

    public struct SkillAllocationMessage : NetworkMessage
    {
        public string world, actor;
        public int generation, lifecycle;
        public SkillAllocation[] changes;
    }

    public struct ProgressionPurchaseMessage : NetworkMessage
    {
        public string world, actor, id;
        public int generation, lifecycle, expectedValue;
        public bool perk;
    }

    public sealed partial class CoopSession
    {
        private readonly System.Random bookRolls=new();

        public void RequestSkillBook(string item)
        {
            var actor=LocalActor;
            if(actor is not {connected:true,down:false} || actor.health<=0 || World==null ||
                !NetworkClient.isConnected || Travel.Pending) return;
            SendToServer(new SkillBookRequest {world=World.worldId,item=item,operation=System.Guid.NewGuid().ToString("N"),
                generation=actor.generation,lifecycle=actor.lifecycleSequence});
        }

        private void ReceiveSkillBook(NetworkConnectionToClient connection,SkillBookRequest request)
        {
            var actor=ConnectedActor(connection);
            if(ServerWorld==null || ServerWorld.worldId!=request.world ||
               !System.Guid.TryParseExact(request.operation,"N",out _) ||
               actor is not {player:true,connected:true,down:false} || actor.health<=0 ||
               actor.generation!=request.generation || actor.lifecycleSequence!=request.lifecycle) return;
            string transaction="skill-book:"+request.operation;
            var item=InventoryStacks.Find(actor,request.item);
            var catalog=ProgressionCatalog.Original;
            if(item==null || InventoryAvailability.Count(actor,item)<=0) return;
            bool book=catalog.IsProgressionBook(item.definition);
            if(!book && (Pause.IsServerPaused(actor.level) || !ProgressionCatalog.IsProgressionPotion(item.definition) &&
                CraftingCatalog.ModuleKey(item.definition)==null)) return;
            if(ProgressionItemUse.RequiresPeace(item.definition) && ServerWorld.IsTargeted(actor))
            {
                connection.Send(new SkillBookCombatDenied());
                return;
            }
            if(!ProgressionItemUse.TryCommit(ServerWorld,actor,item,transaction,bookRolls)) return;
            PublishProgression(actor,alreadyMarked:true);
            if(ProgressionCatalog.IsSkillSphere(item.definition)) connection.Send(new SkillSphereUsed());
        }

        private void ShowSkillBookCombatDenied(SkillBookCombatDenied _)
            => ShowNotice(GameLocalization.Text("info:noUseCombat[0]/n[0]",
                "Нельзя использовать во время боя!",nameof(CoopSession)));

        internal static float? ProgressionAttackMultiplier(ActorState attacker, string weapon)
        {
            if(weapon==GutsyAttack.Flame && GutsyAttack.Armed(attacker))return GutsyAttack.DamageFactor(attacker);
            if(attacker?.actorType==ScytheFlight.Type && attacker.creature?.scythe is {} blade)
                return 1+blade.bossLevel*.1f;
            if(attacker is not {player:true}) return null;
            if(attacker.progression==null && !CampaignSuit.Active(attacker) && EquippedArmorProtection.Profile(attacker)==null)return null;
            return ProgressionCatalog.Original.ActorWeaponMultiplier(attacker,weapon);
        }

        private void ApplyAcceptedHitProgression(AttackEvent attack)
        {
            attack.sneakCriticalHit=false;
            if(!NpcNaturalAttack.IsNatural(attack) && WeaponCatalog.Get(attack.weapon).projectileSpeed>0)
            {
                var launch=ServerWorld.projectiles.Find(flight=>flight.launch.id==attack.id)?.launch;
                attack.ammoVariant=launch?.ammoVariant;
                attack.progressionDamageMultiplier=launch?.progressionDamageMultiplier;
                attack.progressionFlatDamage=launch?.progressionFlatDamage;
                attack.progressionArmorPiercing=launch?.progressionArmorPiercing;
                attack.disintegrationChance=launch?.disintegrationChance;
                attack.projectileAccuracy=launch?.projectileAccuracy;
                attack.weaponImpact=launch?.weaponImpact;
                attack.criticalHit=launch?.criticalHit;
                return;
            }
            attack.ammoVariant=AmmoVariants.Selected(ServerWorld.Find(attack.attacker),attack.weapon);
            attack.progressionDamageMultiplier=ProgressionAttackMultiplier(ServerWorld.Find(attack.attacker),attack.weapon);
            if(TryMeleeWearScale(ServerWorld.Find(attack.attacker),attack,out float wearScale))
                attack.progressionDamageMultiplier=(attack.progressionDamageMultiplier??1f)*wearScale;
            attack.progressionFlatDamage=null;
            attack.disintegrationChance=null;
            attack.projectileAccuracy=null;
            attack.weaponImpact=ProgressionImpact(ServerWorld.Find(attack.attacker),attack);
            attack.progressionArmorPiercing=ProgressionArmorPiercing(ServerWorld.Find(attack.attacker),attack);
            attack.criticalHit=ProgressionCriticalHit(ServerWorld.Find(attack.attacker),attack);
        }

        private static CriticalHitProfile? ProgressionCriticalHit(ActorState attacker,AttackEvent attack)
            => attacker is {player:true} && !NpcNaturalAttack.IsNatural(attack) && !WeaponCatalog.IsExplosive(attack.weapon)
                ? ProgressionCatalog.Original.WeaponCriticalHit(attacker.progression,attack.weapon,
                    EquippedArmorProtection.Profile(attacker)?.CriticalChance??0f):null;

        private static float? ProgressionArmorPiercing(ActorState attacker,AttackEvent attack)
            => attacker is {player:true,progression:not null}
                ?ProgressionCatalog.Original.AttackArmorPiercing(attacker.progression,attack):null;

        private static WeaponImpactProfile? ProgressionImpact(ActorState attacker,AttackEvent attack)
            => attacker is {player:true,progression:not null} && !NpcNaturalAttack.IsNatural(attack)
                ?ProgressionCatalog.Original.WeaponImpact(attacker.progression,attack.weapon):null;

        private readonly System.Random lockRolls=new();

        internal float? ApplyFailedLockCost(ActorState actor,int kind,int difficulty,float? health,string target,long attempt,System.Random random)
        {
            if(kind!=LockSkillRules.Mechanical) return health;
            var (wear,pinBreak)=ProgressionCatalog.Original.MechanicalLockFailure(actor.progression);
            string definition=InventoryJournal.Count(actor,"pin")>0?"pin":"item:pin";
            bool hasPin=InventoryJournal.Count(actor,definition)>0;
            float remaining=System.Math.Max(0,(health??LockSkillRules.DefaultIntegrity)-
                LockSkillRules.FailedMechanicalWear(difficulty,actor.progression,hasPin,wear,random.NextDouble()));
            if(!hasPin || pinBreak<1f && random.NextDouble()>=pinBreak) return remaining;
            string transaction=$"lock-pin:{ServerWorld.worldId}:{target}:{attempt}";
            if(!SharedInventory.Consume(actor,definition,transaction:transaction)) return remaining;
            ServerWorld.completedTransactions.Add(transaction);
            actor.revision++;
            WorldChanges.Mark(ServerWorld,actor);
            if(SharedHostWorld) RaiseChanged(WorldChangeKind.Actors,new[]{"actors:"+actor.id});
            return remaining;
        }

        public void RequestContainerUnlock(InventorySource source,double heldSeconds=0)
        {
            var actor=LocalActor;
            if(actor==null || World==null || !NetworkClient.isConnected || Pause.IsPaused(actor.level)) return;
            if(source.LockJammed) {ShowNotice(NearbyLootRule.LockJammedText(source.HackAttemptsRemaining));return;}
            if(!source.HasTool(actor)) {ShowNotice(LockSkillRules.ToolNotice());return;}
            SendToServer(new ContainerUnlockMessage {container=source.id,
                interaction=new InteractionAttempt(World,actor,source.LockAttempts,heldSeconds)});
        }

        private void ReceiveContainerUnlock(NetworkConnectionToClient connection,ContainerUnlockMessage message)
        {
            var world=ServerWorld;
            var actor=ConnectedActor(connection);
            if(!message.interaction.Current(world,actor) || Pause.IsServerPaused(actor.level)) return;
            var container=world.containers.Find(value=>value.id==message.container);
            if(container==null || container.trialSealed || container.AlarmArmed || !LockSkillRules.IsLocked(container) || container.level!=actor.level ||
                UnityEngine.Vector2.Distance(actor.Position,container.Position)>2) return;
            if(FactoryPanel.InformationLock(container))
            {
                var panel=FactoryPanel.Information(container);
                if(!panel.AcceptsDuration(actor,message.interaction.heldSeconds) ||
                    !panel.Available(world,actor,CurrentServerInteractionRoom(actor.level)))return;
            }
            if(((InventorySource)container).LockJammed)
            {
                connection.Send(new ContainerUnlockReply {jammed=true,hackAttemptsRemaining=container.hackAttemptsRemaining});
                return;
            }
            if((container.lockAttempts??0)!=message.interaction.attempt) return;
            int kind=LockSkillRules.Type(container);
            if(!LockSkillRules.HasTool(actor,kind))return;
            double chance=LockSkillRules.ContainerChance(container,actor.progression);
            bool unlocked=chance>0 && lockRolls.NextDouble()<chance;
            if(chance>0)
            {
                float? integrity=!unlocked && kind==LockSkillRules.Mechanical
                    ?FactoryContainerLoot.MechanicalIntegrity(container):container.lockHealth;
                container.lockAttempts=message.interaction.attempt+1;
                if(unlocked)
                {
                    container.lockLevel=0;
                    AwardSkillPractice(actor,LockSkillRules.SkillId(kind));
                }
                else if(kind==LockSkillRules.Electronic)
                    container.hackAttemptsRemaining=LockSkillRules.RemainingAfterHackFailure(actor.progression,container.hackAttemptsRemaining);
                else container.lockHealth=ApplyFailedLockCost(actor,kind,container.lockLevel,integrity,container.id,message.interaction.attempt,lockRolls);
                WorldChanges.Mark(world,container);
                CommitWorld();
            }
            connection.Send(new ContainerUnlockReply {unlocked=unlocked,jammed=((InventorySource)container).LockJammed,
                hackAttemptsRemaining=container.hackAttemptsRemaining});
        }

        private void ShowContainerUnlockResult(ContainerUnlockReply reply)
            => ShowNotice(LockAttemptNotice(reply.unlocked,reply.jammed,reply.hackAttemptsRemaining));

        internal static string LockAttemptNotice(bool unlocked,bool jammed,int? hackAttemptsRemaining)
        {
            if(unlocked) return GameLocalization.Original("info:unLock[0]/n[0]");
            if(jammed || hackAttemptsRemaining==0) return NearbyLootRule.LockJammedText(hackAttemptsRemaining);
            return hackAttemptsRemaining switch
            {
                >10=>GameLocalization.Original("info:unTermLockFail2[0]/n[0]"),
                1=>GameLocalization.Original("info:unTermLockFail1[0]/n[0]"),
                int remaining=>GameLocalization.Original("info:unTermLockFail[0]/n[0]").Replace("@1",remaining.ToString()),
                _=>GameLocalization.Original("info:unLockFail[0]/n[0]")
            };
        }
        internal void AwardSkillPractice(ActorState actor, string skill)
        {
            var progress = actor.progression ?? new CharacterProgression();
            if (!ProgressionCatalog.Original.IncreaseSkill(progress, skill, spendPoint: false)) return;
            actor.progression = progress;
            CarriedItems.Bind(actor);
            actor.revision++;
            WorldChanges.Mark(ServerWorld, actor);
            progressionRecoveryPending=true;
            if (SharedHostWorld) RaiseChanged(WorldChangeKind.Actors, new[] { "actors:" + actor.id });
        }

        private void AwardDefeatExperience(ActorState defeated)
        {
            if(!TrialProgress.IsDefeatedEnemy(defeated))return;
            Remains.Content.OpponentJournal.Original.Record(ServerWorld,defeated);
            bool huntChanged=false;
            if(ServerWorld.trials!=null && ServerWorld.trials.TryGetValue(defeated.level,out var trial))
                TrialProgress.RecordDefeat(ServerWorld,defeated,trial.wavesStarted?LevelTime.ReadServer(defeated.level):0,out huntChanged);
            TrialNest.RecordFactoryDefeat(ServerWorld,defeated);
            huntChanged|=CryoTrial.RecordKill(ServerWorld.campaign,defeated);
            if(CampaignProgress.RecordDefeat(ServerWorld,defeated,
                defeated.id==CampaignProgress.ColdSight && Mechanisms.Trials?.Supply?.Eligible("mbase")==true,
                defeated.id==CampaignFinal.ShipId?LevelTime.ReadServer(defeated.level):null) || huntChanged)CommitWorld();
            AwardCreatureExperience(defeated);
        }

        private void AwardCreatureExperience(ActorState defeated)
        {
            int amount=ProgressionCatalog.Original.DefeatExperience(defeated);
            AwardSharedExperience(defeated.level,amount,defeated.id);
        }

        internal void AwardSharedExperience(string level,int amount,string source)=>AwardGroup(level,amount,source,0);

        private void AwardGroup(string level,int amount,string source,int points)
        {
            if (amount <= 0) return;

            var changedParts = new System.Collections.Generic.List<string>();
            foreach (var binding in playerIds)
            {
                var player = ServerWorld.Find(binding.Value);
                if (player is not {player:true,connected:true} || player.owner != binding.Key || player.level != level)
                    continue;
                var progress = player.progression ?? new CharacterProgression();
                int previousLevel = progress.Level;
                try
                {
                    progress.AwardExperience(amount);
                    progress.skillPoints=checked(progress.skillPoints+points);
                }
                catch (System.OverflowException)
                {
                    UnityEngine.Debug.LogWarning($"Награда не помещается в счётчики прогрессии: actor={player.id}, source={source}, xp={amount}.");
                    continue;
                }
                player.progression = progress;
                CarriedItems.Bind(player);
                if (points>0 || progress.Level > previousLevel) progressionRecoveryPending=true;
                player.revision++;
                WorldChanges.Mark(ServerWorld, player);
                changedParts.Add("actors:" + player.id);
            }
            if (SharedHostWorld && changedParts.Count > 0) RaiseChanged(WorldChangeKind.Actors, changedParts);
        }

        public void RequestProgressionPurchase(string id, bool perk)
        {
            var actor = LocalActor;
            if (actor is not {progression:not null,down:false} || actor.health<=0 ||
                string.IsNullOrEmpty(id)) return;
            var values = perk ? actor.progression.perks : actor.progression.skills;
            values.TryGetValue(id, out int expectedValue);
            SendToServer(new ProgressionPurchaseMessage
            {
                world = World.worldId, actor = actor.id, generation = actor.generation,
                lifecycle = actor.lifecycleSequence, id = id, perk = perk, expectedValue = expectedValue
            });
        }

        public void RequestSkillAllocation(SkillAllocation[] changes)
        {
            var actor = LocalActor;
            if (actor is not {progression:not null,down:false} || actor.health <= 0 || changes.Length == 0) return;
            SendToServer(new SkillAllocationMessage
            {
                world = World.worldId, actor = actor.id, generation = actor.generation,
                lifecycle = actor.lifecycleSequence, changes = changes
            });
        }

        private ActorState PurchaseActor(NetworkConnectionToClient connection, string world, string id, int generation, int lifecycle)
        {
            if (ServerWorld == null || world != ServerWorld.worldId ||
                !owners.TryGetValue(connection.connectionId, out string owner) ||
                !playerIds.TryGetValue(owner, out string actorId) || actorId != id) return null;
            var actor = ServerWorld.Find(actorId);
            if (actor is not {progression:not null,player:true,connected:true,down:false} ||
                actor.health <= 0 || actor.owner != owner || actor.generation != generation ||
                actor.lifecycleSequence != lifecycle) return null;
            return actor;
        }

        private void ReceiveSkillAllocation(NetworkConnectionToClient connection, SkillAllocationMessage message)
        {
            var actor = PurchaseActor(connection, message.world, message.actor, message.generation, message.lifecycle);
            if (actor != null && ProgressionCatalog.Original.TryAllocate(actor.progression, message.changes))
                PublishProgression(actor);
        }

        private void ReceiveProgressionPurchase(NetworkConnectionToClient connection, ProgressionPurchaseMessage message)
        {
            var actor = PurchaseActor(connection, message.world, message.actor, message.generation, message.lifecycle);
            if (actor == null || string.IsNullOrEmpty(message.id)) return;
            var progress = actor.progression;
            var values = message.perk ? progress.perks : progress.skills;
            values.TryGetValue(message.id, out int value);
            if (value != message.expectedValue) return;
            var catalog = ProgressionCatalog.Original;
            bool purchased = message.perk ? catalog.BuyPerk(progress, message.id)
                : catalog.IncreaseSkill(progress, message.id, spendPoint: true);
            if (purchased) PublishProgression(actor);
        }

        internal bool TryGrantDebugPoints(ActorState actor,string id,int count)
        {
            if(ServerWorld==null || !DebugItems.TryGrantPoints(actor,id,count)) return false;
            PublishProgression(actor);
            return true;
        }

        private void PublishProgression(ActorState actor,bool alreadyMarked=false)
        {
            if(!alreadyMarked)
            {
                actor.revision++;
                WorldChanges.Mark(ServerWorld,actor);
            }
            ServerWorld.revision++;
            BroadcastState(serverActors.Next(actor));
            if (SharedHostWorld) RaiseChanged(WorldChangeKind.Actors, new[] { "actors:" + actor.id });
            QueueProgressionRecovery();
        }

        private void QueueProgressionRecovery()
        {
            progressionRecoveryPending=true;
            CommitWorldAtFrameEnd();
        }
    }

    // Called after the host has checked the actor, combat and pause rules.
    public static class ProgressionItemUse
    {
        public static bool RequiresPeace(string id)
        {
            if(ProgressionCatalog.Original.IsProgressionBook(id))return true;
            string key=Restorative.Find(id)?.key??id;
            return ExportedContentCatalog.Load().TryItem(key,out var source) && source.ItemType=="food";
        }

        public static bool TryCommit(WorldState world,ActorState actor,ItemStack item,string transaction,System.Random rolls)
        {
            if(InventoryTransactions.Contains(world,transaction) || item==null ||
                InventoryStacks.Find(actor,item.id)!=item || InventoryAvailability.Count(actor,item)<=0) return false;
            var catalog=ProgressionCatalog.Original;
            var progress=actor.progression==null?new CharacterProgression():Remains.Serialization.StateJson.Copy(actor.progression);
            OrganHealth healed=null;
            string key=ProgressionCatalog.ItemKey(item.definition);
            if(key==RatForm.Item && (!actor.player || actor.health<=0 || actor.down || RatForm.Active(actor) ||
                BedRest.Active(actor) || ActorHoldRules.Active(actor)))return false;
            bool manaItem=ManaHealth.Dose(key)>0 || key=="item:potMP";
            if(manaItem && (!actor.player || actor.down || actor.health<=0)) return false;
            float radiation=key=="item:radcola"?ManaHealth.ColaRadiation(actor.progression):0;
            var dose=Restorative.Find(key);
            string module=CraftingCatalog.ModuleKey(item.definition);
            if(module!=null)
            {
                if(!actor.player || actor.down || actor.health<=0 || !progress.installedModules.Add(module)) return false;
            }
            else if(dose!=null)
            {
                if(!dose.CanUse(actor)) return false;
                if(Stimulants.Supports(dose.key) && !Stimulants.Use(progress,dose.key,rolls)) return false;
            }
            else if(key=="item:detoxin" && actor.poison>0)
            {
                // Снятие яда само по себе достаточно для приёма детоксина.
                Stimulants.Use(progress,item.definition,rolls);
            }
            else if(OrganTreatment.Supports(key))
            {
                if(actor.down || !actor.player) return false;
                healed=actor.organs==null?OrganHealth.FromRanks(progress):Remains.Serialization.StateJson.Copy(actor.organs);
                if(!OrganTreatment.Get(key).Apply(healed,progress)) return false;
                healed.Sync(progress);
            }
            else if(!(ProgressionCatalog.IsProgressionPotion(item.definition)
                ?catalog.TryDrinkProgressionPotion(progress,item.definition,rolls)
                :catalog.TryReadBook(progress,item.definition,rolls))) return false;

            // Invent.as 649–660. Resolve the return item and capacity before debiting the reader.
            ItemStack book=null;
            if(catalog.IsPrintedBook(item.definition))
            {
                book=ExportedContentCatalog.Load().CreateFormalItem("item:lbook",0,1);
                var existing=actor.inventory.Find(stack=>InventoryStacks.Compatible(stack,book));
                if(existing?.count==int.MaxValue) return false;
            }
            if(key!=ProgressionCatalog.Diary && key!=RatForm.Item && !SharedInventory.Consume(actor,item.definition,item.id,transaction)) return false;
            if(book!=null) InventoryStacks.Add(actor,book);
            actor.progression=progress;
            CarriedItems.Bind(actor);
            dose?.Apply(actor);
            if(key==RatForm.Item)RatForm.Begin(actor);
            // The normal owner-side radiation limit also resolves knockdown when the limit is zero.
            if(radiation>0) PlayerRadiation.Cure(actor,-radiation);
            if(manaItem) actor.lifecycleSequence++;
            if(key=="item:detoxin" && actor.poison>0)
            {
                PlayerPoison.Treat(actor,StimulantCatalog.Original.poisonCure);
                actor.lifecycleSequence++;
            }
            if(key=="item:potion_swim")
            {
                actor.oxygenSpent=0;
                actor.lifecycleSequence++;
            }
            if(healed!=null) {actor.organs=healed;actor.lifecycleSequence++;}
            if(key=="item:hydra") Stimulants.Pulse(actor,1);
            if(Stimulants.Supports(item.definition)) actor.health=System.Math.Min(actor.health,PlayerRadiation.HealthLimit(actor));
            actor.revision++;
            world.completedTransactions.Add(transaction);
            WorldChanges.Mark(world,actor);
            return true;
        }
    }
}
