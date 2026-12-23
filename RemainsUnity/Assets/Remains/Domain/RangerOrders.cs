namespace Remains.Domain
{
    // GameData.vendor_sr. The confiscated suit is fitted on the next supply cycle.
    internal static class RangerOrders
    {
        public const string Vendor="vendor_sr",Level="src",Suit="enclArmor";
        public const string Offer="vendor_sr_quest1",Report="vendor_sr_quest2",Pickup="vendor_sr_quest3";

        public static bool CanCollect(CampaignState state)=>state!=null && state.enclaveArmorReady &&
            state.completed.Contains(Suit) && !state.conversations.Contains(Pickup);
    }
}
