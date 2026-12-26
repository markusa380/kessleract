namespace Kessleract {
    public class OrbitalVesselSettings : SettingGroup {
        public readonly Setting<bool> DownloadEnabled;
        public readonly Setting<bool> LenientDownloadEnabled;
        public readonly NumberSetting<int> MaxPerBody;
        public readonly NumberSetting<double> MinDistanceMeters;

        public OrbitalVesselSettings() : base("Orbital Vessels") {
            DownloadEnabled = Define(
                key: "DownloadEnabled",
                title: "Download",
                defaultValue: false,
                description: "Adds abandoned vessels of other players to the orbits in your save. The popup in the Space Center turns this on or off."
            );
            LenientDownloadEnabled = Define(
                key: "AllowLenientDownloadForAmbientOrbital",
                title: "Lenient download",
                defaultValue: false,
                description: "Also accepts vessels from celestial bodies with the same name but a different size, and scales their orbits to fit. Useful with mods that resize the solar system, such as SigmaDimensions. Vessels from identical bodies are still preferred."
            );
            MaxPerBody = DefineNumber(
                // The name from before landed vessels had their own limit
                key: "MaxAbandonedVehiclesPerBody",
                title: "Max per body",
                defaultValue: 5,
                minimum: 0,
                description: "No more vessels are downloaded for a celestial body while this many abandoned vessels are in orbit around it. It can take several requests to reach this number."
            );
            MinDistanceMeters = DefineNumber(
                key: "MinOrbitalVesselDistanceMeters",
                title: "Min distance (m)",
                defaultValue: 1000.0,
                minimum: 0.0,
                description: "Vessels that would appear closer than this many meters to an existing vessel are skipped."
            );
        }
    }
}
