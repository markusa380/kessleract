using System;
using System.Globalization;

namespace Kessleract {
    // The code in this folder must not use KSP or Unity, as the settings page is generated from it without the game
    public abstract class Setting {
        public readonly string Key;
        public readonly string Title;
        public readonly string Description;

        // The value as entered by the player, which has no effect as long as it is not valid
        public string Draft;

        // The value that is in effect
        public abstract string Text { get; }
        public abstract string DefaultText { get; }

        // The default value and which values are allowed
        public abstract string Limits { get; }

        // Why the draft is not valid, or null if it is
        public abstract string Error { get; }

        protected Setting(string key, string title, string description) {
            Key = key;
            Title = title;
            Description = description;
        }

        public abstract void Set(string text);

        public abstract void ApplyIfValid();

        public void ResetToDefault() {
            Draft = DefaultText;
        }
    }

    public class Setting<T> : Setting {
        public readonly T Default;
        public T Value { get; private set; }

        public override string Text => ToText(Value);
        public override string DefaultText => ToText(Default);
        public override string Limits => $"Default: {(Default is bool enabled ? (enabled ? "on" : "off") : DefaultText)}";
        public override string Error => TryParseDraft(out _) ? null : "Not a valid value";

        public Setting(string key, string title, string description, T defaultValue) : base(key, title, description) {
            Default = defaultValue;
            Set(defaultValue);
        }

        public void Set(T value) {
            Value = value;
            Draft = Text;
        }

        public override void Set(string text) {
            Set(Parse(text));
        }

        public override void ApplyIfValid() {
            if (Error == null && TryParseDraft(out var value)) {
                Value = value;
            }
        }

        protected bool TryParseDraft(out T value) {
            try {
                value = Parse(Draft);
                return true;
            }
            catch (Exception e) when (e is FormatException || e is OverflowException) {
                value = default;
                return false;
            }
        }

        protected virtual T Parse(string text) {
            return (T)Convert.ChangeType(text.Trim(), typeof(T), CultureInfo.InvariantCulture);
        }

        protected virtual string ToText(T value) {
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public static implicit operator T(Setting<T> setting) {
            return setting.Value;
        }
    }
}
