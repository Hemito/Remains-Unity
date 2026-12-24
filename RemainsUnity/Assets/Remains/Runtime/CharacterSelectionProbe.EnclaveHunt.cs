using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool EnclaveHuntProbe=>DeparturePairProbe && File.Exists(runtime.Options.Report+".enclave-hunt");
        const string HuntBase="encl",WallHound="hound-wall",FloorHound="hound-floor";
        Vector2 breachFeet;
        string[] breachCells;
        string breachAttack;

        // Both peers select the same ledge from the untouched base. A climb must have no ladder in reach.
        static (Vector2 start,Vector2 goal) HuntLedge(RoomLayout room)
        {
            var hull=Anatomy.Movement("hellhound1");
            var pony=Anatomy.Movement("pony");
            foreach(var surface in room.platforms.OrderBy(s=>s.x).ThenBy(s=>s.y))
            {
                if(surface.oneWay || surface.slopeDirection!=0 || surface.sourceDoorId!=null || surface.supportBody!=null)continue;
                foreach(int dir in new[]{1,-1})
                {
                    float edge=dir>0?surface.x:surface.x+surface.width;
                    var goal=new Vector2(edge+dir*1.6f,surface.y+surface.height);
                    var top=new Vector2(edge-dir*hull.width*.5f,goal.y);
                    if(!ActorTerrainMotion.IsClear(room,pony,goal) || !ActorTerrainMotion.SupportedByStaticSurface(room,pony,goal) ||
                        !ActorTerrainMotion.IsClear(room,hull,top) || !ActorTerrainMotion.IsClear(room,hull,goal))continue;
                    for(int i=1;i<=16;i++)
                    {
                        var feet=top-Vector2.up*(i*.4f);
                        if(!ActorTerrainMotion.IsClear(room,hull,feet) || room.WaterAt(feet,hull.height)!=WaterDepth.Dry ||
                            LadderMotion.Select(room.ladders,feet.x,feet.y,true,null)!=null)break;
                        bool wall=false;
                        foreach(var face in RoomSurfaces.NearStatic(room,new Rect(edge-.05f,feet.y+.01f,.1f,.02f)))
                            if(!face.oneWay && face.slopeDirection==0 && face.sourceDoorId==null && face.supportBody==null &&
                                Mathf.Abs((dir>0?face.x:face.x+face.width)-edge)<.01f &&
                                face.y<=feet.y+.02f && face.y+face.height>feet.y+.02f){wall=true;break;}
                        if(!wall)break;
                        if(i>=7 && ActorTerrainMotion.SupportedByStaticSurface(room,hull,feet))return (feet,goal);
                    }
                }
            }
            throw new System.InvalidOperationException("В Анклаве не найден уступ без лестницы.");
        }

        static (Vector2 feet,Vector2 goal,string[] cells) HuntFloor(RoomLayout room,Vector2 ledge)
        {
            var hull=Anatomy.Movement("hellhound1");
            var pony=Anatomy.Movement("pony");
            float step=room.terrain.Cell;
            foreach(var floor in room.platforms.OrderBy(s=>s.x).ThenBy(s=>s.y))
            {
                if(floor.oneWay || floor.slopeDirection!=0 || floor.sourceDoorId!=null || floor.sourceWallBlockId!=null ||
                    floor.supportBody!=null || floor.width<step*6 || floor.y<step*2)continue;
                int y=Mathf.RoundToInt(floor.y/step);
                for(int x=Mathf.RoundToInt(floor.x/step)+1;x+4<(floor.x+floor.width)/step;x++)
                {
                    var feet=new Vector2((x+.5f)*step,floor.y+floor.height);
                    var goal=feet+Vector2.right*(step*3);
                    if(Vector2.Distance(feet,ledge)<12 || room.WaterAt(feet,hull.height)!=WaterDepth.Dry ||
                        !ActorTerrainMotion.IsClear(room,hull,feet) || !ActorTerrainMotion.IsClear(room,hull,feet+Vector2.up*.35f) ||
                        !ActorTerrainMotion.IsClear(room,pony,goal) || !ActorTerrainMotion.SupportedByStaticSurface(room,pony,goal) ||
                        LadderMotion.Select(room.ladders,feet.x,feet.y,false,null)!=null)continue;
                    var cells=new string[3];
                    for(int i=0;i<3;i++)
                    {
                        int column=x+i-1;
                        if(room.terrain.Material(column,y) is not {Hp:<=5000,Threshold:<=5000})break;
                        cells[i]=TerrainDurability.Target(room,floor,feet+new Vector2((i-1)*step,-.01f));
                    }
                    if(cells.All(s=>s!=null))return (feet,goal,cells);
                }
            }
            throw new System.InvalidOperationException("Нет разрушаемой площадки Анклава.");
        }

        string CheckHuntFloor(WorldState world,RoomLayout room)
        {
            var cut=world.wallBlocks.Where(b=>breachCells.Contains(b.id)).ToArray();
            Require(cut.Length==3 && cut.All(b=>b.Destroyed && b.appliedAttacks.Count==1) &&
                cut.Select(b=>b.appliedAttacks[0]).Distinct().Count()==1 && cut[0].appliedAttacks[0].StartsWith("hound:",System.StringComparison.Ordinal),
                "Клетки под гончей не разрушены одним ударом.");
            string token=cut[0].appliedAttacks[0];
            Require(world.wallBlocks.Count(b=>b.appliedAttacks.Contains(token))==3 &&
                !ActorTerrainMotion.SupportedByStaticSurface(room,Anatomy.Movement("hellhound1"),breachFeet),
                "После пролома осталась опора или задет соседний блок.");
            return token;
        }

        IEnumerator EnclaveHunt(bool host)
        {
            var session=runtime.Session;
            var room=runtime.Geometry.Get(HuntBase);
            var ledge=HuntLedge(room);
            var floor=HuntFloor(room,ledge.start);
            breachFeet=floor.feet;
            breachCells=floor.cells;
            Debug.Log($"EnclaveHunt wall={ledge} floor={breachFeet} cells={string.Join(",",breachCells)}");
            ActorState Guest()=>session.World.actors.Single(a=>a.player && a.character=="pony-guest");
            ActorState Climbing()=>session.World.Find(HuntBase+":"+WallHound);
            ActorState Falling()=>session.World.Find(HuntBase+":"+FloorHound);
            var previous=runtime.CommandSource;
            try
            {
                evidence.stage="enclave-wall";
                if(host)
                {
                    yield return Until(()=>Vector2.Distance(Guest().Position,ledge.goal)<.3f);
                    ReleaseHound(Guest(),WallHound,ledge.start);
                }
                else
                {
                    PlacePairPlayer(ledge.goal);
                    yield return Until(()=>Climbing()?.owner==session.LocalOwner);
                    runtime.CommandSource=()=>default;
                }
                yield return Until(()=>OnHoundClimb(Climbing(),Guest().owner,ledge.start.y));
                var actor=Climbing();
                Require(LadderMotion.Select(room.ladders,actor.x,actor.y,true,null)==null,"Гончая выбрала лестницу.");
                Debug.Log($"HoundWall PASS {actor.id} owner={actor.owner} y={actor.y:F3} vy={actor.vy:F3}");
                evidence.stage="enclave-ledge";
                yield return Until(()=>Climbing() is {climbing:false,crouched:false} h && h.y>=ledge.goal.y-.05f &&
                    Mathf.Abs(h.x-ledge.goal.x)<1.6f && h.owner==Guest().owner);
                Debug.Log($"HoundLedge PASS {Climbing().Position}");
                evidence.stage="enclave-fall";
                if(host)
                {
                    yield return Until(()=>Vector2.Distance(Guest().Position,floor.goal)<.3f);
                    ReleaseHound(Guest(),FloorHound,breachFeet+Vector2.up*.35f,downward:true);
                }
                else
                {
                    session.PublishPose(Climbing(),final:true);
                    PlacePairPlayer(floor.goal);
                }
                yield return Until(()=>Falling()!=null);
                var fall=Falling();
                Require(fall.owner==Guest().owner && !fall.down,"Гончая при падении не у гостя.");
                evidence.stage="enclave-floor";
                yield return Until(()=>session.World.wallBlocks.Any(b=>b.id==breachCells[1] && b.Destroyed));
                yield return null;
                breachAttack=CheckHuntFloor(session.World,runtime.Geometry.Get(HuntBase));
                Debug.Log($"HoundFloor PASS {breachAttack} cells={string.Join(",",breachCells)} owner={Falling().owner}");
            }
            finally{runtime.CommandSource=previous;}
        }

        void VerifyEnclaveHunt()
        {
            var session=runtime.Session;
            var room=runtime.Geometry.Get(HuntBase);
            Require(CheckHuntFloor(session.Lobby.Startup.Selected.CreateLiveWorld(),room)==breachAttack &&
                CheckHuntFloor(session.ServerWorld,room)==breachAttack &&
                session.ServerWorld.Find(HuntBase+":"+FloorHound)?.owner==session.LocalOwner &&
                session.ServerWorld.Find(HuntBase+":"+WallHound)!=null,"После передачи изменился пролом или потеряна гончая.");
            Debug.Log($"HoundFloorRestore PASS {breachAttack}");
        }
    }
}
