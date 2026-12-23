using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Runtime;
using UnityEngine;

namespace Remains.Editor
{
    // rooms_thunder.xml. The garrison stays stationary in this traversal test.
    internal static class CampaignBoardingChecks
    {
        private static MovementController Motion(RoomLayout room)
        {
            var motion=new MovementController(room);
            motion.PositionRecovered+=a=>throw new InvalidOperationException($"Выталкивание на палубе {room.id} {a.Position}");
            return motion;
        }

        static void PullToDeck(WorldState world,ActorState pilot,RoomLayout room)
        {
            var state=world.campaign;
            state.boarding=Remains.Serialization.StateJson.Copy(state.boarding);
            var scene=state.boarding;
            state.Validate();
            var deck=FactoryArrival.BoardingDeck(world);
            var point=deck.Entry;
            var wreck=world.Find(CampaignFinal.ShipId).Copy();
            var orbit=(wreck.creature??=new NpcCreatureState()).thunder=new ThunderFlight();
            orbit.Step(wreck,room,5);
            pilot.Position=orbit.Sky.center;
            var guest=pilot.Copy();guest.id="guest";
            var absent=guest.Copy();absent.id="absent";absent.connected=false;
            var other=guest.Copy();other.id="other";other.level="hub";
            var third=guest.Copy();third.id="third";
            var fourth=guest.Copy();fourth.id="fourth";
            var party=new[]{pilot,guest,third,fourth,absent,other};
            int initialXp=guest.progression?.experience??0;
            double time=scene.started;
            if(scene.phase!=ThunderBoarding.Phase.Pulling || scene.Darkness(time+1)<.48f ||
                scene.Darkness(time+1)>.50f || scene.Darkness(time+61/30d)!=1 ||
                CampaignCheckpoints.CanRemember(state,pilot.level) || !CampaignProgress.DialogueBusy(state,pilot.level) ||
                TravelRules.Rejection(pilot,pilot.level,"hub",pilot.generation,pilot.lifecycleSequence,world:world)!=TravelNotice.Unavailable ||
                scene.Advance(world,party,time+61/30d) || scene.Advance(world,new[]{absent,other},time+3))
                throw new InvalidOperationException("Высадка до затемнения или без пилотов.");
            var pull=ThunderFlight.Pull(wreck,pilot,0,scene);
            var direction=(ThunderFlight.Center(wreck)-pilot.Position).normalized;
            if((pull-direction*orbit.Scale).sqrMagnitude>.000001f || ThunderFlight.Pull(wreck,absent,0,scene)!=Vector2.zero)
                throw new InvalidOperationException($"Неверный импульс к кораблю {pull}.");
            var motion=Motion(room);
            motion.Step(pilot,Vector2.zero,false,1f/30,ship:wreck,boarding:scene);
            if(Vector2.Dot(pilot.Position-guest.Position,direction)<=0)
                throw new InvalidOperationException("Пилот без управления не движется к кораблю.");
            int sequence=guest.lifecycleSequence;
            if(!scene.Advance(world,party,time+62/30d,room,deck) || scene.Advance(world,party,time+3,room,deck) ||
                state.boarding!=null || pilot.Position!=point.Arrival || guest.x>=pilot.x || deck.Station.Rejection(guest)!=null ||
                pilot.Velocity!=Vector2.zero || guest.lifecycleSequence!=sequence+1 ||
                absent.Position!=orbit.Sky.center || other.Position!=orbit.Sky.center)
                throw new InvalidOperationException("Ошибка совместной высадки после загрузки.");
            ActorSessionRules.Connect(absent,"return");
            int rejoined=absent.lifecycleSequence;
            world.actors.AddRange(new[]{guest,third,fourth});
            try
            {
                FactoryContentSources.EnterCampaignArea(world,absent,currentRoom:_=>room);
                FactoryContentSources.EnterCampaignArea(world,absent,currentRoom:_=>room);
            }
            finally
            {
                world.actors.Remove(guest);
                world.actors.Remove(third);
                world.actors.Remove(fourth);
            }
            for(int i=0;i<5;i++)
            {
                var member=party[i];
                var hull=Anatomy.Movement(member);
                if(member.y!=point.Arrival.y || !ActorTerrainMotion.IsClear(room,hull,member.Position) ||
                    !ActorTerrainMotion.SupportedByStaticSurface(room,hull,member.Position) ||
                    CampaignCheckpoints.Current(state,member.id,member.level)!=deck.Station.checkpointCode ||
                    member.progression?.experience!=initialXp+300)
                    throw new InvalidOperationException($"Палуба {member.id}, {member.Position}, опыт {member.progression?.experience}, ожидалось {initialXp+300}.");
                for(int j=0;j<i;j++)
                    if(InventorySource.BodyBounds(member).Overlaps(InventorySource.BodyBounds(party[j])))
                        throw new InvalidOperationException($"На палубе {member.id} {member.Position} пересёкся с {party[j].id} {party[j].Position}.");
            }
            if(absent.lifecycleSequence!=rejoined+1 ||
                CampaignCheckpoints.Current(state,absent.id,absent.level)!="G4LVPTIIy6KLZwpQ")
                throw new InvalidOperationException("Пилот после возвращения пропустил палубу или высадился дважды.");
            Debug.Log($"ThunderBoarding PASS, высадка {pilot.x}, {guest.x}, {third.x}, {fourth.x}, возврат {absent.x}, по 300 опыта.");
        }

