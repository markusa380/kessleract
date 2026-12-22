using UnityEngine;

namespace Kessleract {
    public class RadarPreviewSettings {
        private const string NodeName = "RADAR_PREVIEW";

        public bool Enabled = true;
        public int Resolution = 50;
        public float MarginFraction = 0.1f;
        public float MinimumReturn = 0.3f;
        public float MaximumReturn = 0.9f;
        public float NoiseMean = 0.15f;
        public float BloomStrength = 0.6f;
        public float BloomSigmaPixels = 3f;
        public float ScanlineBrightness = 0.75f;

        public int ClampedResolution => Mathf.Clamp(Resolution, 8, 256);
        public float ClampedMarginFraction => Mathf.Clamp(MarginFraction, 0, 0.45f);
        public float ClampedBloomStrength => Mathf.Clamp01(BloomStrength);
        public float ClampedBloomSigmaPixels => Mathf.Max(BloomSigmaPixels, 0.1f);

        public void Load(ConfigNode parent) {
            var node = parent.GetNode(NodeName);
            if (node == null) {
                return;
            }
            node.TryGetValue(nameof(Enabled), ref Enabled);
            node.TryGetValue(nameof(Resolution), ref Resolution);
            node.TryGetValue(nameof(MarginFraction), ref MarginFraction);
            node.TryGetValue(nameof(MinimumReturn), ref MinimumReturn);
            node.TryGetValue(nameof(MaximumReturn), ref MaximumReturn);
            node.TryGetValue(nameof(NoiseMean), ref NoiseMean);
            node.TryGetValue(nameof(BloomStrength), ref BloomStrength);
            node.TryGetValue(nameof(BloomSigmaPixels), ref BloomSigmaPixels);
            node.TryGetValue(nameof(ScanlineBrightness), ref ScanlineBrightness);
        }

        public void Save(ConfigNode parent) {
            var node = parent.AddNode(NodeName);
            node.AddValue(nameof(Enabled), Enabled);
            node.AddValue(nameof(Resolution), Resolution);
            node.AddValue(nameof(MarginFraction), MarginFraction);
            node.AddValue(nameof(MinimumReturn), MinimumReturn);
            node.AddValue(nameof(MaximumReturn), MaximumReturn);
            node.AddValue(nameof(NoiseMean), NoiseMean);
            node.AddValue(nameof(BloomStrength), BloomStrength);
            node.AddValue(nameof(BloomSigmaPixels), BloomSigmaPixels);
            node.AddValue(nameof(ScanlineBrightness), ScanlineBrightness);
        }
    }
}
