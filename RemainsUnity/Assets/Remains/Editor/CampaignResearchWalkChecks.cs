using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;
using static UnityEngine.Vector2;

namespace Remains.Editor
{
    internal sealed class CampaignResearchWalkChecks
    {
        const string Hatch="nio:5,0:wdLAWd18MBQPtMIx";
        readonly CampaignWalk walk;
        readonly MechanismOperations operations;

        internal CampaignResearchWalkChecks(CampaignWalk walk)
        {
            this.walk=walk;
            operations=new MechanismOperations(walk.world);
        }

        void Cross(string source)
        {
            var door=walk.room.travelPoints.Single(p=>p.id.EndsWith(":"+source,StringComparison.Ordinal));
            walk.CrossInterior(door.id);
        }

        void Press(string id)
        {
            var button=walk.world.mechanismButtons.Single(b=>b.id==id && b.level==walk.walker.level);
            var radius=MechanismCatalogAsset.Load().Button(button.definition).CreateDefinition().interactionRadius;
            var result=operations.TryToggleDoors(walk.walker,button,radius,button.revision,"mechanism:"+id,1);
            walk.Check(result.Changed && button.pressed,"Нажатие "+id+" "+result.Reason);
            walk.Refresh();
        }

        internal void ApproachChief()
        {
            walk.Move(right,100,6.8f);
            walk.Move(zero,99,drop:true);
            walk.Move(right,420,27.5f);
            Cross("XIujc4Qft4XAdxrt");
            walk.Move(left,240,16.5f);
        }

        internal void EnterDepartment()
        {
            walk.Refresh();
            walk.Move(right,240,27.5f);
            Cross("drAUJEDqfc6vvLSp");
            walk.Move(up+right,150);
            walk.Open("nio:0,0:pRM8GXSkfjDBGqxI");
            walk.Move(right,220,46);
        }

        internal void OpenFields()
        {
            // Первая группа. Лестница доступна только на обратной стороне.
            walk.Move(right,100,49);
            walk.Open("nio:1,0:hdgcEb2GwwxaFbhs");
            walk.Move(right,100,53.8f);
            walk.Open("nio:1,0:O97IiS0C5Eg3YLel");
            walk.Move(right,120,59);
            walk.Move(zero,100,drop:true);
            walk.Move(right,160,65);
            walk.Move(zero,60,drop:true);
            walk.Move(right,80,66.5f);
            walk.Open("nio:1,0:Nuv0OQgeWv3B2KLf");
            walk.Move(right,120,72);
            Cross("yRyk1c4YZcxmHkmc");
            walk.Move(left,100,69);
            walk.Move(up,250);
            walk.Move(right,100,72);
            Cross("g0ASFWTjNB7ItHX2");
            walk.Move(left,100,69);
            Press("nio:1,0:xMCRGN35koZfIwnX");
            walk.Move(right,100,72);
            Cross("XAmhGkBgBApg3ogf");
            walk.Move(left,100,69);
            walk.Move(zero,130);
            walk.Move(right,100,72);
            Cross("2pOP4dNL8qT4ZWlb");

            // Поднимаемся над полями и спускаемся к нижней кнопке между шахтами.
            walk.Move(left,300,58);
            walk.Move(up+right,90);
            walk.Move(up+left,85);
            walk.Move(up+right,90);
            walk.Move(zero,15);
            walk.Move(right,900,103.5f);
            walk.Move(right,33);
            walk.Move(right,8,jump:true);
            walk.Move(right,520,131.8f);
            walk.Move(zero,30);
            walk.Move(zero,90,drop:true);
            walk.Move(zero,90,drop:true);
            walk.Move(left,110,128.55f);
            walk.Move(left,8,jump:true);
            walk.Move(left,300,115);
            walk.Move(zero,25);
            Press("nio:3,0:LAiaQy83N51b1Tqf");
            walk.Move(right,170,122);
            walk.Move(zero,160);
            walk.Move(right,240,131.8f);
            walk.Move(zero,20);
            walk.Move(zero,75,drop:true);
            walk.Move(right,211,sprint:true);
            OpenLastThree();
        }

        void OpenLastThree()
        {
            walk.Move(right,220,160.4f);
            walk.Move(zero,25);
            walk.Move(left,50,160.6f);
            walk.Move(zero,25);
            walk.Move(up,20,jump:true);
            walk.Move(up,80);
            walk.Open("nio:4,0:F1IiqGN6XX40vp1f");
            walk.Move(up,33);
            walk.Move(up+left,40);
            walk.Move(left,200,152.5f);
            Press("nio:4,0:JoxgrPSJGk7aAgVg");
            walk.Move(right,180,160);
            walk.Move(zero,115);

            walk.Check(walk.walker.weapon=="crowbar","Для вскрытия настила нужен лом");
            foreach(int dx in new[]{0,6,-6})
            {
                walk.StrikeTerrain(new Vector2(dx,-10),dx);
                walk.Refresh();
            }
            walk.Move(zero,82);
            walk.Check(Mathf.Abs(walk.walker.y-20)<.01f,"Спуск через пробитый настил");
            walk.Move(right,90,161.8f);
            walk.Open("nio:4,0:zLVyIcwd9MqMGJr2");
            walk.Move(right,160,169);
            walk.Open("nio:4,0:OtyjkhZSLL8KGvvc");
            walk.Move(right,120,173.8f);
            walk.Move(up,112);
            walk.Move(left,80,171.6f);
            Press("nio:4,0:Supg4a1PfVrkxmYh");
            walk.Move(right,80,173.6f);
            walk.Move(zero,90,drop:true);
            walk.Move(left,200,164.2f);
            walk.Move(zero,19);
            for(int i=0;i<3;i++)
            {
                walk.Move(zero,43,jump:true);
                walk.Move(zero,37);
            }
            walk.Move(up,135);
            walk.Move(right,60,165);
            walk.Move(right,27,jump:true);
            walk.Move(zero,58);
            walk.Move(right,30,jump:true);
            walk.Open("nio:4,0:0I5ftd3CBDS1wp9a");
            walk.Move(right,320,185);
            walk.Move(zero,22);
            Press("nio:4,0:SPdmwMC47NhiAkvq");
        }