        public static void Board(WorldState world,TravelPoint inside,MechanismButtonState button)
        {
            var pilot=CampaignChecks.CheckArmory(inside.level);
            world.actors.Add(pilot);
            try
            {
                using var geometry=new SimulationGeometry(id=>RoomLayout.Load(id,world));
                var players=new[]{pilot};
                var room=geometry.InteractionRoom(world,players,pilot.level);
                PullToDeck(world,pilot,room);
                var motion=Motion(room);
                FactoryContentSources.EnterCampaignArea(world,pilot);
                if(CampaignCheckpoints.Current(world.campaign,pilot.id,"thunder")!="G4LVPTIIy6KLZwpQ")
                    throw new InvalidOperationException("Высадка не активировала скрытую точку у входа на палубу.");
                int ticks=0;
                void Reach(Vector2 goal)
                {
                    for(int i=0;i<1200;i++)
                    {
                        if(CampaignGunneryProbe.Reached(pilot,goal))return;
                        var input=CampaignGunneryProbe.Walk(pilot,room,goal);
                        motion.Step(pilot,input.movement,input.jump,1f/60);
                        FactoryContentSources.EnterCampaignArea(world,pilot);
                        ticks++;
                    }
                    throw new InvalidOperationException($"Палуба, позиция {pilot.Position}, цель {goal}, скорость {pilot.Velocity}");
                }
                foreach(var goal in CampaignGunneryProbe.Deck(button.x))Reach(goal);
                var operations=new MechanismOperations(world);
                var radius=MechanismCatalogAsset.Load().Button(button.definition).CreateDefinition().interactionRadius;
                var result=operations.TryToggleDoors(pilot,button,radius,button.revision,"mechanism:test-deck");
                if(!result.Changed)throw new InvalidOperationException($"Пульт {button.id} не сработал, {result.Reason}");
                room=geometry.InteractionRoom(world,players,pilot.level);
                Reach(inside.Arrival);
                if(!inside.Interactable(world,pilot,room))
                    throw new InvalidOperationException($"После открытия полей нельзя войти через {inside.id} из {pilot.Position}");
                if(CampaignCheckpoints.Current(world.campaign,pilot.id,"thunder")!="ithpo6kLWQpBJSsL")
                    throw new InvalidOperationException($"На пути к реактору не достигнута вторая точка, позиция {pilot.Position}.");
                Debug.Log($"Boarding PASS, высадка, спуски, пульт и дверь за {ticks} тактов при 60 Гц.");
            }
            finally {world.actors.Remove(pilot);}
        }

        public static void Corridor(WorldState world,ActorState viewer,TravelPoint fall)
        {
            using var geometry=new SimulationGeometry(id=>RoomLayout.Load(id,world));
            var room=geometry.InteractionRoom(world,new[]{viewer},CampaignFinal.Reactor);
            TravelRules.Apply(viewer,room.id,room);
            var motion=Motion(room);
            for(int step=0;step<900;step++)
            {
                motion.Step(viewer,Vector2.right,false,1f/60);
                if(!FactoryContentSources.EnterCampaignArea(world,viewer))continue;
                if(CampaignProgress.Pending(world.campaign,viewer.level)=="dialFB7" && fall.Rejection(viewer)==null)
                {
                    Debug.Log($"Corridor PASS, выход после реактора и начало падения {viewer.Position}");
                    return;
                }
                break;
            }
            throw new InvalidOperationException($"Нет выхода к сцене падения из {viewer.Position}, цель {fall.Arrival}.");
        }
    }
}
