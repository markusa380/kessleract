namespace Kessleract {
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.FLIGHT, GameScenes.TRACKSTATION, GameScenes.SPACECENTER)]
    public class KessleractConfig : ScenarioModule {
        private const string EnablingAnsweredKey = "EnablingAnswered";

        private readonly Settings settings = new Settings();
        private bool enablingAnswered = false;

        public static KessleractConfig Instance { get; private set; }
        public static Settings Settings => Instance.settings;

        public bool EnablingAnswered => enablingAnswered;
        public bool AnyAmbientDownloadEnabled => settings.OrbitalVessels.DownloadEnabled || settings.LandedVessels.DownloadEnabled;

        public KessleractConfig() {
            Instance = this;
        }

        public void AnswerEnabling(bool enable) {
            enablingAnswered = true;
            settings.General.UploadEnabled.Set(enable);
            settings.General.DownloadForRescueContractsEnabled.Set(enable);
            settings.OrbitalVessels.DownloadEnabled.Set(enable);
            settings.LandedVessels.DownloadEnabled.Set(enable);
        }

        public override void OnLoad(ConfigNode node) {
            node.TryGetValue(EnablingAnsweredKey, ref enablingAnswered);
            foreach (var group in settings.Groups) {
                SettingStorage.Load(group, node);
            }
            // In saves from before landed vessels had their own setting, the one for orbital vessels applied to all vessels
            if (!node.HasValue(settings.LandedVessels.DownloadEnabled.Key)) {
                settings.LandedVessels.DownloadEnabled.Set(settings.OrbitalVessels.DownloadEnabled);
            }
        }

        public override void OnSave(ConfigNode node) {
            node.AddValue(EnablingAnsweredKey, enablingAnswered);
            foreach (var group in settings.Groups) {
                SettingStorage.Save(group, node);
            }
        }
    }
}
