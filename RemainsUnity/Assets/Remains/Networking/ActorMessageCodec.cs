using System.IO;
using System.Text;
using Mirror;
using Remains.Persistence;

namespace Remains.Networking
{
    // Full snapshots, inventories and long combat histories can exceed the 16-bit string limit.
    public static class ActorMessageCodec
    {
        private static readonly UTF8Encoding Utf8=new(false,true);
        private static void Put(NetworkWriter writer,string value)
        {
            var bytes=value==null?null:Utf8.GetBytes(value);
            // Keep frequent position updates allocation-equivalent. Long combat logs
            // and resyncs can exceed the reliable message limit even as byte arrays.
            bool packed=bytes is {Length:>=128*1024};
            writer.WriteBool(packed);
            writer.WriteBytesAndSize(packed?JoinCharacter.Pack(bytes):bytes);
        }
        private static string Get(NetworkReader reader)
        {
            bool packed=reader.ReadBool();
            var bytes=reader.ReadBytesAndSize();
            if(packed && bytes==null)throw new InvalidDataException("Нет упакованной части персонажа.");
            return packed?JoinCharacter.Decode(bytes):bytes==null?null:Utf8.GetString(bytes);
        }

        public static void WriteActorMessage(this NetworkWriter writer,ActorMessage message)
        {
            writer.WriteString(message.actor);
            writer.WriteUInt(message.sequence);
            Put(writer,message.json);
            if(message.json!=null) return;
            if(message.cold==null || message.cold.Length!=ActorText.Cold.Count)
                throw new InvalidDataException($"Неверное число частей персонажа {message.actor}.");
            writer.WriteUInt(message.baseSequence);
            writer.WriteBool(message.appendAttacks);
            writer.WriteBool(message.appendExplosions);
            Put(writer,message.template);
            foreach(string part in message.cold) Put(writer,part);
        }

        public static ActorMessage ReadActorMessage(this NetworkReader reader)
        {
            var message=new ActorMessage {actor=reader.ReadString(),sequence=reader.ReadUInt(),json=Get(reader)};
            if(message.json!=null) return message;
            message.baseSequence=reader.ReadUInt();
            message.appendAttacks=reader.ReadBool();
            message.appendExplosions=reader.ReadBool();
            message.template=Get(reader);
            message.cold=new string[ActorText.Cold.Count];
            for(int i=0;i<message.cold.Length;i++) message.cold[i]=Get(reader);
            return message;
        }
    }
}
