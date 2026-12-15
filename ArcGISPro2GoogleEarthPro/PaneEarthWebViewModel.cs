using ArcGIS.Desktop.Framework;
using ArcGIS.Desktop.Framework.Contracts;

namespace ArcGISPro2GoogleEarthPro
{
    /// <summary>
    /// Dockpane that hosts Google Earth on the Web. Opened by the Arc 2 Earth "Start" button when the Earth Web side of the toggle is selected.
    /// </summary>
    internal class PaneEarthWebViewModel : DockPane
    {
        private const string _dockPaneID = "ArcGISPro2GoogleEarthPro_PaneEarthWeb";

        protected PaneEarthWebViewModel() { }

        /// <summary>
        /// Show the DockPane.
        /// </summary>
        internal static void Show()
        {
            DockPane pane = FrameworkApplication.DockPaneManager.Find(_dockPaneID);
            if (pane == null)
                return;

            pane.Activate();
        }
        internal static void Close()
        {
            DockPane pane = FrameworkApplication.DockPaneManager.Find(_dockPaneID);
            if (pane == null) return;
            pane.Hide();
        }
        internal static bool IsShown()
        {
            DockPane pane = FrameworkApplication.DockPaneManager.Find(_dockPaneID);
            if (pane == null) return false;
            return pane.IsVisible;
        }
    }
}
