using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using com.insanitydesign.MarkdownViewerPlusPlus.Core.Helper;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Forms
{
    /// <summary>
    /// Markdown rendering panel backed by Microsoft Edge WebView2.
    /// Initializes asynchronously; calls made before the runtime is ready are queued
    /// and replayed when navigation completes.
    /// </summary>
    public class WebView2Panel : UserControl
    {
        private readonly WebView2 webView;
        private bool ready;
        private string pendingHtml;
        private double? pendingScroll;
        private readonly string userDataFolder;
        private readonly string webRoot;

        public WebView2Panel()
        {
            this.Dock = DockStyle.Fill;
            this.MinimumSize = new System.Drawing.Size(20, 20);
            this.Name = "WebView2Panel";

            userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MarkdownViewerPlusPlusNext", "WebView2UserData");
            webRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MarkdownViewerPlusPlusNext", "webroot");

            webView = new WebView2 { Dock = DockStyle.Fill };
            Controls.Add(webView);

            _ = InitializeAsync();
        }

        private async Task InitializeAsync()
        {
            try
            {
                WebResourceUnpacker.UnpackTo(webRoot);

                var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
                await webView.EnsureCoreWebView2Async(env);

                webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "mvpp.local",
                    webRoot,
                    CoreWebView2HostResourceAccessKind.Allow);

                webView.CoreWebView2.DOMContentLoaded += (s, e) =>
                {
                    ready = true;
                    if (pendingHtml != null)
                    {
                        var html = pendingHtml;
                        pendingHtml = null;
                        _ = InjectHtmlAsync(html);
                    }
                    if (pendingScroll.HasValue)
                    {
                        var r = pendingScroll.Value;
                        pendingScroll = null;
                        _ = InjectScrollAsync(r);
                    }
                };

                webView.CoreWebView2.Navigate("https://mvpp.local/index.html");
            }
            catch (Exception ex)
            {
                ShowFallbackError(ex.Message);
            }
        }

        public async Task SetMarkdownHtmlAsync(string bodyHtml)
        {
            if (!ready)
            {
                pendingHtml = bodyHtml;
                return;
            }
            await InjectHtmlAsync(bodyHtml);
        }

        private async Task InjectHtmlAsync(string bodyHtml)
        {
            var json = JsonSerializer.Serialize(bodyHtml ?? "");
            try
            {
                await webView.CoreWebView2.ExecuteScriptAsync($"window.MV.setBody({json});");
            }
            catch (Exception ex)
            {
                ShowFallbackError(ex.Message);
            }
        }

        public async Task ScrollByRatioAsync(double ratio)
        {
            if (!ready)
            {
                pendingScroll = ratio;
                return;
            }
            await InjectScrollAsync(ratio);
        }

        private async Task InjectScrollAsync(double ratio)
        {
            try
            {
                var script = "window.MV.scrollToRatio(" + ratio.ToString(System.Globalization.CultureInfo.InvariantCulture) + ");";
                await webView.CoreWebView2.ExecuteScriptAsync(script);
            }
            catch
            {
                // Scroll injection is best-effort; ignore transient failures.
            }
        }

        public async Task PrintToPdfAsync(string filePath, CoreWebView2PrintSettings settings)
        {
            if (!ready) throw new InvalidOperationException("WebView2 is not ready yet.");
            await webView.CoreWebView2.PrintToPdfAsync(filePath, settings);
        }

        public CoreWebView2PrintSettings CreatePrintSettings()
        {
            return webView.CoreWebView2.Environment.CreatePrintSettings();
        }

        private void ShowFallbackError(string message)
        {
            var label = new Label
            {
                Text = "WebView2 failed to initialize:\n" + message,
                Dock = DockStyle.Fill,
                ForeColor = System.Drawing.Color.Maroon,
                TextAlign = System.Drawing.ContentAlignment.MiddleCenter
            };
            Controls.Add(label);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && webView != null)
            {
                webView.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
