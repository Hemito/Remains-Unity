using System.Runtime.CompilerServices;
using Mirror;
using Remains.Domain;
using UnityEngine;

namespace Remains.Networking
{
    public struct PaintRequest : NetworkMessage
    {
        public InteractionAttempt interaction;
        public string item;
        public int[] xy;
        public bool wide;
    }

    public sealed partial class CoopSession
    {
        private int paintSequence;
        private sealed class PaintBudget
        {
            private int last;
            private double tokens=10,time;
            public bool Accept(int sequence,double now)
            {
                if(sequence<=last)return false;
                last=sequence;
                tokens=System.Math.Min(10,tokens+(now-time)*12);
                time=now;
                if(tokens<1)return false;
                tokens--;
                return true;
            }
        }
        private readonly ConditionalWeakTable<NetworkConnectionToClient,PaintBudget> paintBudget=new();

        public void RequestPaint(string item,bool wide,int[] xy)
        {
            var actor=LocalActor;
            if(actor==null || !NetworkClient.isConnected || Travel.Pending || Pause.IsPaused(actor.level))return;
            SendToServer(new PaintRequest {interaction=new InteractionAttempt(World,actor,++paintSequence,0),
                item=item,wide=wide,xy=xy});
        }

        private void ReceivePaint(NetworkConnectionToClient connection,PaintRequest message)
        {
            var actor=ConnectedActor(connection);
            if(!message.interaction.Current(ServerWorld,actor) || Pause.IsServerPaused(actor.level) ||
                string.IsNullOrEmpty(message.item) || !PaintStroke.Valid(message.xy) ||
                !paintBudget.GetValue(connection,_=>new PaintBudget()).Accept(message.interaction.attempt,Time.unscaledTimeAsDouble))return;
            if(!PaintPage.TryDraw(ServerWorld,actor,CurrentServerInteractionRoom(actor.level),message.item,message.wide,message.xy))return;
            // The marked tail page is part of the next regular fast tick. No extra full-world or ownership pass.
            ServerWorld.revision++;
        }
    }
}
