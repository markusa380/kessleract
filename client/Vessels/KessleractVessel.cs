namespace Kessleract {
    // KSP attaches this to every vessel and saves it with the vessel
    public class KessleractVessel : VesselModule {
        public const string HashKey = "hash";
        private const string BodyIdKey = "bodyId";

        public int? Hash { get; private set; }

        // The ID the server uses for the body the vessel was uploaded from. Missing for vessels saved by older versions
        public int? BodyId { get; private set; }

        public bool IsAbandoned => Hash.HasValue;

        public static KessleractVessel Of(Vessel vessel) {
            return vessel.FindVesselModuleImplementing<KessleractVessel>();
        }

        public static string VesselName(int hash) {
            var value = unchecked((uint)hash);
            var letters = value / 1000 % (26 * 26);
            return $"Derelict {(char)('A' + letters / 26)}{(char)('A' + letters % 26)}-{value % 1000:000}";
        }

        public static void LoadAbandoned(ProtoVessel protoVessel, int hash, int bodyId) {
            protoVessel.Load(HighLogic.CurrentGame.flightState);
            var kessleractVessel = Of(protoVessel.vesselRef);
            kessleractVessel.Hash = hash;
            kessleractVessel.BodyId = bodyId;
            GameEvents.onNewVesselCreated.Fire(protoVessel.vesselRef);
        }

        public void MakeOwned() {
            if (!IsAbandoned) {
                return;
            }
            Log.Info($"Taking ownership over {Vessel.vesselName} ({Hash})");
            Hash = null;
            BodyId = null;
            Vessel.DiscoveryInfo.SetLevel(DiscoveryLevels.Owned);
        }

        // KSP does not support nullable fields
        protected override void OnLoad(ConfigNode node) {
            Hash = LoadInt(node, HashKey);
            BodyId = LoadInt(node, BodyIdKey);
        }

        protected override void OnSave(ConfigNode node) {
            SaveInt(node, HashKey, Hash);
            SaveInt(node, BodyIdKey, BodyId);
        }

        private static int? LoadInt(ConfigNode node, string key) {
            return node.HasValue(key) ? int.Parse(node.GetValue(key)) : (int?)null;
        }

        private static void SaveInt(ConfigNode node, string key, int? value) {
            if (value.HasValue) {
                node.AddValue(key, value.Value);
            }
        }
    }
}
