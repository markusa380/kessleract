using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Kessleract {
    public interface IChoiceSetting {
        IReadOnlyList<string> Choices { get; }
    }

    public class ChoiceSetting<T> : Setting<T>, IChoiceSetting where T : struct, Enum {
        public IReadOnlyList<string> Choices => Enum.GetValues(typeof(T)).Cast<T>().Select(ToText).ToList();

        public override string Limits => $"{base.Limits}, one of {string.Join(", ", Choices)}";

        public ChoiceSetting(string key, string title, string description, T defaultValue) : base(key, title, description, defaultValue) { }

        protected override T Parse(string text) {
            return Enum.TryParse<T>(text.Replace(" ", ""), out var value) ? value : throw new FormatException($"{text} is not one of {string.Join(", ", Choices)}");
        }

        // Separates the words of the name
        protected override string ToText(T value) {
            return Regex.Replace(value.ToString(), "(?<=[a-z])(?=[A-Z])", " ");
        }
    }
}
