namespace Remains.Content
{
    internal static class EnclaveFieldControl
    {
        public static bool Code(FactoryPlacedObject point)=>point.Room.Template.Template=="remains:encl:komnata3" &&
            point.Source.Type=="remains:obj:knop4" && point.Source.Params.TryGetValue("allact",out var action) && action=="swap";

        public static bool Target(FactoryPlacedObject point)=>point.Room.Template.Template=="remains:encl:ayorka_gruz" &&
            point.Source.Type=="remains:obj:knop2" && point.Source.Params.TryGetValue("allact",out var action) && action=="open";

        public static bool Field(FactoryPlacedObject point)=>point.Source.Type=="remains:obj:enclpole" &&
            point.Room.Template.Template is "remains:encl:komnata3" or "remains:encl:ayorka_gruz" && point.Source.Params.ContainsKey("allid");

        public static bool RemoteOnly(FactoryPlacedObject point)=>Field(point) &&
            point.Source.Params.TryGetValue("locktip",out var mode) && mode=="0";
    }
}
