using Microsoft.Web.WebView2.Core;
using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace ArcGISPro2GoogleEarthPro
{
    /// <summary>
    /// Interaction logic for PaneEarthWeb.xaml. Hosts Google Earth on the Web in a WebView2 control and moves its camera on request.
    /// </summary>
    public partial class PaneEarthWebView : UserControl
    {
        private const string EarthBaseUrl = "https://earth.google.com/web/";
        private const string DefaultPath = "@39.8283,-98.5795,0a,4000000d,35y,0h,0t,0r"; // Continental US

        /// <summary>
        /// The live pane instance (ArcGIS Pro creates the view once and reuses it).
        /// </summary>
        internal static PaneEarthWebView Current { get; private set; }

        private bool _initStarted;
        private bool _earthLoaded;
        // Latest camera path requested before Google Earth finished loading.
        private string _pendingPath;

        public PaneEarthWebView()
        {
            InitializeComponent();
            Current = this;
        }

        private async void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (_initStarted) return;
            _initStarted = true;

            try
            {
                // Use our own profile folder so Earth's settings (dismissed tips, optional sign-in) persist between sessions.
                string dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArcGISPro2GoogleEarthPro", "EarthWeb");
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, dataFolder);
                await EarthBrowser.EnsureCoreWebView2Async(env);
                EarthBrowser.CoreWebView2.NavigationCompleted += EarthBrowser_NavigationCompleted;

                // Open Earth directly at the requested spot (if any) so it doesn't load the whole globe first.
                EarthBrowser.CoreWebView2.Navigate(EarthBaseUrl + (_pendingPath ?? DefaultPath));
                _pendingPath = null;
            }
            catch (Exception ex)
            {
                StatusText.Text = "Couldn't start the web view for Google Earth: " + ex.Message;
            }
        }

        private async void EarthBrowser_NavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (!e.IsSuccess)
            {
                StatusText.Text = $"Google Earth failed to load ({e.WebErrorStatus}). Check the internet connection and press Start again.";
                EarthBrowser.Visibility = Visibility.Hidden;
                return;
            }

            StatusText.Visibility = Visibility.Collapsed;
            EarthBrowser.Visibility = Visibility.Visible;

            if (_earthLoaded) return;
            _earthLoaded = true;

            // Give Earth's app a moment to start before sending any move that arrived while it was loading.
            await Task.Delay(3000);
            if (_pendingPath != null)
            {
                await MoveInPage(_pendingPath);
                _pendingPath = null;
            }
        }

        /// <summary>
        /// Width / height of the Earth view, used to work out how much ground it shows horizontally.
        /// </summary>
        internal double ViewAspect =>
            EarthBrowser.ActualWidth > 0 && EarthBrowser.ActualHeight > 0 ? EarthBrowser.ActualWidth / EarthBrowser.ActualHeight : 1.6;

        /// <summary>
        /// Moves the Google Earth camera to look straight down at the given point (ground elevation in meters above sea level)
        /// from the given distance (meters).
        /// </summary>
        internal async void FlyTo(double lat, double lon, double groundElevationMeters, double rangeMeters)
        {
            string path = string.Format(CultureInfo.InvariantCulture, "@{0:F6},{1:F6},{2:F1}a,{3:F0}d,35y,0h,0t,0r", lat, lon, groundElevationMeters, rangeMeters);

            if (!_earthLoaded)
            {
                _pendingPath = path;
                return;
            }
            await MoveInPage(path);
        }

        /// <summary>
        /// Changes the page's address in place and signals the change; Earth follows it without reloading.
        /// This relies on undocumented Google Earth behavior (verified 2026-10-13), so it could change with a Google update.
        /// </summary>
        private async Task MoveInPage(string path)
        {
            string js = $"history.pushState(null, '', '/web/{path}'); window.dispatchEvent(new PopStateEvent('popstate', {{ state: null }}));";
            try
            {
                await EarthBrowser.ExecuteScriptAsync(js);
            }
            catch (Exception)
            {
                // The page is mid-navigation or the pane is closing; the next map change will try again.
            }
        }
    }
}
