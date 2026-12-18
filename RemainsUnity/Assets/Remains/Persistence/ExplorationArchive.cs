using System;
using System.IO;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Remains.Domain;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Debug=UnityEngine.Debug;

namespace Remains.Persistence
{
    // Private to the character. Never part of a replicated world or character.json.
    public sealed class ExplorationArchive
    {
        public const int Blocks=20, Words=10, Count=Blocks*Blocks*Words;
        const uint Version=0x314d4552; // REM1
        const uint MapVersion=0x3150414D; // MAP1
        public const int MapSide=32;
        readonly string directory;
        readonly Task<List<string>> parents;
        // Only accessed by the serialized worker queue.
        readonly Dictionary<string,List<string>> history=new(StringComparer.Ordinal);
        readonly Dictionary<string,byte[]> digests=new(StringComparer.Ordinal);
        Task work=Task.CompletedTask;

        public ExplorationArchive(string profile,string character,string world,string branch,IReadOnlyList<WorldAncestor> ancestors=null)
        {
            if(string.IsNullOrWhiteSpace(profile) || string.IsNullOrWhiteSpace(character) ||
               string.IsNullOrWhiteSpace(world) || string.IsNullOrWhiteSpace(branch))
                throw new ArgumentException($"Память: отсутствует профиль или идентификатор {character}/{world}/{branch}.");
            var root=Path.Combine(SavePath.Absolute(profile),"Memory");
            directory=Path.Combine(root,Key(character,world,branch));
            // Snapshot IDs now. The server may continue the mutable world again.
            var lineage=new string[ancestors?.Count??0];
            for(int i=0;i<lineage.Length;i++)lineage[i]=ancestors[lineage.Length-i-1].branchId;
            parents=Task.Run(()=>
            {
                var paths=new List<string>();
                foreach(string id in lineage)
                {
                    if(id==branch)continue;
                    string path=Path.Combine(root,Key(character,world,id));
                    if(Directory.Exists(path))paths.Add(path);
                }
                return paths;
            });
            work=parents;
        }

        static string Key(params string[] values)
        {
            using var stream=new MemoryStream();
            using(var writer=new BinaryWriter(stream,Encoding.UTF8,true))
                foreach(string value in values)writer.Write(value);
            using var hash=SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(stream.ToArray()),0,16).Replace("-","");
        }

        public string Level(string id)=>Path.Combine(directory,Key(id));

        // A continuation writes only its own pages. Old sessions can already have
        // partial pages in several ancestors, so merge observed samples, not files.
        List<string> History(string level)
        {
            if(history.TryGetValue(level,out var entries))return entries;
            entries=new List<string>{level};
            foreach(string parent in parents.GetAwaiter().GetResult())
            {
                string path=Path.Combine(parent,Path.GetFileName(level));
                if(Directory.Exists(path))entries.Add(path);
            }
            history.Add(level,entries);
            return entries;
        }

        public Task<uint[]> Load(string level,int x,int y)
            =>LoadPages<uint[]>(level,$"{x}_{y}.mem",(data,path)=>
            {
                var bytes=Read(path,Version,Count*sizeof(uint),out var digest);
                if(bytes.Length==ExplorationSnapshot.Bytes)
                {
                    var pixels=ExplorationSnapshot.Decode(bytes);
                    if(data!=null)throw new InvalidDataException("После REM2 обнаружена запись старой версии REM1.");
                    digests[Path.Combine(level,$"{x}_{y}.mem")]=digest;
                    return pixels;
                }
                var source=new uint[Count];Buffer.BlockCopy(bytes,0,source,0,bytes.Length);
                if(data==null)return source;
                for(int at=0;at<Count;at+=Words)
                {
                    uint missing=source[at]&~data[at]&65535;
                    if(missing==0)continue;
                    if(data[at]==0){Array.Copy(source,at,data,at,Words);continue;}
                    // No single source has the fingerprint of this combined block.
                    // Keep the coarse colors until it is observed again.
                    data[at]|=missing;data[at+1]=0;
                    for(int i=0;i<16;i++)
                    {
                        if((missing&(1u<<i))==0)continue;
                        int index=at+2+i/2;uint mask=65535u<<(16*(i%2));
                        data[index]=(data[index]&~mask)|(source[index]&mask);
                    }
                }
                return data;
            },page=>page.Length==ExplorationSnapshot.Pixels);

        public Task<byte[]> LoadMap(string level,int x,int y,byte maxTile)
            =>LoadPages<byte[]>(level,$"{x}_{y}.map",(data,path)=>
            {
                var bytes=Read(path,MapVersion,MapSide*MapSide,out _);
                foreach(byte tile in bytes)if(tile>maxTile)throw new InvalidDataException($"Неизвестный тип клетки карты {tile}.");
                if(data==null)return bytes;
                for(int i=0;i<bytes.Length;i++)if(data[i]==0)data[i]=bytes[i];
                return data;
            });

