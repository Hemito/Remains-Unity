using System;
using UnityEngine;

namespace Remains.Content
{
    public sealed class ShieldFrames : ScriptableObject
    {
        [SerializeField,InspectorName("Кадры поля")] private Sprite[] frames;
        public int Count=>frames?.Length??0;
        public Sprite this[int index]=>frames[index];
        public void Validate(int count)
        {
            if(Count!=count)throw new InvalidOperationException($"Щит {name}, получено {Count} кадров, требуется {count}.");
            for(int i=0;i<Count;i++)if(!frames[i])throw new InvalidOperationException($"Щит {name}, пропущен кадр {i+1}.");
        }
    }
}
