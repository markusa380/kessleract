using System;
using System.Linq;
using System.Text;

namespace Kessleract {
    public static class SettingStorage {
        public static void Load(SettingGroup group, ConfigNode save) {
            var node = group.NodeName == null ? save : save.GetNode(group.NodeName);
            if (node == null) {
                return;
            }
            foreach (var setting in group.Settings.Where(setting => node.HasValue(setting.Key))) {
                setting.Set(FromSaved(setting, node.GetValue(setting.Key)));
            }
        }

        public static void Save(SettingGroup group, ConfigNode save) {
            var node = group.NodeName == null ? save : save.AddNode(group.NodeName);
            foreach (var setting in group.Settings) {
                node.AddValue(setting.Key, ToSaved(setting));
            }
        }

        // Free text is saved as Base64, as KSP would treat the slashes in a URL as the start of a comment
        private static string ToSaved(Setting setting) {
            return setting is Setting<string> ? Convert.ToBase64String(Encoding.UTF8.GetBytes(setting.Text)) : setting.Text;
        }

        private static string FromSaved(Setting setting, string saved) {
            return setting is Setting<string> ? Encoding.UTF8.GetString(Convert.FromBase64String(saved)) : saved;
        }
    }
}
