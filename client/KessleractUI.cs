using System;
using System.Collections;
using System.Globalization;
using UnityEngine;
using KSP.UI.Screens;
using static KSP.UI.Screens.ApplicationLauncher;
using System.Collections.Generic;
using System.Linq;

namespace Kessleract {

    [KSPAddon(KSPAddon.Startup.FlightAndKSC, false)]
    public class KessleractUI : MonoBehaviour {

        public static KessleractUI Instance { get; private set; }

        private const string InputLockId = "KessleractUI";
        private bool inputLocked = false;

        // false when entire UI is hidden by pressing F2
        private bool visible = true;

        // true when the window is opened from the toolbar
        private bool open = false;

        // true when the respective window is opened
        private bool settingsOpen = false;
        private bool debugMenuOpen = false;

        private ApplicationLauncherButton toolbarButton;
        private readonly int mainGuid = Guid.NewGuid().GetHashCode();
        private readonly int settingsGuid = Guid.NewGuid().GetHashCode();
        private readonly int debugMenuGuid = Guid.NewGuid().GetHashCode();
        private Rect mainRect = new Rect(400, 100, 300, 0);
        private const float MainWindowWidth = 300;
        private Rect settingsRect = new Rect(740, 100, 200, 0);
        private const float LabelColumnWidth = 300;
        private const float InputColumnWidth = 180;
        private Rect debugMenuRect = new Rect(1270, 100, 200, 0);

        private readonly Texture icon = GameDatabase.Instance.GetTexture("KessleractClient/Textures/logo", false);
        private readonly Texture settingsIcon = GameDatabase.Instance.GetTexture("KessleractClient/Textures/options_w", false);
        private readonly Texture closeIcon = GameDatabase.Instance.GetTexture("KessleractClient/Textures/close_w", false);

        private bool vesselInfoOutdated = true;
        private bool vesselInfoFetching = false;
        private string vesselInfoText = "";
        private readonly Dictionary<string, string> fieldTexts = new Dictionary<string, string>();
        private readonly HashSet<string> expandedGroups = new HashSet<string>();
        private readonly Dictionary<Vessel, string> voteStatuses = new Dictionary<Vessel, string>();
        private GUIStyle headerStyle;

        public IEnumerator Start() {
            Instance = this;
            GameEvents.onShowUI.Add(OnShowUI);
            GameEvents.onHideUI.Add(OnHideUI);
            GameEvents.onVesselChange.Add(MarkOutdated);
            GameEvents.onVesselWasModified.Add(MarkOutdated);
            Client.ActiveVesselUploaded += OnVesselUploaded;

            yield return new WaitUntil(() => ApplicationLauncher.Ready);
            toolbarButton = ApplicationLauncher
                .Instance
                .AddModApplication(
                    OnOpen,
                    OnClose,
                    null,
                    null,
                    null,
                    null,
                    AppScenes.FLIGHT | AppScenes.MAPVIEW | AppScenes.SPACECENTER | AppScenes.TRACKSTATION,
                    icon
                );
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

            SetInputLock(false);
            if (toolbarButton != null) {
                ApplicationLauncher.Instance.RemoveModApplication(toolbarButton);
            }
        }

        private bool IsShown() {
            return visible && open;
        }

        private bool IsDebugMenuShown() {
            return visible && debugMenuOpen;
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
            if (IsDebugMenuShown()) {
                debugMenuRect = GUILayout.Window(debugMenuGuid, debugMenuRect, DebugMenuWindowFunction, "Kessleract Debug Menu");
            }
            if (Event.current.type == EventType.Repaint) {
                SetInputLock(ShownWindows().Any(window => window.Contains(Event.current.mousePosition)));
            }
        }

        private IEnumerable<Rect> ShownWindows() {
            if (IsShown()) {
                yield return mainRect;
            }
            if (IsSettingsShown()) {
                yield return settingsRect;
            }
            if (IsDebugMenuShown()) {
                yield return debugMenuRect;
            }
        }

