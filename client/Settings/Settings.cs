using System.Collections.Generic;

namespace Kessleract {
    public class Settings {
        public readonly GeneralSettings General = new GeneralSettings();
        public readonly OrbitalVesselSettings OrbitalVessels = new OrbitalVesselSettings();
        public readonly LandedVesselSettings LandedVessels = new LandedVesselSettings();
        public readonly DiscoverySettings Discovery = new DiscoverySettings();
        public readonly ResourceLevelSettings ResourceLevels = new ResourceLevelSettings();
        public readonly LootSettings Loot = new LootSettings();
        public readonly RadarPreviewSettings RadarPreview = new RadarPreviewSettings();

        public IEnumerable<SettingGroup> Groups => new SettingGroup[] {
            General, OrbitalVessels, LandedVessels, Discovery, ResourceLevels, Loot, RadarPreview
        };
    }
}
