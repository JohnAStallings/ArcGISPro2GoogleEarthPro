using System;
using System.Diagnostics;
using System.Windows;

namespace ArcGISPro2GoogleEarthPro
{
    internal static class WebLink
    {
        internal const string KyperWebsite = "https://www.kypergis.com";
        internal const string KyperEmail = "mailto:Regulatory@kypergis.com";

        /// <summary>Opens a web or mailto link in the user's default app.</summary>
        internal static void Open(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show("Couldn't open the link: " + ex.Message);
            }
        }
    }
}
