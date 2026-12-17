using System;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Gameplay
{
    // One drag supplies short polylines. Each batch begins at the preceding end, unless the cursor left the wall.
    public sealed class PaintBrush
    {
        private string item;
        private InteractionAttempt context;
        private readonly int[] points=new int[PaintStroke.Limit*2];
        private int count;
        private bool wide,dirty,waitForRelease;
        private double sampleAt,sendAt;
        public bool Active=>item!=null;
        public static string FullNotice()=>GameLocalization.UiText("items.paint.full","В этом мире больше нет места для рисунков.",nameof(PaintBrush));

        public void Select(CoopSession session,string id)
        {
            if(Active && context.Current(session.World,session.LocalActor))Flush(session,false);
            if(item==id)id=null;
            Reset();
            if(id==null)return;
            item=id;
            context=new InteractionAttempt(session.World,session.LocalActor,0,0);
            waitForRelease=true;
            session.ShowNotice(GameLocalization.Text("unity/items/paint","Удерживайте ЛКМ, чтобы рисовать на фоне. Клавиша бега меняет толщину кисти. Выберите краску повторно, чтобы убрать кисть. Краска не расходуется.",nameof(PaintBrush)));
        }

        public void Reset()
        {
            item=null;count=0;dirty=false;waitForRelease=false;sampleAt=0;context=default;
        }

        private void Flush(CoopSession session,bool connect)
        {
            if(dirty)
            {
                var stroke=new int[count];
                Array.Copy(points,stroke,count);
                session.RequestPaint(item,wide,stroke);
                dirty=false;
            }
            if(connect && count>0)
            {
                points[0]=points[count-2];points[1]=points[count-1];count=2;
            }
            else count=0;
        }

        public void Step(CoopSession session,RoomLayout room,ref PlayerCommand command)
        {
            if(!Active)return;
            var actor=session.LocalActor;
            bool held=command.fire;
            command.fire=command.tossHeld=false;
            if(!context.Current(session.World,actor) || session.Travel.Pending || command.weapon!=null ||
                command.weaponItem!=null || command.sats || session.Sats.Active)
            {Reset();return;}
            if(!held)waitForRelease=false;
            if(!held || !command.hasAim || waitForRelease)
            {Flush(session,false);sampleAt=0;return;}
            double now=Time.unscaledTimeAsDouble;
            if(now<sampleAt)return;
            sampleAt=now+1.0/40;
            if(PaintPage.Full(session.World) || InventoryStacks.Find(actor,item) is not {} stack ||
                InventoryAvailability.Count(actor,stack)==0)
            {
                session.ShowNotice(PaintPage.Full(session.World)?FullNotice():
                    GameLocalization.UiText("source.ItemShortcutActions.8d5d334ceba75901","Предмет закончился или зарезервирован.",nameof(PaintBrush)));
                // Don't fire the underlying item until the button has been released.
                waitForRelease=true;dirty=false;count=0;return;
            }
            int x=Mathf.RoundToInt(command.aim.x*100),y=Mathf.RoundToInt(command.aim.y*100);
            if(count>0 && wide!=command.sprint)Flush(session,true);
            wide=command.sprint;
            if(count>0 && points[count-2]==x && points[count-1]==y)
            {if(dirty && now>=sendAt)Flush(session,true);return;}
            var cursor=new Vector2(x*.01f,y*.01f);
            if(!PaintPage.Visible(actor,room,cursor))
            {Flush(session,false);return;}
            if(count>0 && !PaintPage.Connected(room,PaintStroke.Point(points,count-2),cursor))Flush(session,false);
            if(!dirty)sendAt=now+.12;
            points[count++]=x;points[count++]=y;dirty=true;
            if(count==points.Length || now>=sendAt)Flush(session,true);
        }
    }
}
