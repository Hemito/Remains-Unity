using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // One deterministic decision per authored point. Furniture keeps its own ID and inventory.
    internal static class TransmitterPlacement
    {
        internal const string Source="remains:obj:transm";
        internal const string PatchKey="campaign:transmitter";

        // vkhod has an inline script. Resolve its reciprocal show/off links once, before sampling the area.
        internal static string IntroTarget(FactoryLevelRoot root,FactoryPlacedObject area)
        {
            static XElement[] Actions(FactoryPlacedObject point)
            {
                var entries=point.Source.Extra?.Items;
                if(entries==null)throw new FormatException("Нет сценария передатчика "+point.Id);
                return entries.Select(e=>XElement.Parse(e.Text)).Where(e=>e.Name=="scr")
                    .SelectMany(e=>e.Elements("s")).ToArray();
            }

            var steps=Actions(area);
            var expected=new[]{"control off","dial","show","dial","show","dial","control on"};
            if(!steps.Select(step=>(string)step.Attribute("act")).SequenceEqual(expected) ||
                steps[4].Attribute("targ")!=null || CampaignCatalog.Load().Length(Transmitter.Intro)!=3)
                throw new FormatException("Изменилась последовательность показа передатчика "+area.Id);
            for(int i=0;i<3;i++)
                if((string)steps[1+2*i].Attribute("val")!=Transmitter.Intro || (int?)steps[1+2*i].Attribute("n")!=i)
                    throw new FormatException($"Изменилась реплика {i} зоны {area.Id}.");
            string target=(string)steps[2].Attribute("targ");
            var device=root.Objects.SingleOrDefault(p=>p.Room==area.Room && p.Source.Id==target);
            if(device==null || device.Source.Type!=Source || !device.Source.Params.ContainsKey("on") ||
                !Actions(device).Any(s=>(string)s.Attribute("act")=="off" && (string)s.Attribute("targ")==area.Source.Id))
                throw new FormatException($"Не согласованы показ и отключение передатчика {target} зоны {area.Id}.");
            return device.Id;
        }

        internal static void Install(FactoryLevelRoot root,FactoryPlacedObject point,CreatureCatalog catalog,
            Dictionary<string,List<string>> additions)
        {
            bool shelf=point.Source.Type!=Source;
            if(!shelf)root.HideObjectArtwork(point);
            string level=root.Prepared.Level;
            string local=point.Id.Substring(level.Length+1)+(shelf?":transmitter":"");
            bool random=WorldFactories.BaseRegion(WorldFactories.ParentLevel(level))=="canter";
            if(random && !point.Source.Params.ContainsKey("on") &&
                FactoryRandomEncounters.VariantRandom(root,"transmitter|"+local)()<.5)return;

            var map=root.Prepared.Grid.Level;
            Vector2 origin=point.Position+Vector2.up*.02f;
            int facing=1;
            string type=Transmitter.Standing;
            if(shelf)
            {
                if(point.Physical==null)throw new InvalidOperationException($"Нет физической опоры передатчика {point.Id}.");
                var shape=point.Physical.Definition.CreateDefinition();
                if(!shape.hasPhysicalBody || shape.width<.8f)return;
                var support=point.Physical.Read(root.Authoring);
                origin=new Vector2(support.x,support.y+shape.height+.02f);
                if(!Clear(map,origin))return;
            }
            else type=Mount(map,ref origin,out facing);

            var actor=catalog.Require(type);
            var node=new GameObject("Передатчик "+point.Id);
            node.transform.SetParent(root.transform,false);
            node.transform.localPosition=origin;
            var marker=node.AddComponent<RoomActorPlacement>();
            marker.Configure(local,type,facing,false,null);
            marker.SetSpawn(actor.spawn);
            if(!additions.TryGetValue(PatchKey,out var ids))additions.Add(PatchKey,ids=new List<string>());
            ids.Add(local);
        }

        static bool Solid(RoomFile map,int x,int y)
        {
            if(x<0 || y<0 || x>=map.Width || y>=map.Height)return false;
            int row=map.Height-1-y;
            bool Has(string layer)=>map.Layers.TryGetValue(layer,out var rows) && rows[row][x]!=RoomFile.Empty;
            return Has(RoomLayers.Solid) || Has(RoomLayers.Platform) || Has(RoomLayers.Stairs);
        }

        internal static bool Clear(RoomFile map,Vector2 feet)
        {
            float cell=(float)map.Cell;
            for(int x=Mathf.FloorToInt((feet.x-.3f)/cell);x<=Mathf.FloorToInt((feet.x+.3f)/cell);x++)
            for(int y=Mathf.FloorToInt(feet.y/cell);y<=Mathf.FloorToInt((feet.y+.4f)/cell);y++)
                if(Solid(map,x,y))return false;
            return true;
        }

        // UnitTransmitter.putLoc checks the floor before testing ceiling, left and right.
        internal static string Mount(RoomFile map,ref Vector2 feet,out int facing)
        {
            float cell=(float)map.Cell;
            int x=Mathf.FloorToInt(feet.x/cell), y=Mathf.FloorToInt((feet.y+.2f)/cell);
            facing=1;
            if(Solid(map,x,y-1))return Transmitter.Standing;
            if(Solid(map,x,y+1))
            {
                feet.y+=.2f;
                return Transmitter.Ceiling;
            }
            if(Solid(map,x-1,y))feet.x-=.08f;
            else if(Solid(map,x+1,y)){feet.x+=.08f;facing=-1;}
            else return Transmitter.Standing;
            return Transmitter.Wall;
        }
    }
}