        Task<T> LoadPages<T>(string level,string name,Func<T,string,T> merge,Func<T,bool> complete=null) where T:class
        {
            var read=work.ContinueWith(_=>
            {
                T data=null;
                foreach(string folder in History(level))
                {
                    string path=Path.Combine(folder,name);
                    try
                    {
                        if(!File.Exists(path))continue;
                        data=merge(data,path);
                        // REM2 includes the inherited pixels. Only REM1 and MAP1 need older fragments.
                        if(complete!=null && complete(data))break;
                    }
                    catch(Exception error)
                    {
                        Debug.LogWarning($"Не удалось прочитать память участка {path}. Загрузка более старых данных остановлена. {error.Message}");
                        break;
                    }
                }
                return data;
            },TaskScheduler.Default);
            work=read;
            return read;
        }

        // The GPU callback supplies a private copy. Only the single writer uses the byte buffer.
        readonly ConcurrentQueue<uint[]> free=new();
        byte[] scratch;
        internal const int BatchSize=4;
        internal uint[] RentSnapshot()=>free.TryDequeue(out var page)?page:new uint[ExplorationSnapshot.Pixels];

        internal void StoreSnapshot(string level,int x,int y,uint[] pixels)
            =>QueueWrite(Path.Combine(level,$"{x}_{y}.mem"),ExplorationSnapshot.Version,()=>
            {
                try{return ExplorationSnapshot.Encode(pixels,scratch??=new byte[ExplorationSnapshot.Bytes]);}
                finally{if(free.Count<BatchSize)free.Enqueue(pixels);}
            });

        // Retained for compatibility tests with saves made before REM2.
        public void Store(string level,int x,int y,uint[] data)
            =>QueueWrite(Path.Combine(level,$"{x}_{y}.mem"),Version,()=>
            {
                if(data.Length!=Count)throw new InvalidDataException($"Размер данных памяти {data.Length} вместо {Count}.");
                for(int i=0;i<Count;i+=Words)
                    if(data[i]!=0)
                    {
                        var bytes=new byte[Count*sizeof(uint)];
                        Buffer.BlockCopy(data,0,bytes,0,bytes.Length);
                        return bytes;
                    }
                return null;
            });

        public void StoreMap(string level,int x,int y,byte[] snapshot)
        {
            if(snapshot.Length!=MapSide*MapSide)throw new ArgumentException($"Размер участка карты {snapshot.Length}.");
            QueueWrite(Path.Combine(level,$"{x}_{y}.map"),MapVersion,()=>snapshot);
        }

        void QueueWrite(string path,uint version,Func<byte[]> snapshot)
        {
            work=work.ContinueWith(_=>
            {
                try
                {
                    var bytes=snapshot();
                    if(bytes==null)return;
                    using var hash=SHA256.Create();
                    var digest=hash.ComputeHash(bytes);
                    if(version==ExplorationSnapshot.Version && digests.TryGetValue(path,out var last) &&
                        CryptographicOperations.FixedTimeEquals(last,digest))return;
                    Write(path,version,bytes,digest);
                    if(version==ExplorationSnapshot.Version)digests[path]=digest;
                }
                catch(Exception error){Debug.LogWarning($"Не удалось сохранить память участка {path}. {error.Message}");}
            },TaskScheduler.Default);
        }

        public void Flush()=>work.GetAwaiter().GetResult();

        static byte[] Read(string path,uint version,int size,out byte[] digest)
        {
            using var file=File.OpenRead(path);
            using var reader=new BinaryReader(file);
            uint format=reader.ReadUInt32();
            if(version==Version && format==ExplorationSnapshot.Version)size=ExplorationSnapshot.Bytes;
            else if(format!=version)throw new InvalidDataException($"Неизвестный формат памяти {format:X8}.");
            digest=reader.ReadBytes(32);
            var bytes=new byte[size];
            using var input=new DeflateStream(file,CompressionMode.Decompress);
            for(int offset=0;offset<bytes.Length;)
            {
                int n=input.Read(bytes,offset,bytes.Length-offset);
                if(n==0)throw new InvalidDataException("Неполные данные участка.");
                offset+=n;
            }
            using var hash=SHA256.Create();
            if(input.ReadByte()!=-1 || !CryptographicOperations.FixedTimeEquals(digest,hash.ComputeHash(bytes)))
                throw new InvalidDataException("Нарушена целостность памяти.");
            return bytes;
        }

        static void Write(string path,uint version,byte[] bytes,byte[] digest)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    using var writer=new BinaryWriter(file);
                    writer.Write(version);writer.Write(digest);
                    using var compressed=new DeflateStream(file,CompressionLevel.Fastest);
                    compressed.Write(bytes,0,bytes.Length);
                }
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
}
