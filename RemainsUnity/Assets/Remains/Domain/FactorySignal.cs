using System;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable]
    public sealed class FactorySignal : ExtensibleState
    {
        public string id,level;
        public float x,y;
        public double started;
        public Vector2 Position=>new(x,y);
        public int Pulse(double time)
        {
            double elapsed=time-started;
            return elapsed>=0 && elapsed<8?(int)elapsed:-1;
        }
    }
}
