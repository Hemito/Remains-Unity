using System;
using System.IO;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Remains.Editor
{
    public static class WeaponPoseChecks
    {
        public static void CheckPlayerAimBatch()
        {
            try
            {
                Anatomy.Load();WeaponCatalog.Load();
                HorizontalMotionChecks.CheckHeavyWeapons();
                Run();WeaponElevationChecks.Run();HoldingAreaChecks.Run();
                DoorDamageRequestChecks.Run();
                ValidatedStateCopyChecks.Run();
                UnityEditor.EditorApplication.Exit(0);
            }
            catch(Exception error) {Debug.LogException(error);UnityEditor.EditorApplication.Exit(1);}
        }

        public static void Run()
        {
            CheckTurnLimit();
            CheckObstacles();
            foreach(string weapon in new[]{"pistol","energy"})
            foreach(float angle in new[]{0f,90f,180f,270f})
            {
                var actor=new ActorState {weapon=weapon,climbing=true,weaponReach=1};
                Require(Vector2.Distance(WeaponPose.Mount(actor),WeaponPose.RangedAnchor(actor))<.0001f,"Лестница сохранила вынос из предыдущей стойки");
                var target=WeaponPose.RangedAnchor(actor)+new Vector2(Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad))*5;
                WeaponPose.Aim(actor,target);
                Require(actor.weaponReach==0 && Mathf.Abs(Vector3.Cross(target-WeaponPose.Muzzle(actor),WeaponPose.Direction(actor)).z)<.0001f,
                    "На лестнице точка крепления или направление дула неверны");
                var copy=actor.Copy();
                Require(Vector2.Distance(WeaponPose.Muzzle(copy),WeaponPose.Muzzle(actor))<.0001f,"Копия потеряла позу оружия на лестнице");
                actor.climbing=false;WeaponPose.Aim(actor,WeaponPose.RangedAnchor(actor)+Vector2.right*5);
                Require(actor.weaponReach>.5f,"Выход с лестницы оставил ограничение выноса");
            }
            foreach(string weapon in new[]{"pistol","energy"})
            foreach(float angle in new[]{0,45,90,135,180,225,270,315})
            foreach(float distance in new[]{1f,3f,20f})
            {
                var actor=new ActorState {weapon=weapon};
                var target=WeaponPose.RangedAnchor(actor)+new Vector2(Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad))*distance;
                WeaponPose.Aim(actor,target);
                var mount=WeaponPose.Mount(actor);var muzzle=WeaponPose.Muzzle(actor);var direction=WeaponPose.Direction(actor);
                float error=Mathf.Abs(Vector3.Cross(target-muzzle,direction).z);
                Require(error<.0001f && Vector2.Dot(target-muzzle,direction)>0,$"Луч ствола не проходит через курсор: weapon={weapon}, angle={angle}, distance={distance}, error={error}");
                Require(Vector2.Distance(mount,WeaponPose.RangedAnchor(actor))<=WeaponPose.AimRadius+.0001f,"Оружие вышло за радиус");
                Require(Mathf.Abs(mount.y-WeaponPose.RangedAnchor(actor).y)<.0001f,"Поворот ствола изменил высоту удержания");
                var copy=actor.Copy();
                Require(WeaponPose.Muzzle(copy)==muzzle,"Копия сетевого состояния меняет положение дула");
            }
            foreach(string weapon in new[]{"spear","crowbar"})
            foreach(float angle in new[]{0f,90,180,270})
            foreach(float distance in new[]{0f,.2f,.7f,10f})
            {
                var actor=new ActorState {weapon=weapon,weaponReach=1};
                var direction=new Vector2(Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad));
                var origin=WeaponPose.Origin(actor);
                WeaponPose.Aim(actor,origin+direction*distance);
                var tip=origin+WeaponPose.Direction(actor)*actor.weaponReach;
                var definition=WeaponCatalog.Get(weapon);
                Require(Mathf.Abs(definition.holdingArea.radius-2.8f)<.00001f,"Неверный вынос по WClub: "+weapon);
                var expected=origin+direction*Mathf.Min(distance,definition.holdingArea.radius);
                if(distance>definition.holdingArea.radius)
                {
                    var shift=direction*(definition.holdingArea.radius-definition.range);
                    foreach(float phase in new[]{0f,1f/6f,1f/3f,.5f,1f})
                    {
                        var local=WeaponPose.Tip(weapon,origin,direction,phase,definition.range);
                        var extended=WeaponPose.Tip(weapon,origin,direction,phase,actor.weaponReach);
                        Require(Vector2.Distance(extended,local+shift)<.0001f,$"Поза сбрасывает вынос при замахе {weapon}, фаза {phase}.");
                    }
                }
                Require(Vector2.Distance(tip,expected)<.0001f,$"Ближнее оружие не следует близкому курсору: {weapon}, {distance}, {angle}");
                var copy=actor.Copy();
                Require(Vector2.Distance(WeaponPose.Origin(copy)+WeaponPose.Direction(copy)*copy.weaponReach,tip)<.0001f,
                    "Копия состояния меняет положение ближнего оружия");
            }
            Debug.Log("Поза оружия: PASS — дуло, радиус, близкий курсор ближнего оружия и копирование состояния.");
        }

        private static void CheckTurnLimit()
        {
            int cases=0;
            foreach(string model in new[]{"glau1","glau","aglau","mlau"})
            foreach(int fps in new[]{30,60,144})
            foreach(bool trained in new[]{false,true})
            {
                string id=OriginalWeaponIds.Runtime(model,0);
                var actor=new ActorState {id="test-turn",player=true,weapon=id,weaponAngle=90,progression=new CharacterProgression()};
                if(trained) actor.progression.perks["bigsize"]=1;
                float speed=ProgressionCatalog.Original.WeaponAimDegreesPerSecond(actor.progression,id);
                foreach(var offset in new[]{new Vector2(5,0),new Vector2(-4,-2),new Vector2(-.5f,3),
                    new Vector2(.5f,-3),new Vector2(2,2),new Vector2(-5,0)})
                {
                    Vector2 target=WeaponPose.RangedAnchor(actor)+offset;
                    var expected=new ActorState {player=true,weapon=id};
                    WeaponPose.Aim(expected,target);
                    float remaining=Mathf.Abs(Mathf.DeltaAngle(actor.weaponAngle,expected.weaponAngle));
                    int steps=speed>0?Mathf.CeilToInt(remaining*fps/speed)+2:2;
                    for(int i=0;i<steps;i++)
                    {
                        float previous=actor.weaponAngle;
                        WeaponPose.Aim(actor,target,null,1f/fps);
                        float step=Mathf.Abs(Mathf.DeltaAngle(previous,actor.weaponAngle));
                        float next=Mathf.Abs(Mathf.DeltaAngle(actor.weaponAngle,expected.weaponAngle));
                        Require((speed<=0 || step<=speed/fps+.001f) && next<=remaining+.001f,
                            $"Поворот расходится с целью: {id}, {fps} Гц, цель={offset}, было={previous}, стало={actor.weaponAngle}, шаг={step}.");
                        remaining=next;
                    }
                    var pose=WeaponPose.SampleRanged(actor);
                    Require(remaining<.001f && Vector2.Dot(pose.Direction,(target-pose.Muzzle).normalized)>.99999f &&
                        Mathf.Abs(pose.Root.y-WeaponPose.RangedAnchor(actor).y)<.0001f,
                        $"Прицел не сошёлся: {id}, {fps} Гц, цель={offset}, остаток={remaining}.");
                    cases++;
                }
            }
            // The first pose crosses the wall and has to be solved a second time without reach.
            var blocked=new ActorState {player=true,weapon=OriginalWeaponIds.Runtime("glau1",0),weaponAngle=90};
            var wall=new RoomLayout {platforms=new[]{new RoomSurface {x=.8f,y=0,width=.1f,height=4}}};
            WeaponPose.Aim(blocked,WeaponPose.RangedAnchor(blocked)+Vector2.right*5,wall,1f/60);
            Require(blocked.weaponReach==0 && Mathf.Approximately(blocked.weaponAngle,86f),
                $"Повторный расчёт у стены потратил лишний шаг: {blocked.weaponAngle}, вынос={blocked.weaponReach}.");
            Debug.Log($"Поворот за курсором: PASS, {cases} сценариев и возврат у стены.");
        }

        private static void CheckObstacles()
        {
            foreach(string weapon in new[]{"pistol","energy"})
            foreach(float side in new[]{-1f,1f})
            {
                var actor=new ActorState {weapon=weapon,level="hub"};
                var target=WeaponPose.RangedAnchor(actor)+Vector2.right*side*5;
                var wall=new RoomSurface {x=side>0?.9f:-.91f,y=0,width=.01f,height=3};
                var room=new RoomLayout {platforms=new[]{wall}};
                WeaponPose.Aim(actor,target);
                Require(ShotObstacles.FirstContact(room,WeaponPose.RangedAnchor(actor),WeaponPose.Muzzle(actor)).HasValue,
                    "Проверочный ствол не пересекает стену");
                WeaponPose.Aim(actor,target,room);
                Require(actor.weaponReach==0 && !ShotObstacles.FirstContact(room,WeaponPose.RangedAnchor(actor),WeaponPose.Muzzle(actor)).HasValue,
                    "Удержание не убрано перед тонкой стеной");
                Require(Mathf.Abs(Vector3.Cross(target-WeaponPose.Muzzle(actor),WeaponPose.Direction(actor)).z)<.0001f,
                    "После возврата оружия луч не направлен на курсор");
                wall.shotsPassThrough=true;WeaponPose.Aim(actor,target,room);
                Require(actor.weaponReach>.5f,"Прозрачная для пуль поверхность убрала оружие");
                wall.shotsPassThrough=false;wall.x=side>0?.1f:-.11f;
                var victim=new ActorState {id="victim",player=true,connected=true,level="hub",x=side*5};
                NpcWeaponTestItems.Equip(actor,weapon);
                NpcAttackRules.Begin(actor,victim);
                Require(NpcWeaponTestItems.Finish(actor,victim,room)==null && !actor.attackBusy && actor.attackCooldown>0,
                    "NPC выстрелил через перекрытый ствол или не закончил атаку");
                room.platforms=Array.Empty<RoomSurface>();WeaponPose.Aim(actor,target,room);
                Require(actor.weaponReach>.5f,"Оружие не вернулось после освобождения пространства");
            }
        }

        public static void Render()=>Render(false);
        public static void RenderMelee()=>Render(true);
        public static void RenderSwing()=>Render(true,true);
        public static void RenderLadder()=>Render(false,false,true);
        public static void RenderRaised()=>Render(false,false,false,true);
        private static void Render(bool melee,bool motion=false,bool climbing=false,bool raised=false)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            Anatomy.Load();WeaponCatalog.Load();Run();PonyAnimationData.Load();PonyVisual.Prepare();
            var artwork=WeaponArtwork.Load();int index=0;
            foreach(string weapon in melee?new[]{"spear","crowbar"}:new[]{"pistol","energy"})
            foreach(float angle in new[]{0f,45,135,180})
            {
                var actor=new ActorState {id=weapon+angle,weapon=weapon,x=(index%4)*4,y=-(index/4)*3,pose=climbing?"climb":"idle",climbing=climbing,weaponLift=raised?WeaponRigs.RaiseHeight:0};
                float distance=!motion && melee && index%4<2 ? (index%4==0?.2f:.7f):4;
                var anchor=melee?WeaponPose.Origin(actor):WeaponPose.RangedAnchor(actor);
                float aimAngle=motion?0:angle;
                var aim=anchor+new Vector2(Mathf.Cos(aimAngle*Mathf.Deg2Rad),Mathf.Sin(aimAngle*Mathf.Deg2Rad))*distance;
                WeaponPose.Aim(actor,aim);
                if(motion)
                {
                    float progress=new[]{0f,1f/6,.5f,1f}[index%4];
                    var sweep=new MeleeSweep(weapon,anchor,WeaponPose.Direction(actor),actor.weaponReach);
                    sweep.Advance(anchor,sweep.Duration*progress,_=>{});
                    var delta=sweep.Tip-anchor;
                    actor.weaponReach=delta.magnitude;actor.weaponAngle=Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg;
                    var label=new GameObject("Фаза удара").AddComponent<TextMesh>();
                    label.text=$"{progress:P0}";label.fontSize=48;label.characterSize=.08f;
                    label.transform.position=new Vector3(actor.x-1,actor.y-.2f,-1);
                }
                var pony=new GameObject(actor.id).AddComponent<PonyVisual>();pony.Bind(actor);pony.DrawPose(0);
                var sprite=new GameObject("Оружие "+actor.id).AddComponent<SpriteRenderer>();
                SpriteArtworkMaterial.Apply(sprite,artwork[weapon]);sprite.sortingOrder=100;
                sprite.transform.position=melee?WeaponPose.Origin(actor)+WeaponPose.Direction(actor)*(actor.weaponReach-artwork[weapon].bounds.max.x):WeaponPose.Mount(actor);sprite.transform.rotation=Quaternion.Euler(0,0,actor.weaponAngle);sprite.flipY=WeaponPose.Flip(actor);
                var rig=WeaponRigs.Get(weapon);
                var visualMuzzle=(Vector2)sprite.transform.TransformPoint(melee?new Vector3(artwork[weapon].bounds.max.x,0,0):new Vector3(rig.muzzleX,sprite.flipY?-rig.muzzleY:rig.muzzleY,0));
                var expected=melee?WeaponPose.Origin(actor)+WeaponPose.Direction(actor)*actor.weaponReach:WeaponPose.Muzzle(actor);
                Require(Vector2.Distance(visualMuzzle,expected)<.0001f,"Конец картинки оружия отличается от игровой позы");
                var line=new GameObject("Направление из дула").AddComponent<LineRenderer>();
                line.material=new Material(Shader.Find("Sprites/Default"));line.positionCount=2;
                line.SetPosition(0,visualMuzzle);line.SetPosition(1,visualMuzzle+WeaponPose.Direction(actor)*.7f);
                line.startWidth=line.endWidth=.018f;line.startColor=line.endColor=Color.yellow;line.sortingOrder=120;
                index++;
            }
            UnityEngine.Rendering.SortingGroup.UpdateAllSortingGroups();
            var camera=new GameObject("Камера поз оружия").AddComponent<Camera>();camera.orthographic=true;
            camera.orthographicSize=4;camera.transform.position=new Vector3(6,-.3f,-10);camera.backgroundColor=new Color(.15f,.16f,.17f);
            var target=new RenderTexture(1920,960,24);target.Create();camera.targetTexture=target;
            var image=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
            try
            {
                camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();
                string path=Path.GetFullPath(Path.Combine(Application.dataPath,"../..", raised?".reference/tests/weapon-raised-poses.png":climbing?".reference/tests/weapon-ladder-poses.png":motion?".reference/tests/melee-swing-poses.png":melee?".reference/tests/melee-idle-poses.png":".reference/tests/weapon-poses.png"));
                Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllBytes(path,image.EncodeToPNG());
                Debug.Log("Кадр поз оружия: "+path);
            }
            finally {RenderTexture.active=null;camera.targetTexture=null;target.Release();UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(target);}
        }
        private static void Require(bool valid,string message)
        {if(!valid) throw new InvalidOperationException("Поза оружия: "+message);}
    }
}
