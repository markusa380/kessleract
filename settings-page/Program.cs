using System;
using System.IO;
using System.Linq;
using System.Net;

namespace Kessleract {
    // Usage: dotnet run -- <version> <output file>
    public static class Program {
        public static void Main(string[] args) {
            var (version, outputPath) = (args[0], args[1]);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath)));
            File.WriteAllText(outputPath, Page(version, new Settings()));
        }

        private static string Page(string version, Settings settings) {
            return $$"""
                <!DOCTYPE html>
                <html lang="en">
                <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>Kessleract Settings</title>
                <style>
                {{Resource("settings.css")}}
                </style>
                </head>
                <body>
                <main>
                <h1>Kessleract Settings</h1>
                <p>All settings of Kessleract {{Encoded(version)}}. In the game, open the settings from the Kessleract window, and point at the ? next to a setting to read its description. Settings are saved separately for each save game.</p>
                <nav>
                {{string.Join("\n", settings.Groups.Select(Link))}}
                </nav>
                {{string.Join("\n", settings.Groups.Select(Section))}}
                </main>
                </body>
                </html>

                """;
        }

        private static string Link(SettingGroup group) {
            return $"<a href=\"#{Anchor(group)}\">{Encoded(group.Title)}</a>";
        }

        private static string Anchor(SettingGroup group) {
            return group.Title.ToLowerInvariant().Replace(' ', '-');
        }

        private static string Section(SettingGroup group) {
            return $"""
                <h2 id="{Anchor(group)}">{Encoded(group.Title)}</h2>
                <dl>
                {string.Join("\n", group.Settings.Select(Entry))}
                </dl>
                """;
        }

        private static string Entry(Setting setting) {
            return $"""
                <div class="setting">
                <dt>{Encoded(setting.Title)}<span class="limits">{Encoded(setting.Limits)}</span></dt>
                <dd>{Encoded(setting.Description)}</dd>
                </div>
                """;
        }

        private static string Resource(string name) {
            using var reader = new StreamReader(typeof(Program).Assembly.GetManifestResourceStream(name));
            return reader.ReadToEnd();
        }

        private static string Encoded(string text) {
            return WebUtility.HtmlEncode(text);
        }
    }
}
