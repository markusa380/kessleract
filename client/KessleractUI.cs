using System;
using System.Globalization;
using UnityEngine;
using KSP.UI.Screens;
using static KSP.UI.Screens.ApplicationLauncher;
using System.Collections.Generic;
using System.Linq;

namespace Kessleract {

    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class KessleractUI : MonoBehaviour {

        public static KessleractUI Instance { get; private set; }

        // false when entire UI is hidden by pressing F2
        private bool visible = true;

        // true when the window is opened from the toolbar
        private bool open = false;

        // true when the respective window is opened
        private bool settingsOpen = false;
        private bool advancedSettingsOpen = false;
        private bool debugMenuOpen = false;

        private ApplicationLauncherButton toolbarButton;
        private readonly int mainGuid = Guid.NewGuid().GetHashCode();
        private readonly int settingsGuid = Guid.NewGuid().GetHashCode();
        private readonly int advancedSettingsGuid = Guid.NewGuid().GetHashCode();
        private readonly int debugMenuGuid = Guid.NewGuid().GetHashCode();
        private Rect mainRect = new Rect(100, 100, 300, 0);
        private const float MainWindowWidth = 300;
        private Rect settingsRect = new Rect(440, 100, 200, 0);
        private Rect advancedSettingsRect = new Rect(680, 100, 200, 0);
        private const float LabelColumnWidth = 220;
        private const float InputColumnWidth = 180;
        private Rect debugMenuRect = new Rect(1130, 100, 200, 0);

        private readonly Texture icon = GameDatabase.Instance.GetTexture("KessleractClient/Textures/logo", false);
        private readonly Texture settingsIcon = GameDatabase.Instance.GetTexture("KessleractClient/Textures/options_w", false);
        private readonly Texture closeIcon = GameDatabase.Instance.GetTexture("KessleractClient/Textures/close_w", false);

        private bool vesselInfoOutdated = true;
        private bool vesselInfoFetching = false;
        private string vesselInfoText = "";
        private readonly Dictionary<string, string> fieldTexts = new Dictionary<string, string>();
        private readonly HashSet<string> collapsedGroups = new HashSet<string>();
        private readonly Dictionary<Vessel, string> voteStatuses = new Dictionary<Vessel, string>();
        private GUIStyle headerStyle;

        public void Start() {
            GameEvents.onShowUI.Add(OnShowUI);
            GameEvents.onHideUI.Add(OnHideUI);
            GameEvents.onVesselChange.Add(MarkOutdated);
            GameEvents.onVesselWasModified.Add(MarkOutdated);
            Client.ActiveVesselUploaded += OnVesselUploaded;

            toolbarButton = ApplicationLauncher
                .Instance
                .AddModApplication(
                    OnOpen,
                    OnClose,
                    null,
                    null,
                    null,
                    null,
                    AppScenes.FLIGHT | AppScenes.MAPVIEW,
                    icon
                );

            Instance = this;
        }

        public void Update() {
            if (IsShown() && vesselInfoOutdated && !vesselInfoFetching && FlightGlobals.ActiveVessel != null) {
                StartFetchVesselInfo(FlightGlobals.ActiveVessel);
            }
        }

        public void OnDestroy() {
            GameEvents.onShowUI.Remove(OnShowUI);
            GameEvents.onHideUI.Remove(OnHideUI);
            GameEvents.onVesselChange.Remove(MarkOutdated);
            GameEvents.onVesselWasModified.Remove(MarkOutdated);
            Client.ActiveVesselUploaded -= OnVesselUploaded;

            ApplicationLauncher.Instance.RemoveModApplication(toolbarButton);
        }

        private bool IsShown() {
            return visible && open;
        }

        private bool IsSettingsShown() {
            return visible && settingsOpen;
        }

        public void OnGUI() {
            GUIUtility.ScaleAroundPivot(Vector2.one * GameSettings.UI_SCALE, Vector2.zero);
            if (IsShown()) {
                // Shrinks the window to its content; only during layout, since other events reuse the rect while it is dragged
                if (Event.current.type == EventType.Layout) {
                    mainRect.height = 0;
                }
                mainRect = GUILayout.Window(mainGuid, mainRect, MainWindowFunction, "Kessleract");
            }
            if (IsSettingsShown()) {
                settingsRect = GUILayout.Window(settingsGuid, settingsRect, SettingsWindowFunction, "Kessleract Settings");
            }
            if (visible && advancedSettingsOpen) {
                advancedSettingsRect = GUILayout.Window(advancedSettingsGuid, advancedSettingsRect, AdvancedSettingsWindowFunction, "Kessleract Advanced Settings");
            }
            if (visible && debugMenuOpen) {
                debugMenuRect = GUILayout.Window(debugMenuGuid, debugMenuRect, DebugMenuWindowFunction, "Kessleract Debug Menu");
            }
        }

        private void MainWindowFunction(int windowID) {
            GUILayout.BeginVertical(GUILayout.Width(MainWindowWidth));
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(settingsIcon, GUILayout.Width(24), GUILayout.Height(24))) {
                settingsOpen = true;
            }
            GUILayout.EndHorizontal();

            var config = KessleractConfig.Instance;
            Section("Status", () => {
                GUILayout.Label(UploadStatusText(config.UploadEnabled, Client.Instance.LastUpload));
                GUILayout.Label(DownloadStatusText(config.DownloadEnabled, Client.Instance.LastDownload));
            });

            Section("Current Vessel", () => {
                GUILayout.Label(vesselInfoText);
            });

            Section("Nearby Abandoned Vessels", () => {
                var nearbyAbandoned = FlightGlobals.VesselsLoaded.Where(vessel => Naming.GetVesselHash(vessel) != -1).ToList();
                if (nearbyAbandoned.Count == 0) {
                    GUILayout.Label("No abandoned vessels nearby.");
                }
                foreach (var vessel in nearbyAbandoned) {
                    GUILayout.Label(vessel.vesselName);
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("Upvote")) {
                        StartVote(vessel, true);
                    }
                    if (GUILayout.Button("Downvote")) {
                        StartVote(vessel, false);
                    }
                    GUILayout.EndHorizontal();
                    if (voteStatuses.TryGetValue(vessel, out var voteStatus)) {
                        GUILayout.Label(voteStatus);
                    }
                }
            });

            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        private void StartVote(Vessel vessel, bool upvote) {
            voteStatuses[vessel] = "Casting vote...";
            Client.Instance.StartVoteOnVessel(
                vessel,
                upvote,
                () => voteStatuses[vessel] = "Vote cast successfully.",
                failure => voteStatuses[vessel] = $"Vote failed: {failure}"
            );
        }

