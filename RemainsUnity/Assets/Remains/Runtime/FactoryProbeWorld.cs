using System;
using Remains.Content;
using Remains.Domain;

namespace Remains.Runtime
{
    // Shared explicit seed104 setup for isolated factory probes; ordinary games never call it.
    internal static class FactoryProbeWorld
    {
        public static void Prepare(PrototypeRuntime runtime)
        {
            if(runtime.Options.Role!="host")return;
            if(string.IsNullOrEmpty(runtime.Options.SaveDirectory))
                throw new InvalidOperationException("Фабричная проба требует отдельного каталога сохранений.");
            if(runtime.Session.Saves.SelectedSnapshot()!=null)return;
            var world=new WorldState {seed=104,mechanismVersion=1};
            FactoryPreparation.Create(world,GameAssets.Load<FactoryCatalogAsset>(FactoryCatalogAsset.ResourceKey),0);
            try
            {
                FactoryContentSources.Prepare(world,"factory:0");
                var source=RoomAuthoring.Load("factory:0",world);
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(source,"factory:0"));
                DoorContentInstaller.Apply(world,RoomDoorContent.Read(source,"factory:0"));
                runtime.Session.Saves.SaveWorld(world);
            }
            finally {FactoryContentSources.Clear();}
        }
    }
}
