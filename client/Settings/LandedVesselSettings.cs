namespace Kessleract {
    public class LandedVesselSettings : SettingGroup {
        public readonly Setting<bool> DownloadEnabled;
        public readonly Setting<bool> HomePlanetIncluded;
        public readonly NumberSetting<int> MaxPerBody;
        public readonly NumberSetting<double> MinDistanceMeters;

        public LandedVesselSettings() : base("Landed Vessels") {
            DownloadEnabled = Define(
                key: "DownloadLandedEnabled",
                title: "Download",
                defaultValue: false,
                description: "Adds abandoned vessels of other players to the surfaces of celestial bodies in your save. You only get vessels from players with the same terrain detail in the graphics settings. The popup in the Space Center turns this on or off."
            );
            HomePlanetIncluded = Define(
                key: "DownloadLandedOnHomePlanetEnabled",
                title: "Include home planet",
                defaultValue: true,
                description: "Also downloads landed vessels for the home planet, which is Kerbin in the stock game. Vessels in its orbit are not affected."
            );
            MaxPerBody = DefineNumber(
                key: "MaxLandedVesselsPerBody",
                title: "Max per body",
                defaultValue: 5,
                minimum: 0,
                description: "No more vessels are downloaded for a celestial body while this many abandoned vessels are on its surface. It can take several requests to reach this number."
            );
            MinDistanceMeters = DefineNumber(
                key: "MinLandedVesselDistanceMeters",
                title: "Min distance (m)",
                defaultValue: 1000.0,
                minimum: 0.0,
                description: "Vessels that would appear closer than this many meters to an existing landed vessel are skipped."
            );
        }
    }
}
