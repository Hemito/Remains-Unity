using System;
using System.IO;
using Newtonsoft.Json;
using Remains.Domain;

namespace Remains.Persistence
{
    // Only after strict RecoverySnapshot validation. A tick replaces changed records with the
    // host's literal JSON. The full baseline needs the same treatment for *unchanged* records:
    // decimal -> double -> JSON can round motionSentAt differently on a receiving player.
    internal static class ReceivedTickParts
    {
        internal static SnapshotPartCache.PartSet[] Read(WorldState canonical,string json)
        {
            var names=WorldTickLists.Names;
            var sets=new SnapshotPartCache.PartSet[names.Length];
            using var reader=new JsonTextReader(new StringReader(json)) {DateParseHandling=DateParseHandling.None,MaxDepth=128};
            int line=1,offset=0;
            int End()
            {
                while(line<reader.LineNumber)
                {
                    while(offset<json.Length && json[offset]!='\n' && json[offset]!='\r')offset++;
                    if(offset>=json.Length)throw new InvalidDataException("Нет строки снимка "+reader.LineNumber);
                    if(json[offset++]=='\r' && offset<json.Length && json[offset]=='\n')offset++;
                    line++;
                }
                return offset+reader.LinePosition;
            }

            while(reader.Read())
            {
                if(reader.TokenType!=JsonToken.PropertyName || reader.Depth!=1)continue;
                int index=Array.IndexOf(names,(string)reader.Value);
                if(index<0){reader.Skip();continue;}
                string name=names[index];
                if(sets[index]!=null || !reader.Read() || reader.TokenType!=JsonToken.StartArray)
                    throw new InvalidDataException("Неверный список в основе тиков: "+name);
                var records=WorldTickLists.List(canonical,index);
                var keys=new string[records.Count];
                var values=new string[keys.Length];
                int slot=0;
                while(reader.Read() && reader.TokenType!=JsonToken.EndArray)
                {
                    if(slot>=records.Count || reader.TokenType is not (JsonToken.StartObject or JsonToken.Null))
                        throw new InvalidDataException($"Неверная запись в основе тиков: {name}[{slot}].");
                    int start=End()-(reader.TokenType==JsonToken.Null?4:1);
                    reader.Skip();
                    keys[slot]=WorldTickLists.Key(name,records[slot],slot);
                    values[slot]=json.Substring(start,End()-start);
                    slot++;
                }
                if(slot!=records.Count || reader.TokenType!=JsonToken.EndArray)
                    throw new InvalidDataException($"Размер списка {name} в основе тиков: {slot}, ожидалось {records.Count}.");
                sets[index]=new SnapshotPartCache.PartSet(name,keys,values);
            }
            for(int i=0;i<names.Length;i++)
                if(sets[i]==null)throw new InvalidDataException("В основе тиков нет списка "+names[i]);
            return sets;
        }
    }
}
