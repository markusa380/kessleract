using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kessleract {
    public class SettingsWindow {
        private const float LabelColumnWidth = 200;
        private const float InputColumnWidth = 180;
        private const float ButtonColumnWidth = 24;
        private const float TooltipWidth = 320;
        private static readonly Vector2 tooltipOffset = new Vector2(20, 10);
        private static readonly Color invalidRowColor = new Color(1, 0.3f, 0.2f, 0.2f);
        private static readonly Color errorColor = new Color(1, 0.45f, 0.4f);

        private readonly int windowId = Guid.NewGuid().GetHashCode();
        private readonly int tooltipId = Guid.NewGuid().GetHashCode();
        private readonly Texture closeIcon = GameDatabase.Instance.GetTexture("KessleractClient/Textures/close_w", false);
        private readonly Texture resetIcon = GameDatabase.Instance.GetTexture("KessleractClient/Textures/refresh", false);
        private readonly HashSet<SettingGroup> expandedGroups = new HashSet<SettingGroup>();
        private readonly Action drawFooter;
        private Setting openDropdown;

        private Styles styles;
        private string tooltip = "";

        public bool IsOpen = false;
        public Rect Rect { get; private set; } = new Rect(740, 100, 200, 0);

        public SettingsWindow(Action drawFooter) {
            this.drawFooter = drawFooter;
        }

        public void Draw() {
            styles = styles ?? new Styles();
            // Shrinks the window to its content; only during layout, since other events reuse the rect while it is dragged
            var rect = Event.current.type == EventType.Layout ? new Rect(Rect.position, new Vector2(Rect.width, 0)) : Rect;
            Rect = GUILayout.Window(windowId, rect, DrawContent, "Kessleract Settings");
            if (!string.IsNullOrEmpty(tooltip)) {
                DrawTooltip();
            }
        }

        private void DrawContent(int id) {
            GUILayout.BeginVertical();
            DrawCloseButton();
            foreach (var group in KessleractConfig.Settings.Groups) {
                DrawGroup(group);
            }
            drawFooter();
            GUILayout.EndVertical();

            // Only known while the window is drawn
            if (Event.current.type == EventType.Repaint) {
                tooltip = GUI.tooltip;
            }
            GUI.DragWindow();
        }

        private void DrawCloseButton() {
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(closeIcon, GUILayout.Width(24), GUILayout.Height(24))) {
                IsOpen = false;
            }
            GUILayout.EndHorizontal();
        }

        private void DrawGroup(SettingGroup group) {
            var isExpanded = expandedGroups.Contains(group);
            // As wide as the settings, so the window does not grow when a group is expanded
            if (GUILayout.Button($"{(isExpanded ? "-" : "+")} {group.Title}{InvalidMarker(group)}", GUILayout.MinWidth(RowWidth))) {
                if (isExpanded) {
                    expandedGroups.Remove(group);
                }
                else {
                    expandedGroups.Add(group);
                }
            }
            if (isExpanded) {
                foreach (var setting in group.Settings) {
                    DrawSetting(setting);
                }
                group.ApplyValid();
            }
        }

        // Shows where invalid settings are while the group is collapsed
        private static string InvalidMarker(SettingGroup group) {
            return group.Settings.Any(setting => setting.Error != null) ? " (invalid)" : "";
        }

        private void DrawSetting(Setting setting) {
            var error = setting.Error;
            GUILayout.BeginVertical(error != null ? styles.InvalidRow : styles.Row);
            GUILayout.BeginHorizontal();
            GUILayout.Label(setting.Title, GUILayout.Width(LabelColumnWidth));
            setting.Draft = Input(setting);
            GUI.enabled = setting.Draft != setting.DefaultText;
            if (GUILayout.Button(new GUIContent(resetIcon, "Reset to default"), ButtonSize)) {
                setting.ResetToDefault();
            }
            GUI.enabled = true;
            GUILayout.Button(new GUIContent("?", $"{setting.Description}\n\n{setting.Limits}"), ButtonSize);
            GUILayout.EndHorizontal();
            if (error != null) {
                GUILayout.Label(error, styles.Error);
            }
            GUILayout.EndVertical();
        }

        private string Input(Setting setting) {
            var width = GUILayout.Width(InputColumnWidth);
            switch (setting) {
                case Setting<bool> _: return GUILayout.Toggle(bool.Parse(setting.Draft), "", width).ToString();
                case IChoiceSetting choice: return Dropdown(setting, choice.Choices, width);
                default: return GUILayout.TextField(setting.Draft, width);
            }
        }

        private string Dropdown(Setting setting, IEnumerable<string> choices, GUILayoutOption width) {
            var isOpen = openDropdown == setting;
            var selected = setting.Draft;
            GUILayout.BeginVertical(width);
            if (GUILayout.Button($"{setting.Draft} {(isOpen ? "▲" : "▼")}")) {
                openDropdown = isOpen ? null : setting;
            }
            foreach (var choice in isOpen ? choices : Enumerable.Empty<string>()) {
                if (GUILayout.Button(choice, GUI.skin.box, GUILayout.ExpandWidth(true))) {
                    selected = choice;
                    openDropdown = null;
                }
            }
            GUILayout.EndVertical();
            return selected;
        }

        private static float RowWidth =>
            LabelColumnWidth + InputColumnWidth + 2 * ButtonColumnWidth
            + Mathf.Max(GUI.skin.label.margin.right, GUI.skin.textField.margin.left)
            + Mathf.Max(GUI.skin.textField.margin.right, GUI.skin.button.margin.left)
            + Mathf.Max(GUI.skin.button.margin.right, GUI.skin.button.margin.left);

        private static GUILayoutOption[] ButtonSize => new[] { GUILayout.Width(ButtonColumnWidth), GUILayout.Height(ButtonColumnWidth) };

        // A window of its own, as the settings window would cut it off
        private void DrawTooltip() {
            var content = new GUIContent(tooltip);
            var size = new Vector2(TooltipWidth, styles.Tooltip.CalcHeight(content, TooltipWidth));
            var screen = new Vector2(Screen.width, Screen.height) / GameSettings.UI_SCALE;
            var position = Vector2.Min(Event.current.mousePosition + tooltipOffset, screen - size);
            GUI.Window(tooltipId, new Rect(position, size), _ => { }, content, styles.Tooltip);
            GUI.BringWindowToFront(tooltipId);
        }

        // Can only be created while drawing
        private class Styles {
            public readonly GUIStyle Row = new GUIStyle();
            public readonly GUIStyle InvalidRow = new GUIStyle { normal = { background = SolidTexture(invalidRowColor) } };
            public readonly GUIStyle Error = new GUIStyle(GUI.skin.label) { normal = { textColor = errorColor } };
            public readonly GUIStyle Tooltip = new GUIStyle(GUI.skin.window) {
                wordWrap = true,
                alignment = TextAnchor.UpperLeft,
                padding = new RectOffset(10, 10, 10, 10),
                contentOffset = Vector2.zero
            };

            private static Texture2D SolidTexture(Color color) {
                var texture = new Texture2D(1, 1);
                texture.SetPixel(0, 0, color);
                texture.Apply();
                return texture;
            }
        }
    }
}
