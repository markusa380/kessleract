namespace Kessleract {
    public class DiscoverySettings : SettingGroup {
        public readonly Setting<bool> DiscoveryModeEnabled;
        public readonly NumberSetting<double> MinLifeTimeKerbinDays;
        public readonly NumberSetting<double> MaxLifeTimeKerbinDays;

        public DiscoverySettings() : base("Discovery") {
            DiscoveryModeEnabled = Define(
                key: "DiscoveryModeEnabled",
                title: "Discovery mode",
                defaultValue: true,
                description: "Abandoned vessels appear as unowned objects that you can track. When disabled, they are regular vessels that you can switch to immediately, and they never expire. Vessels of rescue contracts are not affected."
            );
            MinLifeTimeKerbinDays = DefineNumber(
                key: "MinLifeTimeKerbinDays",
                title: "Min life time (days)",
                defaultValue: 20.0,
                minimum: 0.1,
                upperBound: () => MaxLifeTimeKerbinDays,
                description: "Each abandoned vessel survives for a random time between this and the max life time while you don't track it. The time is in Kerbin days of 6 hours. The signal strength starts at 100% and drops to 0% by the end."
            );
            MaxLifeTimeKerbinDays = DefineNumber(
                key: "MaxLifeTimeKerbinDays",
                title: "Max life time (days)",
                defaultValue: 100.0,
                minimum: 0.1,
                lowerBound: () => MinLifeTimeKerbinDays,
                description: "The longest time an abandoned vessel can survive while you don't track it, in Kerbin days of 6 hours."
            );
        }
    }
}
