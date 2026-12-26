namespace Kessleract {
    public class LootSettings : SettingGroup {
        public readonly Setting<bool> LootEnabled;
        public readonly NumberSetting<double> LootChancePerSlotPercent;

        public LootSettings() : base("Loot") {
            LootEnabled = Define(
                key: "LootEnabled",
                title: "Add loot",
                defaultValue: true,
                description: "Puts random cargo items into the inventories of abandoned vessels, such as repair kits, jetpacks and deployable experiments. Expensive items are rarer. Vessels of rescue contracts are not affected."
            );
            LootChancePerSlotPercent = DefineNumber(
                key: "LootChancePerSlotPercent",
                title: "Chance per slot (%)",
                defaultValue: 25.0,
                minimum: 0.0,
                maximum: 100.0,
                description: "How likely each inventory slot is to contain an item. The volume and mass limits of the inventory still apply, so it can contain fewer items than expected."
            );
        }
    }
}
