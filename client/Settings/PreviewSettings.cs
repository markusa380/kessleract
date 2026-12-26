using System;

namespace Kessleract {
    public class PreviewSettings : SettingGroup {
        public readonly Setting<bool> Enabled;
        public readonly ChoiceSetting<PreviewStyle> Style;
        public readonly NumberSetting<float> RefreshIntervalSeconds;
        public readonly NumberSetting<int> MaximumResolution;
        public readonly NumberSetting<float> MaximumResolutionDistanceKilometers;
        public readonly NumberSetting<int> MinimumResolution;
        public readonly NumberSetting<float> MinimumResolutionDistanceKilometers;
        public readonly NumberSetting<float> ReferenceFrameSizeMeters;
        public readonly NumberSetting<float> MarginFraction;
        public readonly NumberSetting<float> MinimumBrightness;
        public readonly NumberSetting<float> MaximumBrightness;
        public readonly NumberSetting<float> NoiseMean;
        public readonly NumberSetting<float> BloomStrength;
        public readonly NumberSetting<float> BloomSigmaPixels;
        public readonly NumberSetting<float> ScanlineBrightness;

        public PreviewSettings() : base("Preview", nodeName: "RADAR_PREVIEW") {
            Enabled = Define(
                key: "Enabled",
                title: "Show preview",
                defaultValue: true,
                description: "Shows an image of an abandoned vessel when you click it in the map view during a flight."
            );
            Style = DefineChoice(
                key: "Style",
                title: "Style",
                defaultValue: PreviewStyle.Radar,
                description: "Radar shows the shape of the vessel in green. Optical Monochrome and Optical Color show the real textures of its parts, lit by the sun, in shades of gray or in color. All other settings apply to each style."
            );
            RefreshIntervalSeconds = DefineNumber(
                key: "RefreshIntervalSeconds",
                title: "Refresh interval (s)",
                defaultValue: 1f,
                minimum: 0.1f,
                description: "Seconds between two updates of the image while it is open."
            );
            MaximumResolution = DefineNumber(
                key: "MaximumResolution",
                title: "Max resolution (px)",
                defaultValue: 200,
                minimum: 8,
                maximum: 256,
                lowerBound: () => MinimumResolution,
                description: "Width and height of the image for vessels that are close."
            );
            MaximumResolutionDistanceKilometers = DefineNumber(
                key: "MaximumResolutionDistanceKilometers",
                title: "Max resolution up to (km)",
                defaultValue: 300f,
                minimum: 1f,
                upperBound: () => MinimumResolutionDistanceKilometers,
                description: "Up to this distance, the image has the max resolution. Beyond it, the resolution gradually decreases. Applies to vessels of the reference width, while larger ones keep a high resolution for longer."
            );
            MinimumResolution = DefineNumber(
                key: "MinimumResolution",
                title: "Min resolution (px)",
                defaultValue: 20,
                minimum: 8,
                maximum: 256,
                upperBound: () => MaximumResolution,
                description: "Width and height of the image for vessels that are very far away."
            );
            MinimumResolutionDistanceKilometers = DefineNumber(
                key: "MinimumResolutionDistanceKilometers",
                title: "Min resolution from (km)",
                defaultValue: 100000f,
                minimum: 1f,
                lowerBound: () => MaximumResolutionDistanceKilometers,
                description: "From this distance on, the image has the min resolution. Applies to vessels of the reference width, while larger ones reach it farther away."
            );
            ReferenceFrameSizeMeters = DefineNumber(
                key: "ReferenceFrameSizeMeters",
                title: "Reference width (m)",
                defaultValue: 10f,
                minimum: 0.1f,
                description: "The width of the area shown in the image that the two resolution distances apply to. If the image shows an area twice as wide, the vessel is treated as if it was half as far away."
            );
            MarginFraction = DefineNumber(
                key: "MarginFraction",
                title: "Margin",
                defaultValue: 0.1f,
                minimum: 0f,
                maximum: 0.45f,
                description: "Empty space on each side of the vessel, as a fraction of the width of the image."
            );
            MinimumBrightness = DefineNumber(
                key: "MinimumReturn",
                title: "Min brightness",
                defaultValue: 0.3f,
                minimum: 0f,
                maximum: 1f,
                upperBound: () => MaximumBrightness,
                description: "Brightness of surfaces that are seen edge-on, or that are in shadow in the optical styles, from 0 for black to 1 for full brightness."
            );
            MaximumBrightness = DefineNumber(
                key: "MaximumReturn",
                title: "Max brightness",
                defaultValue: 0.9f,
                minimum: 0f,
                maximum: 1f,
                lowerBound: () => MinimumBrightness,
                description: "Brightness of surfaces that directly face the active vessel, or the sun in the optical styles, from 0 for black to 1 for full brightness."
            );
            NoiseMean = DefineNumber(
                key: "NoiseMean",
                title: "Noise",
                defaultValue: 0.15f,
                minimum: 0f,
                maximum: 1f,
                description: "Average brightness of the random noise that is added to the image. At 0, there is no noise."
            );
            BloomStrength = DefineNumber(
                key: "BloomStrength",
                title: "Bloom strength",
                defaultValue: 0.6f,
                minimum: 0f,
                maximum: 1f,
                description: "Share of the light of each pixel that is spread to the pixels around it. At 0, there is no glow."
            );
            BloomSigmaPixels = DefineNumber(
                key: "BloomSigmaPixels",
                title: "Bloom radius (px)",
                defaultValue: 3f,
                minimum: 0.1f,
                maximum: 20f,
                description: "How far the glow of bright pixels spreads, as the standard deviation in pixels. High values take longer to render."
            );
            ScanlineBrightness = DefineNumber(
                key: "ScanlineBrightness",
                title: "Scanline brightness",
                defaultValue: 0.75f,
                minimum: 0f,
                maximum: 1f,
                description: "Brightness of every second line compared to the others. At 1, there are no visible scanlines."
            );
        }

        public int ResolutionAt(double distanceMeters) {
            return ResolutionAt(distanceMeters, ReferenceFrameSizeMeters);
        }

        // Each doubling of the distance reduces the resolution by the same factor.
        // Only the apparent size matters, so a frame twice as large is treated as if it was half as far away.
        public int ResolutionAt(double distanceMeters, float frameSizeMeters) {
            var apparentDistanceMeters = distanceMeters * ReferenceFrameSizeMeters / frameSizeMeters;
            var near = MaximumResolutionDistanceKilometers.Value;
            var far = MinimumResolutionDistanceKilometers.Value;
            var distance = apparentDistanceMeters / 1000;
            var remoteness = distance <= near ? 0 : distance >= far ? 1 : Math.Log(distance / near) / Math.Log(far / near);
            return (int)Math.Round(MaximumResolution * Math.Pow((double)MinimumResolution / MaximumResolution, remoteness));
        }
    }
}