        private void Section(string title, Action content) {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(title, HeaderStyle);
            content();
            GUILayout.EndVertical();
        }

        private GUIStyle HeaderStyle => headerStyle ?? (headerStyle = new GUIStyle(GUI.skin.label) {
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        });

        private static string UploadStatusText(bool enabled, UploadStatus status) {
            if (!enabled) {
                return "Uploads currently disabled, enable them in the settings.";
            }
            switch (status) {
                case null:
                    return "No upload yet.";
                case UploadStatus.Succeeded succeeded:
                    return $"Last upload succeeded {Ago(succeeded.Time)}.";
                case UploadStatus.Failed failed:
                    return $"Last upload failed {Ago(failed.Time)}: {failed.Message}";
                case UploadStatus.Skipped skipped:
                    return $"Skipped upload {Ago(skipped.Time)}, {skipped.Reason}";
                default:
                    throw new ArgumentOutOfRangeException(nameof(status));
            }
        }

        private static string DownloadStatusText(bool enabled, DownloadStatus status) {
            if (!enabled) {
                return "Downloads currently disabled, enable them in the settings.";
            }
            switch (status) {
                case null:
                    return "No download yet.";
                case DownloadStatus.Succeeded succeeded:
                    return $"Last download succeeded {Ago(succeeded.Time)}, {succeeded.NewVesselCount} new {(succeeded.NewVesselCount == 1 ? "vessel" : "vessels")} downloaded.";
                case DownloadStatus.Failed failed:
                    return $"Last download failed {Ago(failed.Time)}: {failed.Message}";
                default:
                    throw new ArgumentOutOfRangeException(nameof(status));
            }
        }

        private static string Ago(DateTime time) {
            var elapsed = DateTime.UtcNow - time;
            if (elapsed.TotalMinutes < 1) {
                return $"{(int)elapsed.TotalSeconds} s ago";
            }
            if (elapsed.TotalHours < 1) {
                return $"{(int)elapsed.TotalMinutes} min ago";
            }
            return $"{(int)elapsed.TotalHours} h ago";
        }