        // Clicks on the windows also reach the buildings and vessels behind them
        private void SetInputLock(bool locked) {
            if (locked == inputLocked) {
                return;
            }
            inputLocked = locked;
            if (locked) {
                InputLockManager.SetControlLock(ControlTypes.KSC_ALL | ControlTypes.TRACKINGSTATION_ALL, InputLockId);
            }
            else {
                InputLockManager.RemoveControlLock(InputLockId);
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
                if (HighLogic.LoadedSceneIsFlight) {
                    GUILayout.Label(UploadStatusText(config.UploadEnabled, Client.Instance.LastUpload));
                }
                GUILayout.Label(DownloadStatusText(config.AnyAmbientDownloadEnabled, AmbientDownloads.Instance.LastDownload));
            });
            if (HighLogic.LoadedSceneIsFlight) {
                VesselSections();
            }

            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        private void VesselSections() {
            Section("Current Vessel", () => {
                GUILayout.Label(vesselInfoText);
            });

            Section("Nearby Abandoned Vessels", () => {
                var nearbyAbandoned = FlightGlobals.VesselsLoaded.Where(vessel => KessleractVessel.Of(vessel).IsAbandoned).ToList();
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
            Group("General", () => {
                config.UploadEnabled = ToggleRow("Enable uploading of active vessel", config.UploadEnabled);
                config.DownloadOrbitalEnabled = ToggleRow("Enable downloading of orbital ambient vessels", config.DownloadOrbitalEnabled);
                config.AllowLenientDownloadForAmbientOrbital = ToggleRow("Allow lenient download for orbital ambient vessels", config.AllowLenientDownloadForAmbientOrbital);
                config.MaxOrbitingVesselsPerBody = IntRow("Max orbital ambient vessels per body", config.MaxOrbitingVesselsPerBody);
                config.MinOrbitalVesselDistanceMeters = DoubleRow("Min orbital ambient vessel distance (m)", config.MinOrbitalVesselDistanceMeters);
                config.DownloadLandedEnabled = ToggleRow("Enable downloading of landed ambient vessels", config.DownloadLandedEnabled);
                config.MaxLandedVesselsPerBody = IntRow("Max landed ambient vessels per body", config.MaxLandedVesselsPerBody);
                config.MinLandedVesselDistanceMeters = DoubleRow("Min landed ambient vessel distance (m)", config.MinLandedVesselDistanceMeters);
                config.DownloadForRescueContractsEnabled = ToggleRow("Enable replacing rescue contract vessels", config.DownloadForRescueContractsEnabled);
                config.ServerUrl = TextRow("Server URL", config.ServerUrl);
                config.UploadIntervalSeconds = DoubleRow("Upload interval (seconds)", config.UploadIntervalSeconds);
                config.BlockedUploadCheckIntervalSeconds = DoubleRow("Blocked upload check interval (seconds)", config.BlockedUploadCheckIntervalSeconds);
                config.DownloadIntervalSeconds = DoubleRow("Download interval (seconds)", config.DownloadIntervalSeconds);
            });
            Group("Discovery", () => {
                config.DiscoveryModeEnabled = ToggleRow("Enable discovery mode", config.DiscoveryModeEnabled);
                config.MinLifeTimeKerbinDays = DoubleRow("Min life time (Kerbin days)", config.MinLifeTimeKerbinDays);
                config.MaxLifeTimeKerbinDays = DoubleRow("Max life time (Kerbin days)", config.MaxLifeTimeKerbinDays);
            });
            Group("Resources", () => {
                var levels = config.ResourceLevels;
                levels.DepletionEnabled = ToggleRow("Partially deplete resources in ambient vessels", levels.DepletionEnabled);
                levels.AverageVesselLevelPercent = DoubleRow("Average level per vessel (%)", levels.AverageVesselLevelPercent);
                levels.VesselLevelSkew = DoubleRow("Vessel level skew", levels.VesselLevelSkew);
                levels.PartVariationPercent = DoubleRow("Part variation (+-%)", levels.PartVariationPercent);
                levels.PartVariationWavelengthPercent = DoubleRow("Part variation wavelength (% of vessel size)", levels.PartVariationWavelengthPercent);
            });
            Group("Loot", () => {
                config.LootEnabled = ToggleRow("Enable loot in ambient vessels", config.LootEnabled);
                config.LootChancePerSlotPercent = DoubleRow("Loot chance per inventory slot (%)", config.LootChancePerSlotPercent);
            });
            Group("Radar Preview", () => {
                var radar = config.RadarPreview;
                radar.Enabled = ToggleRow("Enable radar preview", radar.Enabled);
                radar.RefreshIntervalSeconds = FloatRow("Refresh interval (seconds)", radar.RefreshIntervalSeconds);
                radar.MaximumResolution = IntRow("Maximum resolution (pixels)", radar.MaximumResolution);
                radar.MaximumResolutionDistanceKilometers = FloatRow("Maximum resolution up to (km)", radar.MaximumResolutionDistanceKilometers);
                radar.MinimumResolution = IntRow("Minimum resolution (pixels)", radar.MinimumResolution);
                radar.MinimumResolutionDistanceKilometers = FloatRow("Minimum resolution from (km)", radar.MinimumResolutionDistanceKilometers);
                radar.ReferenceFrameSizeMeters = FloatRow("Distances apply to image width (m)", radar.ReferenceFrameSizeMeters);
                radar.MarginFraction = FloatRow("Margin per side (0-0.45)", radar.MarginFraction);
                radar.MinimumReturn = FloatRow("Minimum return", radar.MinimumReturn);
                radar.MaximumReturn = FloatRow("Maximum return", radar.MaximumReturn);
                radar.NoiseMean = FloatRow("Noise mean", radar.NoiseMean);
                radar.BloomStrength = FloatRow("Bloom strength (0-1)", radar.BloomStrength);
                radar.BloomSigmaPixels = FloatRow("Bloom sigma (pixels)", radar.BloomSigmaPixels);
                radar.ScanlineBrightness = FloatRow("Scanline brightness", radar.ScanlineBrightness);
            });

            if (GUILayout.Button(debugMenuOpen ? "Hide Debug Menu" : "Show Debug Menu")) {
                debugMenuOpen = !debugMenuOpen;
            }
            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        private static void DownloadButton(CelestialBody downloadingBody) {
            var selectedBody = FocusedBody() ?? (HighLogic.LoadedSceneIsFlight ? FlightGlobals.currentMainBody : FlightGlobals.GetHomeBody());
            var isDownloading = downloadingBody != null;
            var label = isDownloading
                ? $"Downloading Abandoned Vessels For {downloadingBody.displayName.LocalizeRemoveGender()}"
                : $"Download Abandoned Vessels For {selectedBody.displayName.LocalizeRemoveGender()}";

            GUI.enabled = !isDownloading;
            if (GUILayout.Button(label)) {
                AmbientDownloads.Instance.StartDownloadFor(selectedBody);
            }
            GUI.enabled = true;
        }

        private static CelestialBody FocusedBody() {
            var isMapShown = MapView.MapIsEnabled || HighLogic.LoadedScene == GameScenes.TRACKSTATION;
            return isMapShown ? PlanetariumCamera.fetch.target?.celestialBody : null;
        }

        private void DebugMenuWindowFunction(int windowID) {
            GUILayout.BeginVertical();
            if (CloseButton()) {
                debugMenuOpen = false;
            }

            if (HighLogic.LoadedSceneIsFlight && GUILayout.Button("Upload Active Vessel")) {
                Client.Instance.StartUploadCurrentVessel();
            }
            DownloadButton(AmbientDownloads.Instance.DownloadingBody);
            if (GUILayout.Button("Delete All Abandoned Vessels")) {
                var vesselsToDelete = FlightGlobals.Vessels.Where(vessel => KessleractVessel.Of(vessel).IsAbandoned).ToList();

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
            var expanded = expandedGroups.Contains(title);
            // As wide as the content, so the window does not grow when a group is expanded
            if (GUILayout.Button((expanded ? "- " : "+ ") + title, GUILayout.MinWidth(RowWidth))) {
                if (expanded) {
                    expandedGroups.Remove(title);
                }
                else {
                    expandedGroups.Add(title);
                }
                settingsRect.height = 0;
            }
            if (expanded) {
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

        private static float RowWidth =>
            LabelColumnWidth + Mathf.Max(GUI.skin.label.margin.right, GUI.skin.textField.margin.left) + InputColumnWidth;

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

    // KSP only supports one startup option per class, and none of them covers all scenes with vessels
    [KSPAddon(KSPAddon.Startup.TrackingStation, false)]
    public class TrackingStationKessleractUI : KessleractUI { }
}
