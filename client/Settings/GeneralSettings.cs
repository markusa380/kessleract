namespace Kessleract {
    public class GeneralSettings : SettingGroup {
        public readonly Setting<bool> UploadEnabled;
        public readonly NumberSetting<double> UploadIntervalSeconds;
        public readonly NumberSetting<double> BlockedUploadCheckIntervalSeconds;
        public readonly NumberSetting<double> DownloadIntervalSeconds;
        public readonly Setting<bool> DownloadForRescueContractsEnabled;
        public readonly Setting<string> ServerUrl;

        public GeneralSettings() : base("General") {
            UploadEnabled = Define(
                key: "UploadEnabled",
                title: "Upload active vessel",
                defaultValue: false,
                description: "Regularly shares the vessel you are flying with other players, while it is in orbit, or landed, standing still and not near a launch site. The popup in the Space Center turns this on or off."
            );
            UploadIntervalSeconds = DefineNumber(
                key: "UploadIntervalSeconds",
                title: "Upload interval (s)",
                defaultValue: 60.0,
                minimum: 1.0,
                description: "Seconds between two uploads of your vessel. The server limits the number of requests, so very short intervals can fail."
            );
            BlockedUploadCheckIntervalSeconds = DefineNumber(
                key: "BlockedUploadCheckIntervalSeconds",
                title: "Upload retry interval (s)",
                defaultValue: 5.0,
                minimum: 1.0,
                description: "Seconds until the next attempt if your vessel can't be uploaded right now, for example because it is flying or moving over the ground."
            );
            DownloadIntervalSeconds = DefineNumber(
                // Not saved as DownloadIntervalSeconds, as existing saves contain a value meant for several requests per interval
                key: "DownloadRequestIntervalSeconds",
                title: "Download interval (s)",
                defaultValue: 12.0,
                minimum: 1.0,
                description: "Seconds between two download requests. Each request covers either the orbital or the landed vessels of one celestial body. The server limits the number of requests, so very short intervals can fail."
            );
            DownloadForRescueContractsEnabled = Define(
                key: "DownloadForRescueContractsEnabled",
                title: "Use in rescue contracts",
                defaultValue: false,
                description: "Rescue contracts use another player's abandoned vessel instead of the usual pod, if a suitable one is found. The popup in the Space Center turns this on or off."
            );
            ServerUrl = Define(
                key: "ServerUrl",
                title: "Server URL",
                defaultValue: "https://kessleract.click",
                description: "The server that vessels are uploaded to and downloaded from. The default is the public server. You can host your own to share vessels only with your friends."
            );
        }
    }
}