        private void StartFetchVesselInfo(Vessel vessel) {
            vesselInfoOutdated = false;
            vesselInfoFetching = true;
            vesselInfoText = "Checking vessel...";
            var requestBody = new Pb.VesselInfoRequest {
                BodySpec = ToProtobuf.To(vessel.mainBody),
                Vessel = ToProtobuf.To(vessel.BackupVessel())
            };
            StartCoroutine(
                Request.GetVesselInfoCoroutine(
                    requestBody,
                    response => {
                        vesselInfoFetching = false;
                        if (vessel == FlightGlobals.ActiveVessel) {
                            vesselInfoText = VesselInfoText(response);
                        }
                    },
                    failure => {
                        vesselInfoFetching = false;
                        vesselInfoText = $"Could not check vessel: {failure}";
                    }
                )
            );
        }

        private static string VesselInfoText(Pb.VesselInfoResponse info) {
            if (info.AlreadyUploaded) {
                return UploadedText(info.Votes);
            }
            return info.CanUpload ? "Not uploaded yet." : "Not valid for upload.";
        }

        private static string UploadedText(int tally) {
            return $"Uploaded, votes: {tally}";
        }

        private void OnVesselUploaded(Vessel vessel, int tally) {
            if (vessel == FlightGlobals.ActiveVessel) {
                vesselInfoText = UploadedText(tally);
            }
        }

