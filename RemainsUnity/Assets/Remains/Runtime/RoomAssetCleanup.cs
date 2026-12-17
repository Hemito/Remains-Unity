using System;
using System.Collections;
using UnityEngine;

namespace Remains.Runtime
{
    // Room-owned resources have already been released. Only the global unused-asset scan is batched.
    public sealed class RoomAssetCleanup
    {
        private bool pending,pressure;
        private int version;
        public bool Running {get;private set;}

        public bool Request(bool lowMemory)
        {
            // A stop releases new objects, including when a previous scan is still running.
            if(!lowMemory)version++;
            else if(Running && !pending)return false;
            pending=true;
            pressure|=lowMemory;
            if(Running)return false;
            Running=true;
            return true;
        }

        public IEnumerator Drain(Func<bool> sessionActive,Func<bool,AsyncOperation> unload,Action<bool,double> finished)
        {
            try
            {
                while(pending)
                {
                    int stop=version;
                    // Destroy may release nested meshes and materials on the following frame.
                    yield return null;
                    yield return null;
                    if(version!=stop)continue;
                    bool urgent=pressure;
                    pending=pressure=false;
                    // A reconnect has priority. Its next SessionStopped will request a fresh scan.
                    if(!urgent && sessionActive())continue;
                    double start=Time.realtimeSinceStartupAsDouble;
                    yield return unload(urgent);
                    finished?.Invoke(urgent,Time.realtimeSinceStartupAsDouble-start);
                }
            }
            finally {Running=pending=pressure=false;}
        }
    }
}
