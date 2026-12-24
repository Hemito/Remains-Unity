using System.Collections;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        // Seed 104, two mirrored copies of tekhnika. Move only the lower chest.
        const string ShelfId="canter:7,2:6FMulENu4FoDX6QL";
        const string ShelfDevice=ShelfId+":transmitter";
        const string TwinDevice="canter:3,1:6FMulENu4FoDX6QL:transmitter";
        string shelfInventory;
        Vector2? releasedShelf;

        void CheckMovedShelf(WorldState world,string phase)
        {
            var chest=(ContainerState)WorldProps.Find(world,ShelfId);
            var device=world.Find(ShelfDevice);
            var twin=world.Find(TwinDevice);
            Require(!chest.held && chest.x>device.x+chest.width && Mathf.Abs(chest.y-device.y)<.025f &&
                !device.down && Mathf.Abs(device.x-274.4f)<.001f && Mathf.Abs(device.y-.8f)<.001f && device.vy==0 &&
                !twin.down && twin.y>20.79f,
                $"{phase}, {ShelfId} {chest.Position}, прибор {device.Position}, копия {twin.Position}.");
            if(releasedShelf.HasValue)
                Require(Vector2.Distance(releasedShelf.Value,chest.Position)<.025f &&
                    shelfInventory==StateJson.ToJson(chest.items),"После переноса изменилось положение или содержимое "+ShelfId);
        }

        IEnumerator MoveTransmitterShelf()
        {
            var session=runtime.Session;
            ContainerState Chest()=>(ContainerState)WorldProps.Find(session.World,ShelfId);
            ActorState Device()=>session.World.Find(ShelfDevice);
            var origin=Chest().Position;
            shelfInventory=StateJson.ToJson(Chest().items);
            var saved=runtime.CommandSource;
            float top=0;
            IEnumerator WaitFor(System.Func<bool> condition)
            {
                double end=Time.realtimeSinceStartupAsDouble+8;
                yield return Until(()=>condition() || session.LocalActor.down || Time.realtimeSinceStartupAsDouble>end);
                Require(!session.LocalActor.down && condition(),
                    $"{evidence.stage}, {ShelfId} {Chest().Position}, захват {Chest().held}, скорость {Chest().vx:R}, "+
                    $"прибор {Device().Position}, владелец {Device().owner}, здоровье игрока {session.LocalActor.health}.");
            }
            try
            {
                // In campaign probes the command source also enables the owned NPC simulation.
                runtime.CommandSource=()=>default;
                // The preceding volley can drain the bar. Recover normally before reaching for the chest.
                evidence.stage="canter-recover";
                yield return Until(()=>session.LocalActor.mana>=ActorState.MaxMana || session.LocalActor.down);
                Require(!session.LocalActor.down,"Персонаж выбыл во время восстановления маны перед захватом сундука.");
                evidence.stage="canter-shelf";
                PlacePairPlayer(origin+Vector2.right*1.9f);
                yield return WaitFor(()=>Device().owner==session.LocalOwner && Device().vy==0 &&
                    Mathf.Abs(Device().y-origin.y-Chest().height)<.001f);
                var holder=session.LocalActor;
                string rejection=TelekinesisGrab.Rejection(session.Rules.Telekinesis,holder,Chest(),runtime.Geometry.Get);
                Require(rejection==null && TelekinesisTarget.Nearest(session.World,holder,Chest().Center)?.Id==ShelfId,
                    $"Недоступен сундук {ShelfId} из {holder.Position}. {rejection}");
                top=Device().y;
                var aim=Chest().Center;
                bool held=true;
                runtime.CommandSource=()=>new PlayerCommand {hasAim=true,telekinesis=held,aim=aim};
                evidence.stage="canter-grab";
                yield return WaitFor(()=>Chest().held && Chest().owner==session.LocalOwner);
                aim=origin+new Vector2(1.55f,.08f);
                evidence.stage="canter-drop";
                yield return WaitFor(()=>Device().y<top-.7f && Device().vy==0 &&
                    Chest().x>origin.x+1.4f && Mathf.Abs(Chest().vx)<.1f);
                Require(Chest().held,"Преждевременное отпускание "+ShelfId);
                held=false;
                evidence.stage="canter-release";
                yield return WaitFor(()=>!Chest().held && Chest().vy==0 && Mathf.Abs(Chest().vx)<.01f);
            }
            finally {runtime.CommandSource=saved;}
            releasedShelf=Chest().Position;
            CheckMovedShelf(session.World,"гость");
            Debug.Log($"TransmitterShelfPair PASS {ShelfId} {origin} -> {releasedShelf.Value}, {top:R} -> {Device().y:R}");
        }
    }
}
