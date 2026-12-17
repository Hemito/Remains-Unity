using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Remains.Content;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Domain
{
    // Short, independently drawable polylines. Coordinates are in centimetres, with no camera or frame data.
    [Serializable] public sealed class PaintStroke : ExtensibleState
    {
        public const int Limit=8;
        public const float Reach=12f;
        public string level;
        public bool wide;
        public int rgb;
        public int[] xy;

        public static Vector2 Point(int[] coords,int index)=>new(coords[index]*.01f,coords[index+1]*.01f);
        public static bool Valid(int[] coords)
        {
            if(coords==null || coords.Length<2 || coords.Length>Limit*2 || coords.Length%2!=0)return false;
            for(int i=0;i<coords.Length;i+=2)
            {
                if(Math.Abs((long)coords[i])>10000000 || Math.Abs((long)coords[i+1])>10000000)return false;
                if(i>0 && (Point(coords,i)-Point(coords,i-2)).sqrMagnitude>Reach*Reach)return false;
            }
            return true;
        }
    }

    // Only the tail page is mutable. Its stable ordinal is also the order in which strokes overlap.
    [Serializable] public sealed class PaintPage : ExtensibleState
    {
        public const int Capacity=64,MaxPages=192;
        public string id;
        public List<PaintStroke> strokes=new();
        public static bool Full(WorldState world)=>world.paintPages.Count>=MaxPages &&
            world.paintPages[^1].strokes.Count>=Capacity;

        public static void Validate(PaintPage page,int index)
        {
            if(index<0 || index>=MaxPages || page==null || page.id!=index.ToString(CultureInfo.InvariantCulture) ||
                page.strokes==null || page.strokes.Count==0 || page.strokes.Count>Capacity)
                throw new InvalidDataException($"Некорректная страница рисунков, index={index}, id={page?.id}.");
            foreach(var stroke in page.strokes)
                if(stroke==null || string.IsNullOrWhiteSpace(stroke.level) || stroke.rgb<0 || stroke.rgb>0xffffff ||
                    !PaintStroke.Valid(stroke.xy))
                    throw new InvalidDataException($"Некорректный мазок на странице {page.id}, уровень {stroke?.level}.");
        }

        public static void ValidateWorld(WorldState world)
        {
            if(world.paintPages==null)throw new InvalidDataException($"Отсутствует список рисунков мира {world.worldId}.");
            for(int i=0;i<world.paintPages.Count;i++)
            {
                Validate(world.paintPages[i],i);
                if(i+1<world.paintPages.Count && world.paintPages[i].strokes.Count!=Capacity)
                    throw new InvalidDataException($"Незаполненная страница {i} внутри журнала рисунков мира {world.worldId}.");
            }
        }

        public static bool Visible(ActorState actor,RoomLayout room,Vector2 point)
        {
            Vector2 origin=actor.Position+Vector2.up*(Anatomy.Movement(actor).height*.75f);
            return point.x>=room.left && point.x<=room.right && point.y>=room.bottom && point.y<=room.top &&
                (point-origin).sqrMagnitude<=PaintStroke.Reach*PaintStroke.Reach && RoomVisibility.Clear(room,origin,point);
        }

        public static bool Connected(RoomLayout room,Vector2 start,Vector2 end)=>
            (start-end).sqrMagnitude<=PaintStroke.Reach*PaintStroke.Reach && RoomVisibility.Clear(room,start,end);

        public static bool TryDraw(WorldState world,ActorState actor,RoomLayout room,string item,bool wide,int[] xy)
        {
            if(world==null || room==null || actor is not {player:true,connected:true,down:false,health:>0} ||
                string.IsNullOrEmpty(item) || string.IsNullOrWhiteSpace(actor.level) || !PaintStroke.Valid(xy) || Full(world) ||
                actor.stunRemaining>0 || BedRest.Active(actor) || ActorHoldRules.Active(actor))return false;
            var stack=InventoryStacks.Find(actor,item);
            if(stack==null || InventoryAvailability.Count(actor,stack)<=0 || PaintPalette.Find(stack.definition) is not {} ink)return false;
            for(int i=0;i<xy.Length;i+=2)
            {
                var point=PaintStroke.Point(xy,i);
                if(!Visible(actor,room,point) || i>0 && !Connected(room,PaintStroke.Point(xy,i-2),point))return false;
            }

            var pages=world.paintPages;
            if(pages.Count==0 || pages[^1].strokes.Count==Capacity)
                pages.Add(new PaintPage {id=pages.Count.ToString(CultureInfo.InvariantCulture)});
            var page=pages[^1];
            page.strokes.Add(new PaintStroke {level=actor.level,rgb=ink.Rgb,wide=wide,xy=(int[])xy.Clone()});
            WorldChanges.Mark(world,page);
            return true;
        }
    }
}
