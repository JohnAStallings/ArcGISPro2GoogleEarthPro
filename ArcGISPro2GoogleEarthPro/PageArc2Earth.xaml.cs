using ArcGIS.Core.Geometry;
using ArcGIS.Desktop.Framework;
using ArcGIS.Desktop.Mapping;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ArcGISPro2GoogleEarthPro
{
    /// <summary>
    /// Interaction logic for PageArc2Earth.xaml
    /// </summary>
    public partial class PageArc2Earth : Page
    {
        private A2E a2e = A2E.GetInstance();

        // Timer to poll for map view extent changes. Static so Stop still reaches a running sync
        // after the Tool Viewer re-creates this page.
        private static DispatcherTimer _viewUpdateTimer;
        // Keep track of the previous extent so we only update on change.
        private static Envelope _previousExtent;

        // Fields of view measured on 2026-10-13 by photographing a known 1 km square / known road offsets:
        // Google Earth Pro uses a fixed 60° horizontal field of view (vertical depends on the window shape).
        private const double EarthProHorizontalFovDegrees = 60.0;
        // Google Earth on the Web uses a fixed vertical field of view (~36.7° effective for "35y"), whatever the window shape.
        private const double EarthWebVerticalFovDegrees = 36.7;

        // Sequence number so a slow elevation lookup can't move Earth Web back to an older view.
        private static int _earthWebRequest;

        // The open About window, if any.
        private static AboutWindow _aboutWindow;

        public PageArc2Earth()
        {
            InitializeComponent();
        }

        private void PageLoaded(object sender, RoutedEventArgs e)
        {
            DataContext = a2e;
            ThemeFollowPro.IsChecked = ToolTheme.Mode == ToolThemeMode.FollowPro;
            ThemeLight.IsChecked = ToolTheme.Mode == ToolThemeMode.Light;
            ThemeDark.IsChecked = ToolTheme.Mode == ToolThemeMode.Dark;
        }

        private void Theme_Click(object sender, RoutedEventArgs e)
        {
            ToolTheme.Mode = sender == ThemeLight ? ToolThemeMode.Light
                : sender == ThemeDark ? ToolThemeMode.Dark
                : ToolThemeMode.FollowPro;
        }

        private void EarthWebZoomSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            // Forget the last extent so the next timer tick re-sends the view with the new zoom.
            if (a2e.IsSyncing && a2e.UseEarthWeb)
                _previousExtent = null;
        }

        private async void StartButton_Click(object sender, RoutedEventArgs e)
        {
            if (MapView.Active == null)
            {
                MessageBox.Show("No active map view detected! Please open a map before starting synchronization.",
                        "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            SetSyncing(true);

            if (a2e.UseEarthWeb)
            {
                // Google Earth on the Web lives in its own dockpane inside Pro.
                PaneEarthWebViewModel.Show();
                StartPolling();
                return;
            }

            // Check if Google Earth is running.
            var processExists = Process.GetProcessesByName("googleearth").Any();
            if (!processExists)
            {
                try
                {
                    a2e.WatchingYou = "Opening Google Earth Pro...";
                    Process.Start(@"C:\Program Files\Google\Google Earth Pro\client\googleearth.exe");
                    //Delay 5 seconds
                    await Task.Delay(5000);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to open Google Earth: {ex.Message}");
                    SetSyncing(false);
                    return;
                }

                // Stop may have been pressed while Google Earth was starting up.
                if (!a2e.IsSyncing) return;
                SetSyncing(true);
            }
            // Start polling the active map view.
            StartPolling();
        }

        /// <summary>
        /// Records whether a sync is running and updates the status text to match (the Start button follows IsSyncing).
        /// </summary>
        private void SetSyncing(bool syncing)
        {
            a2e.IsSyncing = syncing;
            a2e.WatchingYou = !syncing ? A2E.ReadyStatus
                : a2e.UseEarthWeb ? "Tracking: Earth Web is following your map."
                : "Tracking: Earth Pro is following your map.";
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            SetSyncing(false);

            // Stop polling for view updates.
            StopPolling();
        }

        private void AboutButton_Click(object sender, RoutedEventArgs e)
        {
            // Not modal, so the instructions can stay open while the tool is used.
            if (_aboutWindow == null)
            {
                _aboutWindow = new AboutWindow { Owner = FrameworkApplication.Current.MainWindow };
                _aboutWindow.Closed += (s, args) => _aboutWindow = null;
                _aboutWindow.Show();
            }
            else
            {
                _aboutWindow.Activate();
            }
        }

        private void KyperLink_Click(object sender, RoutedEventArgs e)
        {
            WebLink.Open(WebLink.KyperWebsite);
        }

        /// <summary>
        /// Starts a DispatcherTimer to poll for extent changes every 500ms.
        /// </summary>
        private void StartPolling()
        {
            if (_viewUpdateTimer == null)
            {
                _viewUpdateTimer = new DispatcherTimer();
                _viewUpdateTimer.Interval = TimeSpan.FromMilliseconds(500);
                _viewUpdateTimer.Tick += ViewUpdateTimer_Tick;
            }
            _viewUpdateTimer.Start();
        }

        /// <summary>
        /// Stops the DispatcherTimer and resets the previously observed extent.
        /// </summary>
        private void StopPolling()
        {
            _viewUpdateTimer?.Stop();
            _previousExtent = null;
        }

        /// <summary>
        /// Checks if the map extent has changed. If so, updates Google Earth's view.
        /// </summary>
        private void ViewUpdateTimer_Tick(object sender, EventArgs e)
        {
            if (MapView.Active == null)
                return;

            // Bring the Earth Web pane back if it was closed while a sync is still running.
            if (a2e.UseEarthWeb && !PaneEarthWebViewModel.IsShown())
            {
                PaneEarthWebViewModel.Show();
                _previousExtent = null; // Re-send the current view once it's back.
            }

            Envelope currentExtent = MapView.Active.Extent;

            if (_previousExtent == null || !AreEnvelopesEqual(_previousExtent, currentExtent))
            {
                _previousExtent = currentExtent;
                if (a2e.UseEarthWeb)
                    SyncEarthWebView(currentExtent);
                else
                    SyncGoogleEarthView(currentExtent);
            }
        }

        /// <summary>
        /// Moves Google Earth on the Web (in the Earth Web dockpane) to the same center as the Pro map, with the camera
        /// far enough back that Earth shows the whole Pro map extent (both its width and its height).
        /// </summary>
        private async void SyncEarthWebView(Envelope extent)
        {
            PaneEarthWebView earth = PaneEarthWebView.Current;
            if (extent == null || earth == null) return;

            int request = ++_earthWebRequest;
            MapPoint wgs84Center = GetViewCenterWgs84();

            // Earth Web's vertical coverage is fixed by its FOV; its horizontal coverage depends on the pane's shape.
            double neededHeight = Math.Max(GetViewHeightMeters(extent), GetViewWidthMeters(extent) / earth.ViewAspect);
            double range = neededHeight / (2 * Math.Tan(EarthWebVerticalFovDegrees / 2 * Math.PI / 180)) * a2e.EarthWebZoom;

            // Earth Web measures the camera distance from the altitude we give it (above sea level), not from the ground,
            // so pass the ground elevation or the camera ends up too close over high terrain.
            double groundElevation = await GetGroundElevationMetersAsync();
            if (request != _earthWebRequest) return; // A newer view was requested while we waited.

            earth.FlyTo(wgs84Center.Y, wgs84Center.X, groundElevation, Math.Max(range, 50));
        }

        /// <summary>
        /// Ground elevation (meters) at the map center from the map's ground elevation surface, or 0 if the map has none.
        /// </summary>
        private static async Task<double> GetGroundElevationMetersAsync()
        {
            try
            {
                MapView view = MapView.Active;
                if (view == null) return 0;
                MapPoint center = MapPointBuilderEx.CreateMapPoint(view.Camera.X, view.Camera.Y, view.Map.SpatialReference);
                SurfaceZsResult result = await view.Map.GetZsFromSurfaceAsync(center);
                if (result.Status == SurfaceZsResultStatus.Ok && result.Geometry is MapPoint withZ && !double.IsNaN(withZ.Z))
                    return withZ.Z;
            }
            catch (Exception)
            {
                // No ground surface on this map (or the elevation service is unreachable); fall back to sea level.
            }
            return 0;
        }

        /// <summary>
        /// Ground distance (meters) from the bottom to the top of the extent, measured through its center.
        /// Works for any map spatial reference, projected or geographic.
        /// </summary>
        private static double GetViewHeightMeters(Envelope extent)
        {
            double midX = (extent.XMin + extent.XMax) / 2;
            return GeodesicMeters(extent, midX, extent.YMin, midX, extent.YMax);
        }

        /// <summary>
        /// Ground distance (meters) from the left to the right of the extent, measured through its center.
        /// </summary>
        private static double GetViewWidthMeters(Envelope extent)
        {
            double midY = (extent.YMin + extent.YMax) / 2;
            return GeodesicMeters(extent, extent.XMin, midY, extent.XMax, midY);
        }

        private static double GeodesicMeters(Envelope extent, double x1, double y1, double x2, double y2)
        {
            Polyline line = PolylineBuilderEx.CreatePolyline(new[]
            {
                MapPointBuilderEx.CreateMapPoint(x1, y1, extent.SpatialReference),
                MapPointBuilderEx.CreateMapPoint(x2, y2, extent.SpatialReference)
            }, extent.SpatialReference);
            return GeometryEngine.Instance.GeodesicLength(line);
        }

        /// <summary>
        /// Updates Google Earth's view by creating a KML file based on the current ArcGIS Pro extent.
        /// The KML file is stored in a folder called "A2E" within the user's Documents folder.
        /// This version projects the center point to WGS84 (decimal degrees) and sets the range so Google Earth shows the same width of ground as the map.
        /// </summary>
        private void SyncGoogleEarthView(Envelope extent)
        {
            if (extent == null) return;

            MapPoint wgs84Center = GetViewCenterWgs84();
            double centerLon = wgs84Center.X;
            double centerLat = wgs84Center.Y;

            // Earth Pro shows a fixed 60° horizontally, so back the camera off until Earth's width matches the Pro map's width.
            // (LookAt range is measured from the ground here, so terrain elevation doesn't matter.)
            double currentRange = GetViewWidthMeters(extent) / (2 * Math.Tan(EarthProHorizontalFovDegrees / 2 * Math.PI / 180));

            // Build the KML snippet using the projected center and dynamic range.
            string kml = string.Format(CultureInfo.InvariantCulture, @"<kml xmlns=""http://www.opengis.net/kml/2.2"">
                    <Placemark>
                        <name>Current View</name>
                        <LookAt>
                        <longitude>{0}</longitude>
                        <latitude>{1}</latitude>
                        <altitude>0</altitude>
                        <range>{2}</range>
                        <tilt>0</tilt>
                        <heading>0</heading>
                        </LookAt>
                    </Placemark>
                    </kml>", centerLon, centerLat, currentRange);

            // Determine the path to the Documents\A2E folder.
            string documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string folderPath = System.IO.Path.Combine(documentsPath, "A2E");

            // Create the directory if it doesn't already exist.
            if (!System.IO.Directory.Exists(folderPath))
            {
                System.IO.Directory.CreateDirectory(folderPath);
            }

            // Define the path to the KML file.
            string kmlPath = System.IO.Path.Combine(folderPath, "update_view.kml");

            try
            {
                // Write the KML file.
                System.IO.File.WriteAllText(kmlPath, kml);

                // Use ProcessStartInfo with UseShellExecute = true so that the file opens in its default application (Google Earth).
                ProcessStartInfo startInfo = new ProcessStartInfo(kmlPath)
                {
                    UseShellExecute = true
                };
                Process.Start(startInfo);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to update Google Earth view: " + ex.Message);
            }
        }

        /// <summary>
        /// Returns the center of the active map view projected to WGS84 (decimal degrees).
        /// </summary>
        private MapPoint GetViewCenterWgs84()
        {
            // Create the center point with the map's native spatial reference.
            MapPoint centerPoint = MapPointBuilderEx.CreateMapPoint(
                MapView.Active.Camera.X,
                MapView.Active.Camera.Y,
                MapView.Active.Map.SpatialReference);

            // Project the center to WGS84 so the coordinates are in decimal degrees.
            return GeometryEngine.Instance.Project(centerPoint, SpatialReferences.WGS84) as MapPoint;
        }

        /// <summary>
        /// Opens the default browser to Google Maps with a pin at the same location sent to Google Earth.
        /// From there the user can click the Street View thumbnail (or drag the Pegman) to step into Street View.
        /// </summary>
        private void GoogleMapsButton_Click(object sender, RoutedEventArgs e)
        {
            if (MapView.Active == null)
            {
                MessageBox.Show("No active map view detected! Please open a map before opening Google Maps.",
                        "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                MapPoint wgs84Center = GetViewCenterWgs84();
                string lat = wgs84Center.Y.ToString("F6", CultureInfo.InvariantCulture);
                string lon = wgs84Center.X.ToString("F6", CultureInfo.InvariantCulture);
                string url = $"https://www.google.com/maps/search/?api=1&query={lat},{lon}";

                // UseShellExecute = true opens the URL in the system default browser.
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to open Google Maps: " + ex.Message);
            }
        }

        /// <summary>
        /// Determines whether two envelopes are effectively equal by comparing their coordinates with a small tolerance.
        /// </summary>
        private bool AreEnvelopesEqual(Envelope env1, Envelope env2)
        {
            if (env1 == null || env2 == null)
                return false;

            double tolerance = 0.000000001; // Updated tolerance value.
            return (Math.Abs(env1.XMin - env2.XMin) < tolerance &&
                    Math.Abs(env1.YMin - env2.YMin) < tolerance &&
                    Math.Abs(env1.XMax - env2.XMax) < tolerance &&
                    Math.Abs(env1.YMax - env2.YMax) < tolerance);
        }
    }

    public class A2E : INotifyPropertyChanged
    {
        private static A2E Instance = new A2E();
        private A2E() { }
        public static A2E GetInstance() { if (Instance == null) { Instance = new A2E(); } return Instance; }
        public event PropertyChangedEventHandler PropertyChanged;
        private void NotifyPropertyChanged([CallerMemberName] String propertyName = "")
        { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName)); }

        internal const string ReadyStatus = "Ready. Press Start to begin tracking.";

        string _WatchingYou = ReadyStatus;

        public string WatchingYou
        {
            get { return _WatchingYou; }
            set { _WatchingYou = value; NotifyPropertyChanged(); }
        }

        bool _UseEarthWeb = false;

        /// <summary>
        /// Toggle position: false = Google Earth Pro (desktop app), true = Google Earth on the Web (dockpane in Pro).
        /// </summary>
        public bool UseEarthWeb
        {
            get { return _UseEarthWeb; }
            set { _UseEarthWeb = value; NotifyPropertyChanged(); }
        }

        bool _IsSyncing = false;

        /// <summary>
        /// True between Start and Stop. The toggle is locked while syncing.
        /// </summary>
        public bool IsSyncing
        {
            get { return _IsSyncing; }
            set { _IsSyncing = value; NotifyPropertyChanged(); NotifyPropertyChanged(nameof(IsNotSyncing)); }
        }

        public bool IsNotSyncing => !_IsSyncing;

        // Calibrated by eye against ArcGIS Pro on 2026-10-13.
        private const double DefaultEarthWebZoom = 1.65;

        double _EarthWebZoom = LoadEarthWebZoom();

        /// <summary>
        /// User calibration for Earth Web's camera distance: 1 = calculated, higher = farther out. Remembered between sessions.
        /// </summary>
        public double EarthWebZoom
        {
            get { return _EarthWebZoom; }
            set
            {
                _EarthWebZoom = value;
                NotifyPropertyChanged();
                try
                {
                    Properties.Settings.Default.EarthWebZoom = value;
                    Properties.Settings.Default.Save();
                }
                catch (Exception)
                {
                    // Not being able to save the preference shouldn't interrupt syncing.
                }
            }
        }

        private static double LoadEarthWebZoom()
        {
            try
            {
                double saved = Properties.Settings.Default.EarthWebZoom;
                return saved >= 0.5 && saved <= 3.0 ? saved : DefaultEarthWebZoom;
            }
            catch (Exception)
            {
                return DefaultEarthWebZoom;
            }
        }
    }
}