        private void SettingsWindowFunction(int windowID) {
            GUILayout.BeginVertical();
            if (CloseButton()) {
                settingsOpen = false;
            }

            var config = KessleractConfig.Instance;

            config.UploadEnabled = GUILayout.Toggle(config.UploadEnabled, "Enable Upload");
            config.DownloadEnabled = GUILayout.Toggle(config.DownloadEnabled, "Enable Download");
            config.RadarPreview.Enabled = GUILayout.Toggle(config.RadarPreview.Enabled, "Enable Radar Preview");

            if (GUILayout.Button(advancedSettingsOpen ? "Hide Advanced Settings" : "Show Advanced Settings")) {
                advancedSettingsOpen = !advancedSettingsOpen;
            }
            if (GUILayout.Button(debugMenuOpen ? "Hide Debug Menu" : "Show Debug Menu")) {
                debugMenuOpen = !debugMenuOpen;
            }
            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        private void AdvancedSettingsWindowFunction(int windowID) {
            GUILayout.BeginVertical();
            if (CloseButton()) {
                advancedSettingsOpen = false;
            }

            var config = KessleractConfig.Instance;
            Group("General", () => {
                config.ServerUrl = TextRow("Server URL", config.ServerUrl);
                config.UploadIntervalSeconds = DoubleRow("Upload Interval (seconds)", config.UploadIntervalSeconds);
                config.DownloadIntervalSeconds = DoubleRow("Download Interval (seconds)", config.DownloadIntervalSeconds);
                config.MaxOrbitingVesselsPerBody = IntRow("Max Orbiting Vessels Per Body", config.MaxOrbitingVesselsPerBody);
                config.DownloadLandedVesselsEnabled = ToggleRow("Download Landed Vessels", config.DownloadLandedVesselsEnabled);
                config.MaxLandedVesselsPerBody = IntRow("Max Landed Vessels Per Body", config.MaxLandedVesselsPerBody);
            });
            Group("Discovery", () => {
                config.DiscoveryModeEnabled = ToggleRow("Discovery Mode", config.DiscoveryModeEnabled);
                config.LifeTime = IntRow("Life Time (seconds)", config.LifeTime);
                config.MaxLifeTime = IntRow("Max Life Time (seconds)", config.MaxLifeTime);
            });
            Group("Radar Preview", () => {
                var radar = config.RadarPreview;
                radar.RefreshIntervalSeconds = FloatRow("Refresh Interval (seconds)", radar.RefreshIntervalSeconds);
                radar.MaximumResolution = IntRow("Maximum Resolution (pixels)", radar.MaximumResolution);
                radar.MaximumResolutionDistanceKilometers = FloatRow("Maximum Resolution up to (km)", radar.MaximumResolutionDistanceKilometers);
                radar.MinimumResolution = IntRow("Minimum Resolution (pixels)", radar.MinimumResolution);
                radar.MinimumResolutionDistanceKilometers = FloatRow("Minimum Resolution from (km)", radar.MinimumResolutionDistanceKilometers);
                radar.ReferenceFrameSizeMeters = FloatRow("Distances apply to Image Width (m)", radar.ReferenceFrameSizeMeters);
                radar.MarginFraction = FloatRow("Margin per Side (0-0.45)", radar.MarginFraction);
                radar.MinimumReturn = FloatRow("Minimum Return", radar.MinimumReturn);
                radar.MaximumReturn = FloatRow("Maximum Return", radar.MaximumReturn);
                radar.NoiseMean = FloatRow("Noise Mean", radar.NoiseMean);
                radar.BloomStrength = FloatRow("Bloom Strength (0-1)", radar.BloomStrength);
                radar.BloomSigmaPixels = FloatRow("Bloom Sigma (pixels)", radar.BloomSigmaPixels);
                radar.ScanlineBrightness = FloatRow("Scanline Brightness", radar.ScanlineBrightness);
            });

            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        private static void DownloadButton(CelestialBody downloadingBody) {
            var selectedBody = FocusedBody() ?? FlightGlobals.currentMainBody;
            var isDownloading = downloadingBody != null;
            var label = isDownloading
                ? $"Downloading Abandoned Vehicles For {downloadingBody.displayName.LocalizeRemoveGender()}"
                : $"Download Abandoned Vehicles For {selectedBody.displayName.LocalizeRemoveGender()}";

            GUI.enabled = !isDownloading;
            if (GUILayout.Button(label)) {
                Client.Instance.StartDownloadFor(selectedBody);
            }
            GUI.enabled = true;
        }

        private static CelestialBody FocusedBody() {
            return MapView.MapIsEnabled ? PlanetariumCamera.fetch.target?.celestialBody : null;
        }

        private void DebugMenuWindowFunction(int windowID) {
            GUILayout.BeginVertical();
            if (CloseButton()) {
                debugMenuOpen = false;
            }

            if (GUILayout.Button("Upload Active Vessel")) {
                Client.Instance.StartUploadCurrentVehicle();
            }
            DownloadButton(Client.Instance.DownloadingBody);
            if (GUILayout.Button("Delete All Abandoned Vehicles")) {
                var vesselsToDelete = new List<Vessel>();
                foreach (var vessel in FlightGlobals.Vessels) {
                    var vesselHash = Naming.GetVesselHash(vessel);
                    if (vesselHash != -1) {
                        vesselsToDelete.Add(vessel);
                    }
                }

                foreach (var vessel in vesselsToDelete) {
                    vessel.Die();
                }
            }

            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        private bool CloseButton() {
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            var clicked = GUILayout.Button(closeIcon, GUILayout.Width(24), GUILayout.Height(24));
            GUILayout.EndHorizontal();
            return clicked;
        }

        private void Group(string title, Action content) {
            var collapsed = collapsedGroups.Contains(title);
            if (GUILayout.Button((collapsed ? "+ " : "- ") + title)) {
                if (collapsed) {
                    collapsedGroups.Remove(title);
                }
                else {
                    collapsedGroups.Add(title);
                }
                advancedSettingsRect.height = 0;
            }
            if (!collapsed) {
                content();
            }
        }

        private string TextRow(string label, string value) {
            return Row(label, () => GUILayout.TextField(value, GUILayout.Width(InputColumnWidth)));
        }

        private bool ToggleRow(string label, bool value) {
            return Row(label, () => GUILayout.Toggle(value, "", GUILayout.Width(InputColumnWidth)));
        }

        private double DoubleRow(string label, double value) {
            var text = NumberRow(label, value.ToString(CultureInfo.InvariantCulture));
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : value;
        }

        private float FloatRow(string label, float value) {
            var text = NumberRow(label, value.ToString(CultureInfo.InvariantCulture));
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : value;
        }

        private int IntRow(string label, int value) {
            var text = NumberRow(label, value.ToString(CultureInfo.InvariantCulture));
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : value;
        }

        // Keeps the typed text between frames, so intermediate input like "0." is not replaced by the parsed value
        private string NumberRow(string label, string currentValue) {
            var text = TextRow(label, fieldTexts.TryGetValue(label, out var typed) ? typed : currentValue);
            fieldTexts[label] = text;
            return text;
        }

        private static T Row<T>(string label, Func<T> input) {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(LabelColumnWidth));
            var value = input();
            GUILayout.EndHorizontal();
            return value;
        }

        private void OnOpen() {
            open = true;
            vesselInfoOutdated = true;
        }

        private void OnClose() {
            open = false;
            settingsOpen = false;
            advancedSettingsOpen = false;
            debugMenuOpen = false;
        }

        private void OnShowUI() {
            visible = true;
        }

        private void OnHideUI() {
            visible = false;
        }

        private void MarkOutdated(Vessel vessel) {
            if (vessel == FlightGlobals.ActiveVessel) {
                vesselInfoOutdated = true;
            }
        }
    }
}