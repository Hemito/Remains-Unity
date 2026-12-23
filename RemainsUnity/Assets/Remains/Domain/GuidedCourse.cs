using System;
using UnityEngine;

namespace Remains.Domain
{
    // SmartBullet.step runs once per AIR tick. Save the sampled bearing, not a series
    // of world positions. Peers reconstruct the same turns and the final blast centre.
    internal sealed class GuidedCourse
    {
        const int Frames=100;
        readonly ushort[] bearings=new ushort[Frames];
        readonly Vector2[] points=new Vector2[Frames+1];
        readonly float speed,acceleration,turn,range;
        int count;
        readonly bool bounded;
        readonly Vector2 launchImpulse;
        Vector2 direction,velocity;
        internal Vector2 Direction=>direction;
        internal float Speed=>speed+acceleration*count/30;
        internal static bool Guided(string weapon)=>weapon is "weapon:ttweap5:grade:0" or "weapon:ttweap6:grade:0";

        internal GuidedCourse(LinearProjectilePath path,string weapon,float acceleration,ushort[] saved,bool boundedGuidance)
        {
            if(!Guided(weapon) || acceleration<=0 || saved?.Length>Frames)
                throw new ArgumentException("Неверные параметры наведения "+weapon);
            points[0]=path.Origin;
            direction=path.Direction;
            bounded=boundedGuidance;
            velocity=direction*path.Speed;
            launchImpulse=direction*(acceleration/30);
            range=path.Range;speed=path.Speed;this.acceleration=acceleration;
            turn=(weapon=="weapon:ttweap5:grade:0"?5:4)*30f/50;
            if(saved!=null)foreach(ushort bearing in saved)Append(bearing);
            if(!Matches(path.Traveled,range,count))
                throw new ArgumentException($"Нет истории полёта {weapon}, путь {path.Traveled}/{range}, поворотов {count}.");
        }

        static float Boundary(float range,int tick)=>tick>=Frames?range:range*tick/Frames;
        internal static bool Matches(float distance,float range,int samples)=>samples>=0 && samples<=Frames &&
            distance<=Boundary(range,samples) && (samples==0 || distance>=Boundary(range,samples-1));

        // Round-off at the end of a 30 Hz tick must not sample the next target
        // before it moves. Do not rewind a restored fractional tick.
        internal float SnapTick(float from,float until)
        {
            if(!bounded)return until;
            float tick=until*Frames/range;
            int nearest=Mathf.RoundToInt(tick);
            if(Mathf.Abs(tick-nearest)>.0001f)return until;
            float boundary=Boundary(range,nearest);
            return boundary>from?boundary:until;
        }

        internal ushort[] Capture()
        {
            var saved=new ushort[count];
            Array.Copy(bearings,saved,count);
            return saved;
        }

        // Keep one ushort per tick. Full steering uses 15 bits of angle. Within one
        // steering step of the target the upper bit selects 8 angle + 7 length bits.
        ushort Sample(Vector2 delta)
        {
            float turns=Mathf.Atan2(delta.y,delta.x)/(2*Mathf.PI);
            float reach=turn/30;
            if(delta.sqrMagnitude>=reach*reach)return (ushort)(Mathf.RoundToInt(turns*32768)&32767);
            int length=Mathf.RoundToInt(127*delta.magnitude/reach);
            return (ushort)(0x8000 | (length<<8) | (Mathf.RoundToInt(turns*256)&255));
        }

        Vector2 Steering(ushort sample)
        {
            bool near=(sample&0x8000)!=0;
            float angle=near?(sample&255)*(2*Mathf.PI/256):sample*(2*Mathf.PI/32768);
            float strength=near?((sample>>8)&127)/127f:1;
            return new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(turn*strength);
        }

        void Append(ushort bearing)
        {
            if(bounded)
            {
                // Obj.norma limits magnitude without stretching short vectors. SmartBullet
                // steers first, then Bullet.step adds acceleration along the launch axis.
                bearings[count++]=bearing;
                velocity=Vector2.ClampMagnitude(velocity+Steering(bearing),Speed)+launchImpulse;
                if(velocity.sqrMagnitude>1e-8f)direction=velocity.normalized;
                points[count]=points[count-1]+velocity/30;
                return;
            }
            float angle=bearing*(2*Mathf.PI/65536);
            var toward=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
            direction=(direction*Speed+toward*turn).normalized;
            bearings[count++]=bearing;
            points[count]=points[count-1]+direction*(Speed/30);
        }

        internal float Prepare(float distance,Vector2? target)
        {
            if(distance>=Boundary(range,count) && count<Frames)
            {
                var delta=target.HasValue?target.Value-points[count]:direction;
                if(!bounded && delta.sqrMagnitude<1e-8f)delta=direction;
                Append(bounded?Sample(delta):unchecked((ushort)Mathf.RoundToInt(Mathf.Atan2(delta.y,delta.x)*(65536/(2*Mathf.PI)))));
            }
            return Boundary(range,count);
        }

        internal Vector2 At(float distance)
        {
            if(distance<=0)return points[0];
            int i=Math.Min(count-1,(int)(distance*Frames/range));
            if(i<0 || distance>Boundary(range,count))throw new InvalidOperationException("Вне рассчитанного участка наведения.");
            return Vector2.Lerp(points[i],points[i+1],Mathf.InverseLerp(Boundary(range,i),Boundary(range,i+1),distance));
        }
    }
}
