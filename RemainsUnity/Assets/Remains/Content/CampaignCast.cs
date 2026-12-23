using System.Collections.Generic;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Content
{
    // One authored sprite per source visual. Dialogue areas and visuals share
    // FactoryPlacedObject.Position, including the mirror and rear-room offset.
    internal sealed class CampaignCast
    {
        public const string Folder="Presentation/CampaignCast/";
        public static SpriteRenderer Portrait(string id)
        {
            if(!CampaignCatalog.Load().cast.TryGetValue(id,out string visual))return null;
            return GameAssets.Load<SpriteRenderer>(Folder+visual);
        }
        private readonly List<(GameObject actor,string dialogue)> conditional=new();
        private readonly List<(GameObject actor,string npc)> village=new();
        private readonly Dictionary<string,CaptiveView> cages=new();
        internal SpriteRenderer Captive(string id)=>cages.TryGetValue(id,out var cage)?cage.Picture:null;
        private readonly AudioClip opening;
        private int readCount=-1,freedCount=-1;
        private readonly SurfaceEncounter rescue;
        private Transform calamity;
        private SpriteRenderer observer;
        private readonly ObserverRoute route;
        private bool departing;
        private GameObject mentor;
        private Vector2 localAir,localGround;
        private bool landed;

        internal static string VendorAt(FactoryPlacedObject point,string level)=>
            point.Source.Type=="remains:obj:vendor" && point.Source.Params.TryGetValue("npc",out var id) &&
            level!=null && CraftingStation.VendorLevel(id)==level?id:null;

        public static bool IsVendor(FactoryPlacedObject point,string level)=>
            VendorAt(point,level)!=null || level==CampRooms.Bar && point.Source.Type=="remains:obj:vendor" &&
            point.Source.Params.TryGetValue("npc",out string id) && id is CampRooms.Bartender or CampRooms.Cook;

        public CampaignCast(FactoryLevelRoot root,CampaignState state)
        {
            rescue=root.Rescue;
            route=root.Observer;
            if(root.Prepared.Level==CampaignCaptives.Level)
            {
                const string key="Original/Room/OfficeOpenings/Audio/metal_door_open";
                opening=GameAssets.Load<AudioClip>(key);
                if(opening==null)Debug.LogWarning($"Нет звука открытия клеток {key}, уровень {root.Prepared.Level}.");
            }
            foreach(var point in root.Objects)
                if(point.Source.Type=="remains:obj:npc" || IsVendor(point,root.Prepared.Level))
                    Place(point,root.RoomInstance(point.Room),root.Offset(point.Room));
                else if(point.Source.Type==ZebraType)
                {
                    var model=Zebra(point);
                    var actor=Object.Instantiate(model,root.RoomInstance(point.Room),false);
                    actor.name=point.Id;
                    actor.transform.localPosition=point.Position-root.Offset(point.Room);
                    actor.flipX=(point.Source.Params.TryGetValue("turn",out var side) && side=="-1")^point.Room.Cell.Mirror;
                }
                else if(root.Prepared.Level==CampaignCaptives.Level && point.Source.Type=="remains:obj:captive")
                {
                    var args=point.Source.Params;
                    string key="captive-"+args["tr"]+"-"+(args.TryGetValue("sr",out var style)?style:"0");
                    var prefab=GameAssets.Load<CaptiveView>(CaptiveView.Folder+key);
                    if(prefab==null)throw new System.InvalidOperationException($"Нет клетки {key} для {point.Id}.");
                    var cage=Object.Instantiate(prefab,root.RoomInstance(point.Room),false);
                    cage.name=point.Id;
                    cage.transform.localPosition=point.Position-root.Offset(point.Room);
                    cage.Face((args.TryGetValue("turn",out var side) && side=="-1")^point.Room.Cell.Mirror);
                    cages.Add(point.Id,cage);
                }
            Refresh(state);
        }
        // UnitPonPon is an invulnerable resident. The tr frame belongs to the unit, not the room variant.
        internal const string ZebraType="remains:obj:zebpon";
        internal static SpriteRenderer Zebra(FactoryPlacedObject point)
        {
            if(!point.Source.Params.TryGetValue("tr",out var tr) || !int.TryParse(tr,out int frame) || frame is <1 or >7)
                throw new System.FormatException($"Неизвестный вид зебры {point.Id}, tr={tr}.");
            var model=GameAssets.Load<SpriteRenderer>(Folder+"ZebraResident"+frame);
            if(!model || !model.sprite)throw new System.InvalidOperationException($"Нет изображения зебры {point.Id}, tr={frame}.");
            return model;
        }

        internal void Descend(SurfaceRescue state,double now)
        {
            if(calamity!=null)
                calamity.localPosition=Vector2.MoveTowards(localAir,localGround,state.Fall(now));
        }
        internal void Fly(ObserverDeparture flight,double now)
        {
            if(observer==null)return;
            observer.flipX=!route.Mirrored;
            observer.transform.localPosition=route.Position(flight,now);
        }
        internal void Invalidate()=>readCount=-1;
        public void Refresh(CampaignState state,GameplayAudio audio=null)
        {
            int freed=state.freedCaptives?.Count??0;
            if(readCount<0 || freedCount!=freed)
            {
                foreach(var cage in cages)
                {
                    bool free=state.freedCaptives?.Contains(cage.Key)==true;
                    if(readCount>=0 && free && !cage.Value.Opened && opening!=null)
                        audio?.PlayContact(opening,CampaignCaptives.Level,cage.Value.transform.position,1);
                    cage.Value.Refresh(free,readCount<0);
                }
                freedCount=freed;
            }
            bool onGround=state.rescue?.landed==true;
            if(readCount==state.conversations.Count && landed==onGround && departing==(state.departure!=null))return;
            departing=state.departure!=null;
            if(observer!=null && !departing)
            {
                observer.transform.localPosition=route.Dock;
                observer.flipX=route.Mirrored;
            }
            landed=onGround;
            if(calamity!=null)
                calamity.localPosition=onGround || state.conversations.Contains("dialCalam2")?localGround:localAir;
            if(mentor!=null)mentor.SetActive(!PiConversations.AfterBattle(state));
            readCount=state.conversations.Count;
            foreach(var (actor,npc) in village)
                actor.SetActive(ZebraEncounter.Visible(state,npc));
            foreach(var (actor,dialogue) in conditional)
                actor.SetActive(state.conversations.Contains(dialogue));
        }
        private void Place(FactoryPlacedObject point,Transform room,Vector2 offset)
        {
            var args=point.Source.Params;
            if(!args.TryGetValue("npc",out string id) || Portrait(id) is not {sprite:not null} prefab)
            {
                Debug.LogWarning($"Кампания, комната {point.Room.Template.Template}, объект {point.Id}, нет изображения собеседника «{id}».");
                return;
            }
            var actor=UnityEngine.Object.Instantiate(prefab,room,false);
            actor.name=point.Id;
            actor.transform.localPosition=point.Position-offset;
            if(id==ObserverDeparture.Npc && route!=null)observer=actor;
            if(id=="mentor")mentor=actor.gameObject;
            if(id is ZebraEncounter.Guide or "askari2" or "calam3" or "observer")
                village.Add((actor.gameObject,id));
            if(point.Source.Id=="surfCalam")
            {
                // surfStory moves Calamity to (40,7) before revealing him.
                calamity=actor.transform;
                localAir=rescue.Air-offset;
                localGround=rescue.Ground-offset;
                calamity.localPosition=localAir;
                conditional.Add((actor.gameObject,"dialCalam1"));
            }
            else if(args.TryGetValue("trig",out string trigger) && trigger=="soviet")
                conditional.Add((actor.gameObject,"vendor_armor_help2"));
            else if(args.ContainsKey("trig") || args.ContainsKey("invis"))
            {
                Debug.LogWarning($"Кампания, комната {point.Room.Template.Template}, объект {point.Id}, неизвестное условие показа «{trigger}».");
                actor.gameObject.SetActive(false);
            }
            actor.flipX=(args.TryGetValue("turn",out var side) && side=="-1")^point.Room.Cell.Mirror;
        }
    }
}
