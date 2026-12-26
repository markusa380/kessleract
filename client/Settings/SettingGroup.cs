using System;
using System.Collections.Generic;

namespace Kessleract {
    public abstract class SettingGroup {
        private readonly List<Setting> settings = new List<Setting>();

        public readonly string Title;

        // The node in the save that contains the settings, or null if they are not in a node of their own
        public readonly string NodeName;

        public IReadOnlyList<Setting> Settings => settings;

        protected SettingGroup(string title, string nodeName = null) {
            Title = title;
            NodeName = nodeName;
        }

        // Applies the whole group, as changing one setting can make another one valid
        public void ApplyValid() {
            settings.ForEach(setting => setting.ApplyIfValid());
        }

        protected Setting<T> Define<T>(string key, string title, T defaultValue, string description) {
            return Added(new Setting<T>(key, title, description, defaultValue));
        }

        protected ChoiceSetting<T> DefineChoice<T>(string key, string title, T defaultValue, string description) where T : struct, Enum {
            return Added(new ChoiceSetting<T>(key, title, description, defaultValue));
        }

        protected NumberSetting<T> DefineNumber<T>(
                string key,
                string title,
                T defaultValue,
                T minimum,
                string description,
                T? maximum = null,
                Func<NumberSetting<T>> lowerBound = null,
                Func<NumberSetting<T>> upperBound = null
            ) where T : struct, IComparable<T> {
            return Added(new NumberSetting<T>(key, title, description, defaultValue, minimum, maximum, lowerBound, upperBound));
        }

        private T Added<T>(T setting) where T : Setting {
            settings.Add(setting);
            return setting;
        }
    }
}