        internal void ToMainframe()
        {
            walk.Move(left,260,171.6f);
            walk.Move(zero,20);
            walk.Move(zero,45,jump:true);
            walk.Move(zero,30);
            walk.Move(left,180,165);
            walk.Move(zero,60);
            walk.Move(right,100);
            walk.Move(zero,60,drop:true);
            walk.Move(right,460,192.6f);
            walk.Move(zero,20);
            walk.Move(zero,17,jump:true);
            var hatch=walk.world.FindDoor(Hatch);
            var access=new NearbyDoorAccess();
            var released=StateJson.Copy(hatch);
            released.switchLocked=false;
            walk.Check(hatch is {switchLocked:true,Blocks:true} && access.Rejection(walk.walker,released)==null &&
                DoorOperations.SetOpen(hatch,walk.walker,hatch.revision,true,access,false,out _)==DoorChange.Rejected,
                "Запрет открытия до сигнала "+Hatch);
            walk.Move(zero,80);
            walk.Move(right,80,193.8f);
            walk.Open("nio:5,0:Bgx7AZE4do7O0cWf");
            walk.Move(right,80,196);
            walk.Move(zero,90);
            walk.Move(left,100,196.6f);
            walk.Move(zero,60);
            BringCrate();
            RideLift();
            Press("nio:5,0:T8VM5GWr1nt6uk9y");
            walk.Check(hatch.open && !hatch.switchLocked && !hatch.Blocks && hatch.CanInteract,"Разблокировка "+Hatch);
            walk.Move(left,100,190);
            Cross("4I2pl8m1w1VV7vC6");
            walk.Move(right,340,206.6f);
            walk.Move(zero,90);
            Debug.Log("Research Walk PASS "+walk.walker.level+" "+walk.walker.Position);
        }

        // Берём настоящий ящик из зала. Проверяем видимость, массу, радиус и движение, без сетевого владения.
        void BringCrate()
        {
            var rule=new MassLimitedTelekinesisRule(TelekinesisSettings.Load());
            var actor=walk.walker;
            var props=new WorldPropView(walk.world);
            var box=props.Single(b=>b.level==actor.level && b.id=="nio:5,0:WDvtt04N9MesqmmW");
            string reason=TelekinesisGrab.Rejection(rule,actor,box,_=>walk.room);
            walk.Check(reason==null,"Захват ящика "+box.id+" "+reason);
            var limits=TelekinesisFollow.Limits(rule,actor);
            var hull=new MovementHull();
            const float dt=1f/60;
            box.held=true;
            var target=rule.Target(actor,new Vector2(189.6f,20.25f+box.anchorHeight));
            for(int i=0;i<260;i++)
            {
                walk.Check(rule.Rejection(actor,box,true)==null,"Потерян ящик "+box.id);
                PropMotion.StepHeld(box,walk.room,dt,target,props,hull,limits.responseScale,limits.axisSpeed);
                actor.mana-=rule.ManaPerSecond(actor,box)*dt;
            }
            box.held=false;
            for(int i=0;i<60;i++)PropMotion.Step(box,walk.room,dt,null,props,null,hull);
            walk.Refresh();
            walk.Check(Mathf.Abs(box.x-target.x)<.05f,"Ящик остановился у "+box.Position);
            walk.Move(left,200,189.8f);
            walk.Move(zero,30);
            walk.Move(zero,43,jump:true);
            walk.Move(zero,37);
            walk.Check(Mathf.Abs(actor.y-(box.y-box.anchorHeight+box.height))<.01f,"Приземление на ящик "+box.id);
        }

        void RideLift()
        {
            walk.Move(zero,40,jump:true);
            walk.Move(zero,1);
            walk.Move(zero,39,jump:true);
            walk.Move(zero,35);
            walk.Move(right,120,193);
            walk.Move(zero,25);
            Press("nio:5,0:LXF9WQO27L2bJ49E");
            walk.Move(left,120,189.7f);
            walk.Move(zero,80,drop:true);
            walk.Move(right,160,196.6f);
            walk.Move(zero,30);
            walk.Move(right,55,jump:true);
            walk.Move(right,100,201.1f);
            walk.Move(zero,20);
            walk.Move(right,50,jump:true);
            walk.Move(right,120,206.7f);
            walk.Move(zero,145);
            walk.Move(left,280,193.5f);
            walk.Move(zero,40);
        }
    }
}
