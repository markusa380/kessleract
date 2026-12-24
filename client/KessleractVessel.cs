namespace Kessleract {
    // KSP attaches this to every vessel and saves it with the vessel
    public class KessleractVessel : VesselModule {
        public const int NoHash = 0;

        [KSPField(isPersistant = true)]
        public int hash = NoHash;

        public bool IsAbandoned => hash != NoHash;

        public static KessleractVessel Of(Vessel vessel) {
            return vessel.FindVesselModuleImplementing<KessleractVessel>();
        }

        public static void LoadAbandoned(ProtoVessel protoVessel, int hash) {
            protoVessel.Load(HighLogic.CurrentGame.flightState);
            Of(protoVessel.vesselRef).hash = hash;
        }

        public void MakeOwned() {
            if (!IsAbandoned) {
                return;
            }
            Log.Info($"Taking ownership over {Vessel.vesselName} ({hash})");
            hash = NoHash;
            Vessel.DiscoveryInfo.SetLevel(DiscoveryLevels.Owned);
        }
    }
}
