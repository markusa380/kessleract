namespace Kessleract {
    public class ResourceLevelSettings : SettingGroup {
        public readonly Setting<bool> DepletionEnabled;
        public readonly NumberSetting<double> AverageVesselLevelPercent;
        public readonly NumberSetting<double> VesselLevelSkew;
        public readonly NumberSetting<double> PartVariationPercent;
        public readonly NumberSetting<double> PartVariationWavelengthPercent;

        public ResourceLevelSettings() : base("Resources", nodeName: "RESOURCE_LEVELS") {
            DepletionEnabled = Define(
                key: "DepletionEnabled",
                title: "Partial depletion",
                defaultValue: true,
                description: "Abandoned vessels have only some of their fuel, electricity and other resources left. When disabled, they arrive completely full. Vessels of rescue contracts are always empty."
            );
            AverageVesselLevelPercent = DefineNumber(
                key: "AverageVesselLevelPercent",
                title: "Average level (%)",
                defaultValue: 10.0,
                minimum: 0.0,
                maximum: 100.0,
                description: "How full abandoned vessels are on average. How much single vessels differ from this depends on the level skew. Tanks can't go above 100%, so the actual average is lower for high values."
            );
            VesselLevelSkew = DefineNumber(
                key: "VesselLevelSkew",
                title: "Level skew",
                defaultValue: 1.0,
                minimum: 0.0,
                maximum: 10.0,
                description: "How unevenly resources are spread among vessels. At 0, all vessels have the average level. The higher the value, the more vessels are almost empty, balanced by a few that are much fuller. At 1, about two thirds of the vessels are below the average."
            );
            PartVariationPercent = DefineNumber(
                key: "PartVariationPercent",
                title: "Part variation (+-%)",
                defaultValue: 100.0,
                minimum: 0.0,
                maximum: 100.0,
                description: "How much the level of single parts differs from the level of their vessel. At 0, all parts of a vessel are equally full. At 100, parts have between nothing and twice the level of the vessel. Nearby parts have similar levels."
            );
            PartVariationWavelengthPercent = DefineNumber(
                key: "PartVariationWavelengthPercent",
                title: "Variation wavelength (%)",
                defaultValue: 50.0,
                minimum: 1.0,
                description: "How far apart fuller and emptier areas of a vessel are, as a percentage of the size of the vessel. With smaller values, neighboring parts differ more. The wavelength is never shorter than 1 meter."
            );
        }
    }
}
