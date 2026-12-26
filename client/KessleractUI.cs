using System;
using System.Collections;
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
        private const ControlTypes InputBehindWindows =
            ControlTypes.KSC_ALL | ControlTypes.TRACKINGSTATION_ALL | ControlTypes.MAP_UI | ControlTypes.CAMERACONTROLS;
        private bool inputLocked = false;

        // false when entire UI is hidden by pressing F2
        private bool visible = true;

        // true when the window is opened from the toolbar
        private bool open = false;

        // true when the respective window is opened
        private bool debugMenuOpen = false;

        private ApplicationLauncherButton toolbarButton;
        private readonly int mainGuid = Guid.NewGuid().GetHashCode();
        private readonly int debugMenuGuid = Guid.NewGuid().GetHashCode();
        private Rect mainRect = new Rect(400, 100, 300, 0);
        private const float MainWindowWidth = 300;
        private SettingsWindow settingsWindow;
        private Rect debugMenuRect = new Rect(1200, 100, 200, 0);

        private readonly Texture icon = GameDatabase.Instance.GetTexture("KessleractClient/Textures/logo", false);
        private readonly Texture settingsIcon = GameDatabase.Instance.GetTexture("KessleractClient/Textures/options_w", false);
        private readonly Texture closeIcon = GameDatabase.Instance.GetTexture("KessleractClient/Textures/close_w", false);

        private bool vesselInfoOutdated = true;
        private bool vesselInfoFetching = false;
        private string vesselInfoText = "";
        private readonly Dictionary<Vessel, string> voteStatuses = new Dictionary<Vessel, string>();
        private GUIStyle headerStyle;

        public void Awake() {
            settingsWindow = new SettingsWindow(DrawDebugMenuToggle);
        }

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
            return visible && settingsWindow.IsOpen;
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
                settingsWindow.Draw();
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
                yield return settingsWindow.Rect;
            }
            if (IsDebugMenuShown()) {
                yield return debugMenuRect;
            }
        }

        // Clicks and scrolling on the windows also reach the buildings, vessels and orbits behind them
        private void SetInputLock(bool locked) {
            if (locked == inputLocked) {
                return;
            }
            inputLocked = locked;
            if (locked) {
                InputLockManager.SetControlLock(InputBehindWindows, InputLockId);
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
                settingsWindow.IsOpen = true;
            }
            GUILayout.EndHorizontal();

            Section("Status", () => {
                if (HighLogic.LoadedSceneIsFlight) {
                    GUILayout.Label(UploadStatusText(KessleractConfig.Settings.General.UploadEnabled, Client.Instance.LastUpload));
                }
                GUILayout.Label(DownloadStatusText(KessleractConfig.Instance.AnyAmbientDownloadEnabled, AmbientDownloads.Instance.LastDownload));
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

        private void DrawDebugMenuToggle() {
            if (GUILayout.Button(debugMenuOpen ? "Hide Debug Menu" : "Show Debug Menu")) {
                debugMenuOpen = !debugMenuOpen;
            }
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

        private void OnOpen() {
            open = true;
            vesselInfoOutdated = true;
        }

        private void OnClose() {
            open = false;
            settingsWindow.IsOpen = false;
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
