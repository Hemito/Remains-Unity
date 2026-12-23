using System;

namespace Remains.Presentation
{
    // Local presentation only. Selection never grants sight or changes a character's memory tier.
    public sealed class MemoryAppearance
    {
        public const string Picture="remains:memory:picture";
        public const string Sketch="remains:memory:sketch";
        public bool IsSketch {get;private set;}
        public string Id=>IsSketch?Sketch:Picture;
        public event Action Changed;

        public void Select(string id)
        {
            bool sketch=id switch
            {
                Picture=>false,
                Sketch=>true,
                _=>throw new ArgumentException($"Неизвестный стиль памяти «{id}».",nameof(id))
            };
            if(IsSketch==sketch) return;
            IsSketch=sketch;
            Changed?.Invoke();
        }
    }
}
