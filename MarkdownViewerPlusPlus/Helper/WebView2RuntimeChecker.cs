using System;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Helper
{
    public static class WebView2RuntimeChecker
    {
        private const string DownloadUrl =
            "https://developer.microsoft.com/en-us/microsoft-edge/webview2/";

        public static bool IsAvailable()
        {
            try
            {
                var version = CoreWebView2Environment.GetAvailableBrowserVersionString();
                return !string.IsNullOrEmpty(version);
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static string GetDownloadUrl() => DownloadUrl;

        /// <summary>
        /// Shows a dialog instructing the user to install WebView2 Runtime.
        /// Returns true if the user wants to open the download page.
        /// </summary>
        public static bool ShowMissingDialog(IWin32Window owner)
        {
            var result = MessageBox.Show(
                owner,
                "MarkdownViewer++ Next requires Microsoft Edge WebView2 Runtime, " +
                "which is missing from this system.\n\n" +
                "WebView2 Runtime ships free with Windows 10 (1803+) and Windows 11. " +
                "Older systems can install it from the Microsoft website.\n\n" +
                "Click OK to open the official download page.",
                "WebView2 Runtime Required",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning);
            return result == DialogResult.OK;
        }
    }
}
