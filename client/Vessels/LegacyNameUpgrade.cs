using System;
using SaveUpgradePipeline;

namespace Kessleract {
    // Older versions stored the hash of an abandoned vessel in its name. KSP runs this on a save before loading it
    // KSP refuses to load craft files if a script does not apply to them
    [UpgradeModule(LoadContext.SFS | LoadContext.Craft, sfsNodeUrl = "GAME/FLIGHTSTATE/VESSEL")]
    public class LegacyNameUpgrade : UpgradeScript {
        private const string LegacyPrefix = "Abandoned Vessel ";

        public override string Name => "Kessleract vessel names";
        public override string Description => "Moves the hash of abandoned vessels from their name to their vessel module";
        public override Version EarliestCompatibleVersion => new Version(1, 0, 0);
        // KSP sets the version of upgraded files to this
        public override Version TargetVersion => new Version(Versioning.version_major, Versioning.version_minor, Versioning.Revision);

        // The versions refer to KSP, but the save format of this mod does not depend on it
        protected override TestResult VersionTest(Version version) {
            return TestResult.Upgradeable;
        }

        public override TestResult OnTest(ConfigNode vessel, LoadContext loadContext, ref string nodeName) {
            if (loadContext == LoadContext.Craft) {
                return TestResult.Pass;
            }
            nodeName = vessel.GetValue("name");
            return TryParseHash(nodeName, out _) ? TestResult.Upgradeable : TestResult.Pass;
        }

        public override void OnUpgrade(ConfigNode vessel, LoadContext loadContext, ConfigNode parentNode) {
            TryParseHash(vessel.GetValue("name"), out var hash);
            vessel.SetValue("name", FromProtobuf.AbandonedVesselName);
            if (!IsOwned(vessel)) {
                vessel.GetNode("VESSELMODULES").AddNode(nameof(KessleractVessel)).AddValue(nameof(KessleractVessel.hash), hash);
            }
        }

        private static bool TryParseHash(string name, out int hash) {
            hash = KessleractVessel.NoHash;
            return name.StartsWith(LegacyPrefix) && int.TryParse(name.Substring(LegacyPrefix.Length), out hash);
        }

        private static bool IsOwned(ConfigNode vessel) {
            return vessel.GetNode("DISCOVERY").GetValue("state") == ((int)DiscoveryLevels.Owned).ToString();
        }
    }
}
