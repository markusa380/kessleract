namespace Kessleract {
    // KSP attaches this to every vessel and saves it with the vessel
    public class KessleractVessel : VesselModule {
        public const string HashKey = "hash";

        public int? Hash { get; private set; }

        public bool IsAbandoned => Hash.HasValue;

        public static KessleractVessel Of(Vessel vessel) {
            return vessel.FindVesselModuleImplementing<KessleractVessel>();
        }

        public static string VesselName(int hash) {
            var value = unchecked((uint)hash);
            var letters = value / 1000 % (26 * 26);
            return $"Derelict {(char)('A' + letters / 26)}{(char)('A' + letters % 26)}-{value % 1000:000}";
        }

        public static void LoadAbandoned(ProtoVessel protoVessel, int hash) {
            protoVessel.Load(HighLogic.CurrentGame.flightState);
            Of(protoVessel.vesselRef).Hash = hash;
            GameEvents.onNewVesselCreated.Fire(protoVessel.vesselRef);
        }

        public void MakeOwned() {
            if (!IsAbandoned) {
                return;
            }
            Log.Info($"Taking ownership over {Vessel.vesselName} ({Hash})");
            Hash = null;
            Vessel.DiscoveryInfo.SetLevel(DiscoveryLevels.Owned);
        }

        // KSP does not support nullable fields
        protected override void OnLoad(ConfigNode node) {
            Hash = node.HasValue(HashKey) ? int.Parse(node.GetValue(HashKey)) : (int?)null;
        }

        protected override void OnSave(ConfigNode node) {
            if (Hash.HasValue) {
                node.AddValue(HashKey, Hash.Value);
            }
        }
    }
}
