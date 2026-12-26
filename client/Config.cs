namespace Kessleract {
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.FLIGHT, GameScenes.TRACKSTATION, GameScenes.SPACECENTER)]
    public class KessleractConfig : ScenarioModule {
        public static KessleractConfig Instance { get; private set; }

        public KessleractConfig() {
            Instance = this;
        }

        public string ServerUrl { get; set; } = "https://kessleract.click";
        public double UploadIntervalSeconds { get; set; } = 60.0;
        public double BlockedUploadCheckIntervalSeconds { get; set; } = 5.0;
        public bool EnablingAnswered { get; private set; } = false;
        public bool UploadEnabled { get; set; } = false;
        public double DownloadIntervalSeconds { get; set; } = 12.0;
        public bool DownloadOrbitalEnabled { get; set; } = false;
        public bool DownloadLandedEnabled { get; set; } = false;
        public bool DownloadForRescueContractsEnabled { get; set; } = false;
        public bool AllowLenientDownloadForAmbientOrbital { get; set; } = false;
        public bool AnyAmbientDownloadEnabled => DownloadOrbitalEnabled || DownloadLandedEnabled;
        public bool DiscoveryModeEnabled { get; set; } = true;
        public ResourceLevelSettings ResourceLevels { get; } = new ResourceLevelSettings();
        public bool LootEnabled { get; set; } = true;
        public double LootChancePerSlotPercent { get; set; } = 25.0;
        public RadarPreviewSettings RadarPreview { get; } = new RadarPreviewSettings();
        public int MaxOrbitingVesselsPerBody { get; set; } = 5;
        public int MaxLandedVesselsPerBody { get; set; } = 5;
        public double MinOrbitalVesselDistanceMeters { get; set; } = 1000.0;
        public double MinLandedVesselDistanceMeters { get; set; } = 1000.0;
        public double MinLifeTimeKerbinDays { get; set; } = 20.0;
        public double MaxLifeTimeKerbinDays { get; set; } = 100.0;

        public void AnswerEnabling(bool enable) {
            EnablingAnswered = true;
            UploadEnabled = enable;
            DownloadOrbitalEnabled = enable;
            DownloadLandedEnabled = enable;
            DownloadForRescueContractsEnabled = enable;
        }

        public override void OnLoad(ConfigNode node) {
            if (node.HasValue("EnablingAnswered")) {
                EnablingAnswered = bool.Parse(node.GetValue("EnablingAnswered"));
            }
            if (node.HasValue("ServerUrl")) {
                ServerUrl = Base64Decode(node.GetValue("ServerUrl"));
            }
            if (node.HasValue("UploadIntervalSeconds")) {
                UploadIntervalSeconds = double.Parse(node.GetValue("UploadIntervalSeconds"));
            }
            if (node.HasValue("BlockedUploadCheckIntervalSeconds")) {
                BlockedUploadCheckIntervalSeconds = double.Parse(node.GetValue("BlockedUploadCheckIntervalSeconds"));
            }
            if (node.HasValue("UploadEnabled")) {
                UploadEnabled = bool.Parse(node.GetValue("UploadEnabled"));
            }
            // Not saved as DownloadIntervalSeconds, as existing saves contain a value meant for several requests per interval
            if (node.HasValue("DownloadRequestIntervalSeconds")) {
                DownloadIntervalSeconds = double.Parse(node.GetValue("DownloadRequestIntervalSeconds"));
            }
            // Saved under the name from before landed vessels had their own setting, when it applied to all vessels
            if (node.HasValue("DownloadEnabled")) {
                DownloadOrbitalEnabled = bool.Parse(node.GetValue("DownloadEnabled"));
                DownloadLandedEnabled = DownloadOrbitalEnabled;
            }
            if (node.HasValue("DownloadLandedEnabled")) {
                DownloadLandedEnabled = bool.Parse(node.GetValue("DownloadLandedEnabled"));
            }
            if (node.HasValue("DownloadForRescueContractsEnabled")) {
                DownloadForRescueContractsEnabled = bool.Parse(node.GetValue("DownloadForRescueContractsEnabled"));
            }
            if (node.HasValue("AllowLenientDownloadForAmbientOrbital")) {
                AllowLenientDownloadForAmbientOrbital = bool.Parse(node.GetValue("AllowLenientDownloadForAmbientOrbital"));
            }
            if (node.HasValue("DiscoveryModeEnabled")) {
                DiscoveryModeEnabled = bool.Parse(node.GetValue("DiscoveryModeEnabled"));
            }
            ResourceLevels.Load(node);
            if (node.HasValue("LootEnabled")) {
                LootEnabled = bool.Parse(node.GetValue("LootEnabled"));
            }
            if (node.HasValue("LootChancePerSlotPercent")) {
                LootChancePerSlotPercent = double.Parse(node.GetValue("LootChancePerSlotPercent"));
            }
            RadarPreview.Load(node);
            // Saved under the name from before landed vessels had their own limit
            if (node.HasValue("MaxAbandonedVehiclesPerBody")) {
                MaxOrbitingVesselsPerBody = int.Parse(node.GetValue("MaxAbandonedVehiclesPerBody"));
            }
            if (node.HasValue("MaxLandedVesselsPerBody")) {
                MaxLandedVesselsPerBody = int.Parse(node.GetValue("MaxLandedVesselsPerBody"));
            }
            if (node.HasValue("MinOrbitalVesselDistanceMeters")) {
                MinOrbitalVesselDistanceMeters = double.Parse(node.GetValue("MinOrbitalVesselDistanceMeters"));
            }
            if (node.HasValue("MinLandedVesselDistanceMeters")) {
                MinLandedVesselDistanceMeters = double.Parse(node.GetValue("MinLandedVesselDistanceMeters"));
            }
            if (node.HasValue("MinLifeTimeKerbinDays")) {
                MinLifeTimeKerbinDays = double.Parse(node.GetValue("MinLifeTimeKerbinDays"));
            }
            if (node.HasValue("MaxLifeTimeKerbinDays")) {
                MaxLifeTimeKerbinDays = double.Parse(node.GetValue("MaxLifeTimeKerbinDays"));
            }
        }

        public override void OnSave(ConfigNode node) {
            node.AddValue("ServerUrl", Base64Encode(ServerUrl));
            node.AddValue("UploadIntervalSeconds", UploadIntervalSeconds);
            node.AddValue("BlockedUploadCheckIntervalSeconds", BlockedUploadCheckIntervalSeconds);
            node.AddValue("EnablingAnswered", EnablingAnswered);
            node.AddValue("UploadEnabled", UploadEnabled);
            node.AddValue("DownloadRequestIntervalSeconds", DownloadIntervalSeconds);
            node.AddValue("DownloadEnabled", DownloadOrbitalEnabled);
            node.AddValue("DownloadLandedEnabled", DownloadLandedEnabled);
            node.AddValue("DownloadForRescueContractsEnabled", DownloadForRescueContractsEnabled);
            node.AddValue("AllowLenientDownloadForAmbientOrbital", AllowLenientDownloadForAmbientOrbital);
            node.AddValue("DiscoveryModeEnabled", DiscoveryModeEnabled);
            ResourceLevels.Save(node);
            node.AddValue("LootEnabled", LootEnabled);
            node.AddValue("LootChancePerSlotPercent", LootChancePerSlotPercent);
            RadarPreview.Save(node);
            node.AddValue("MaxAbandonedVehiclesPerBody", MaxOrbitingVesselsPerBody);
            node.AddValue("MaxLandedVesselsPerBody", MaxLandedVesselsPerBody);
            node.AddValue("MinOrbitalVesselDistanceMeters", MinOrbitalVesselDistanceMeters);
            node.AddValue("MinLandedVesselDistanceMeters", MinLandedVesselDistanceMeters);
            node.AddValue("MinLifeTimeKerbinDays", MinLifeTimeKerbinDays);
            node.AddValue("MaxLifeTimeKerbinDays", MaxLifeTimeKerbinDays);
        }

        public static string Base64Encode(string plainText) {
            var plainTextBytes = System.Text.Encoding.UTF8.GetBytes(plainText);
            return System.Convert.ToBase64String(plainTextBytes);
        }

        public static string Base64Decode(string base64EncodedData) {
            var base64EncodedBytes = System.Convert.FromBase64String(base64EncodedData);
            return System.Text.Encoding.UTF8.GetString(base64EncodedBytes);
        }
    }
}