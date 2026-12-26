using System;

namespace Kessleract {
    public class NumberSetting<T> : Setting<T> where T : struct, IComparable<T> {
        private readonly T minimum;
        private readonly T? maximum;

        // Other settings that this one can't be lower or higher than. Evaluated lazily, as they may be defined later.
        private readonly Func<NumberSetting<T>> lowerBound;
        private readonly Func<NumberSetting<T>> upperBound;

        public override string Limits =>
            $"{base.Limits}, {(maximum is T max ? $"from {ToText(minimum)} to {ToText(max)}" : $"at least {ToText(minimum)}")}";

        public override string Error {
            get {
                if (!TryParseDraft(out var value)) {
                    return typeof(T) == typeof(int) ? "Has to be a whole number" : "Has to be a number";
                }
                if (value.CompareTo(minimum) < 0) {
                    return $"Has to be at least {ToText(minimum)}";
                }
                if (maximum is T max && value.CompareTo(max) > 0) {
                    return $"Can't be higher than {ToText(max)}";
                }
                if (lowerBound != null && value.CompareTo(lowerBound().Value) < 0) {
                    return $"Can't be lower than \"{lowerBound().Title}\"";
                }
                if (upperBound != null && value.CompareTo(upperBound().Value) > 0) {
                    return $"Can't be higher than \"{upperBound().Title}\"";
                }
                return null;
            }
        }

        public NumberSetting(
                string key,
                string title,
                string description,
                T defaultValue,
                T minimum,
                T? maximum,
                Func<NumberSetting<T>> lowerBound,
                Func<NumberSetting<T>> upperBound
            ) : base(key, title, description, defaultValue) {
            this.minimum = minimum;
            this.maximum = maximum;
            this.lowerBound = lowerBound;
            this.upperBound = upperBound;
        }
    }
}
