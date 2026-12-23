namespace Remains.Domain
{
    // Four related types. UnitBloat loads the same parent even when XML lacks parent=.
    public static class BloatFamily
    {
        public static bool Vanishes(string id)=>id is "bloat5" or "bloat6" || Royal(id);
        public static bool Royal(string id)=>id is "bloat7" or "bloat8" or "bloat9" or "bloat10";
    }
}
