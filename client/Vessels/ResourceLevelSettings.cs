namespace Kessleract {
    public class ResourceLevelSettings {
        private const string NodeName = "RESOURCE_LEVELS";

        public bool DepletionEnabled = true;
        public double AverageVesselLevelPercent = 10;
        public double VesselLevelSkew = 1;
        public double PartVariationPercent = 100;
        public double PartVariationWavelengthPercent = 50;

        public double ClampedVesselLevelSkew => UtilMath.Clamp(VesselLevelSkew, 0, 10);

        public void Load(ConfigNode parent) {
            var node = parent.GetNode(NodeName);
            if (node == null) {
                return;
            }
            node.TryGetValue(nameof(DepletionEnabled), ref DepletionEnabled);
            node.TryGetValue(nameof(AverageVesselLevelPercent), ref AverageVesselLevelPercent);
            node.TryGetValue(nameof(VesselLevelSkew), ref VesselLevelSkew);
            node.TryGetValue(nameof(PartVariationPercent), ref PartVariationPercent);
            node.TryGetValue(nameof(PartVariationWavelengthPercent), ref PartVariationWavelengthPercent);
        }

        public void Save(ConfigNode parent) {
            var node = parent.AddNode(NodeName);
            node.AddValue(nameof(DepletionEnabled), DepletionEnabled);
            node.AddValue(nameof(AverageVesselLevelPercent), AverageVesselLevelPercent);
            node.AddValue(nameof(VesselLevelSkew), VesselLevelSkew);
            node.AddValue(nameof(PartVariationPercent), PartVariationPercent);
            node.AddValue(nameof(PartVariationWavelengthPercent), PartVariationWavelengthPercent);
        }
    }
}
