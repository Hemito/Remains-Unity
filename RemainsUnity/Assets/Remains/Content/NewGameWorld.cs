using Remains.Domain;
using System;
using System.Security.Cryptography;
using UnityEngine;

namespace Remains.Content
{
    public static class NewGameWorld
    {
        public const string FactoryDefinitionId=FactoryCatalogAsset.DefinitionId;
        public static WorldState Create()=>CreateRandom(WorldMode.FreePlay);
        public static WorldState CreateRandom(WorldMode mode)
        {
            // Only explicit creation chooses entropy. Loading/copying a WorldState never changes its saved seed.
            using var random=RandomNumberGenerator.Create();var bytes=new byte[4];random.GetBytes(bytes);
            return Create(BitConverter.ToInt32(bytes,0)&int.MaxValue,mode);
        }
        // Reproducible worlds/tools use an explicit seed, including the established seed104 fixture.
        public static WorldState Create(int seed)=>Create(seed,WorldMode.FreePlay);
        public static WorldState Create(int seed,WorldMode mode)
        {
            var world=new WorldState{seed=seed,campaign=mode switch
            {
                WorldMode.FreePlay=>null,
                WorldMode.OriginalStory=>new CampaignState{training=true,tutorialGears=0},
                WorldMode.StorySkipIntro=>new CampaignState(),
                _=>throw new ArgumentOutOfRangeException(nameof(mode))
            }};
            var catalog=GameAssets.Load<FactoryCatalogAsset>(FactoryCatalogAsset.ResourceKey)
                ??throw new InvalidOperationException("Новый мир: отсутствует каталог игрового завода.");
            FactoryPreparation.Create(world,catalog,0);
            if(world.campaign?.training==true)FactoryPreparation.CreateRegion(world,"begin");
            return world;
        }
    }
}
