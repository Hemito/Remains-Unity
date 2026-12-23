using System;
using UnityEngine;

namespace Remains.Domain
{
    // Travel is measured along the launch axis so a saved flight can resume from the same point. The caller supplies current contacts; no damage, networking or rendering.
    public sealed class LinearProjectilePath
    {
        public Vector2 Origin {get;}
        private readonly Vector2 initialDirection;
        internal GuidedCourse Course {get;set;}
        internal PhoenixFlame? Flame {get;set;}
        public Vector2 Direction=>Course?.Direction??initialDirection;
        public float Speed {get;}
        public float Range {get;}
        public float Traveled {get;private set;}
        public float StepEnd {get;private set;}
        public bool Finished {get;private set;}
        private readonly float gravity,acceleration;
        // AIR increments velocity before each 30 Hz tick. The half-tick offset
        // matches those positions without making motion depend on render FPS.
        private double InitialRate=>Speed+acceleration/60d;
        private double RateAt(float distance)=>Math.Sqrt(InitialRate*InitialRate+2d*acceleration*distance);
        private double TimeAt(float distance)=>acceleration==0?distance/(double)Speed:2d*distance/(InitialRate+RateAt(distance));
        public float Elapsed=>(float)TimeAt(Traveled);
        public Vector2 Position=>PositionAt(Traveled);
        public Vector2 PositionAt(float distance)
        {
            if(Course!=null)return Course.At(distance);
            if(Flame is {} flame)return Origin+flame.Offset(initialDirection,Speed,distance);
            Vector2 point=Origin+Direction*distance;
            if(gravity==0)return point;
            float t=(float)TimeAt(distance);
            return point+Vector2.down*(.5f*gravity*t*t);
        }
        public LinearProjectilePath(Vector2 origin,Vector2 direction,float speed,float range,float traveled=0,bool finished=false,float gravity=0,float acceleration=0)
        {
            double magnitude=Math.Sqrt((double)direction.x*direction.x+(double)direction.y*direction.y);
            if(!float.IsFinite(acceleration) || acceleration<0 || !float.IsFinite(gravity) || gravity<0 || !Finite(origin) || !Finite(direction) || magnitude<=0 ||
                !float.IsFinite(speed) || speed<=0 || !float.IsFinite(range) || range<=0 ||
                !float.IsFinite(traveled) || traveled<0 || traveled>range)
                throw new ArgumentException("Некорректные параметры прямолинейного полёта.");
            this.acceleration=acceleration;this.gravity=gravity;Origin=origin;initialDirection=new Vector2((float)(direction.x/magnitude),(float)(direction.y/magnitude));Speed=speed;Range=range;Traveled=traveled;
            Finished=finished || traveled==range;
            if(!Finite(PositionAt(range))) throw new ArgumentException("Конец траектории выходит за допустимый диапазон координат.");
        }
        public ProjectileStep Advance(float dt,Func<Vector2,Vector2,float?> firstContact,Vector2? target=null)
        {
            if(!float.IsFinite(dt) || dt<0) throw new ArgumentOutOfRangeException(nameof(dt),"Шаг полёта должен быть конечным и неотрицательным.");
            if(firstContact==null) throw new ArgumentNullException(nameof(firstContact));
            var start=Position;
            if(Finished || dt==0) return new ProjectileStep(start,start,false,false,0);
            if(Course!=null || Flame.HasValue)
            {
                // In guided or flame flight the distance counter is the lifetime clock at launch speed.
                // Keep one contact segment per turn, even on a long render frame.
                float begin=Traveled;
                float until=Mathf.Min(Range,Traveled+dt*Speed);
                if(Course!=null)until=Course.SnapTick(Traveled,until);
                while(Traveled<until)
                {
                    StepEnd=Mathf.Min(until,Flame is {} flame?flame.Next(Traveled,Speed):Course.Prepare(Traveled,target));
                    var part=firstContact(Position,PositionAt(StepEnd));
                    if(part.HasValue)
                    {
                        if(!float.IsFinite(part.Value) || part.Value<0 || part.Value>1)
                            throw new InvalidOperationException("Неверная доля контакта управляемого снаряда.");
                        Traveled=Mathf.Lerp(Traveled,StepEnd,part.Value);
                        Finished=true;
                        return new ProjectileStep(start,Position,true,true,(Traveled-begin)/Speed);
                    }
                    Traveled=StepEnd;
                }
                Finished=Traveled>=Range;
                return new ProjectileStep(start,Position,true,false,(Traveled-begin)/Speed);
            }
            double rate=acceleration==0?Speed:RateAt(Traveled)+.5d*acceleration*dt;
            float distance=(float)Math.Min(rate*dt,Range-Traveled);
            StepEnd=Mathf.Min(Range,Traveled+distance);
            var end=PositionAt(StepEnd);
            float? fraction=firstContact(start,end);
            if(fraction.HasValue && (!float.IsFinite(fraction.Value) || fraction.Value<0 || fraction.Value>1))
                throw new InvalidOperationException($"Некорректная доля контакта снаряда: fraction={fraction}.");
            float passed=distance*(fraction??1);
            float duration=acceleration==0?passed/Speed:(float)(2d*passed/(RateAt(Traveled)+RateAt(Traveled+passed)));
            Traveled=Mathf.Min(Range,Traveled+passed);
            Finished=fraction.HasValue || Traveled>=Range;
            return new ProjectileStep(start,Position,true,fraction.HasValue,duration);
        }
        private static bool Finite(Vector2 value)=>float.IsFinite(value.x) && float.IsFinite(value.y);
    }
    public readonly struct ProjectileStep
    {
        public readonly Vector2 start,end;
        public readonly bool advanced,contact;
        public readonly float duration;
        public ProjectileStep(Vector2 start,Vector2 end,bool advanced,bool contact,float duration)
        {this.start=start;this.end=end;this.advanced=advanced;this.contact=contact;this.duration=duration;}
    }
}
