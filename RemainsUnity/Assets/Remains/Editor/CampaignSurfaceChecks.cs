using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignSurfaceChecks
    {
        public static CampaignState Run(WorldState source,ActorState player,TravelPoint exit)
        {
            using var route=new CampaignWalk(source,player);
            var right=Vector2.right;
            var up=Vector2.up;
            void RunRight(int frames,float stop=float.NaN)=>route.Move(right,frames,stop,sprint:true);
            void Jump(int frames,bool run=true)=>route.Move(right,frames,jump:true,sprint:run);
            void ClimbOver()
            {
                Jump(39,false);
                route.Move(right,1);
                Jump(55,false);
            }
            RunRight(640,60);
            Jump(39);
            route.Move(right,2);
            Jump(57);
            RunRight(190);
            Jump(36);
            RunRight(3);
            Jump(37);
            RunRight(140);
            route.Open("surf:2,0:pmJcru6qMvgQ2SYw");
            RunRight(194);
            route.Open("surf:2,0:tDWRoBTwu6N5qLai");
            RunRight(120);
            route.Open("surf:2,0:SsbGCStw0kE20XIb");
            RunRight(210);
            route.Open("surf:3,0:INNeEoXwzpU7abSU");
            RunRight(147);
            route.Move(Vector2.left,6);
            route.Move(up,124);
            route.Open("surf:3,0:3eemGa72M28ttejM");
            route.Move(up,100);
            Jump(96,false);
            RunRight(260);
            ClimbOver();
            RunRight(114);
            route.Open("surf:4,0:fgIe33D54qwp08dM",true);
            RunRight(147);
            route.Open("surf:4,0:t4UnU4MuppVdNOmv",true);
            RunRight(370);
            ClimbOver();
            RunRight(272);
            ClimbOver();
            RunRight(160,236);
            Jump(76);
            RunRight(12);
            Jump(45);
            route.Move(right,2);
            Jump(84);
            RunRight(264);
            Jump(86,false);
            route.Open("surf:7,0:H3n0wVGdsmB5NeuW");
            RunRight(194);
            route.Open("surf:7,0:HMdiEeCnzgbeS2QO");
            RunRight(231);
            route.Open("surf:8,0:gKiyp4Vz5ll60ZYy");
            RunRight(340);
            Jump(85);
            RunRight(246);
            Jump(84,false);
            RunRight(105,357);
            Jump(80,false);
            route.Move(Vector2.zero,20);
            route.Check(Mathf.Abs(route.walker.y-44)<.01f,"Опора на большом ящике");
            route.Move(up,39,jump:true);
            route.Move(Vector2.zero,1);
            Jump(58);
            RunRight(200,389.6f);
            route.Check(Mathf.Abs(route.walker.y-48)<.01f,"Крыша у шахты");
            Jump(39);
            RunRight(2);
            Jump(76);
            route.Check(route.walker.x>401.6f && Mathf.Abs(route.walker.y-48)<.01f,"За шахтой");
            RunRight(260);
            Jump(85);
            RunRight(232);
            Jump(100);
            RunRight(100);
            RunRight(199,453);
            route.Finish("dialCalam1");
            var rescue=SurfaceRescueChecks.Fight(route);
            RunRight(140,466);
            Jump(87);
            RunRight(190,479.8f);
            Jump(49);
            RunRight(60,rescue.Ground.x);
            route.Move(Vector2.zero,48);
            var panel=FactoryContentSources.Security(route.world,"surf").Panel(rescue.Id);
            route.Check(panel.BeginConversation(route.world,route.walker,route.room),"Разговор после посадки "+rescue.Ground);
            route.Check(CampaignProgress.Finish(route.world.campaign,"surf","dialCalam2",CampaignCatalog.Load(),out _),
                "Вторая беседа с Каламити");
            route.Move(Vector2.left,130,480,sprint:true);
            route.Move(Vector2.left,87,jump:true,sprint:true);
            route.Move(Vector2.left,230,464,sprint:true);
            route.CheckExit(exit);
            Debug.Log("CampaignSurfaceChecks PASS "+route.walker.Position);
            return route.world.campaign;
        }
    }
}
