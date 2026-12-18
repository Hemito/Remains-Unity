using System;
using System.IO;

namespace Remains.Persistence
{
    // One complete 16 m page. Preserve every observed texel and its silhouette, including
    // partially explored legacy pages. Delta-filter separate channels before Deflate.
    internal static class ExplorationSnapshot
    {
        public const int Density=40,Side=16*Density,Pixels=Side*Side,Bytes=Pixels*4;
        public const uint Version=0x324d4552; // REM2
        public static byte[] Encode(uint[] page,byte[] bytes)
        {
            if(page.Length!=Pixels)throw new InvalidDataException($"Неверный размер снимка памяти: {page.Length}.");
            int first=0;
            while(first<Pixels && (page[first]>>24)<160)first++;
            if(first==Pixels)return null; // Nothing observed since loading this page.
            if(bytes.Length!=Bytes)throw new InvalidDataException($"Размер буфера памяти: {bytes.Length} байт.");
            int prevG=0,prevR=0,prevB=0;
            for(int i=0;i<Pixels;i++)
            {
                uint pixel=page[i];
                int alpha=(int)(pixel>>24);
                // Fresh and restored samples with the same shape must compare equal.
                if(alpha>=160)alpha-=96;
                int g=(int)(pixel>>8)&255;
                int r=((int)pixel&255)-g,b=((int)(pixel>>16)&255)-g;
                unchecked
                {
                    bytes[i]=(byte)(g-prevG);
                    bytes[i+Pixels]=(byte)(r-prevR);
                    bytes[i+2*Pixels]=(byte)(b-prevB);
                    bytes[i+3*Pixels]=(byte)alpha;
                }
                prevG=g;prevR=r;prevB=b;
            }
            return bytes;
        }

        public static uint[] Decode(byte[] bytes)
        {
            if(bytes.Length!=Bytes)throw new InvalidDataException($"Размер снимка памяти: {bytes.Length} байт.");
            var pixels=new uint[Pixels];
            int g=0,r=0,b=0;
            for(int i=0;i<Pixels;i++)
            {
                g+=bytes[i];r+=bytes[i+Pixels];b+=bytes[i+2*Pixels];
                uint alpha=bytes[i+3*Pixels];
                if(alpha==0)continue;
                if(alpha!=32 && (alpha<64 || alpha>144))
                    throw new InvalidDataException($"Неизвестный код видимости {alpha} в пикселе {i}.");
                pixels[i]=(alpha<<24)|(uint)(((b+g)&255)<<16 | (g&255)<<8 | ((r+g)&255));
            }
            return pixels;
        }
    }
}
