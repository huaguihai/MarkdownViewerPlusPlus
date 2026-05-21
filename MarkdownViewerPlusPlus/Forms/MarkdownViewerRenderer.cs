using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using com.insanitydesign.MarkdownViewerPlusPlus.Core.Helper;
using static com.insanitydesign.MarkdownViewerPlusPlus.MarkdownViewer;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Forms
{
    /// <summary>
    /// Renderer subclass that wires a WebView2Panel as the markdown preview surface.
    /// </summary>
    public class MarkdownViewerRenderer : AbstractRenderer
    {
        public WebView2Panel webViewPanel;

        public MarkdownViewerRenderer(MarkdownViewer markdownViewer) : base(markdownViewer) { }

        protected override void Init()
        {
            base.Init();
            this.webViewPanel = new WebView2Panel { Dock = DockStyle.Fill };
            this.Controls.Add(this.webViewPanel);
            this.Controls.SetChildIndex(this.webViewPanel, 0);
        }

        public override void Render(string text, FileInformation fileInfo)
        {
            base.Render(text, fileInfo);
            _ = this.webViewPanel.SetMarkdownHtmlAsync(this.ConvertedText);
        }

        public override void ScrollByRatioVertically(double scrollRatio)
        {
            _ = this.webViewPanel.ScrollByRatioAsync(scrollRatio);
        }

        protected override async void exportAsPDFMenuItem_Click(object sender, EventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                FileName = Path.GetFileNameWithoutExtension(this.FileInfo.FileName) + ".pdf",
                InitialDirectory = this.markdownViewer.Notepad.GetCurrentDirectory(),
                Filter = "PDF files (*.pdf)|*.pdf|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog() != DialogResult.OK) return;

            try
            {
                var settings = this.webViewPanel.CreatePrintSettings();
                var opts = this.markdownViewer.Options;

                settings.Orientation = opts.pdfOrientation == PdfOrientation.Portrait
                    ? CoreWebView2PrintOrientation.Portrait
                    : CoreWebView2PrintOrientation.Landscape;

                SetPageSize(settings, opts.pdfPageSize);

                int[] margins = opts.GetMargins();
                settings.MarginLeft = margins[0] / 25.4;
                settings.MarginTop = margins[1] / 25.4;
                settings.MarginRight = margins[2] / 25.4;
                settings.MarginBottom = margins[3] / 25.4;

                await this.webViewPanel.PrintToPdfAsync(dlg.FileName, settings);

                if (opts.pdfOpenExport)
                {
                    System.Diagnostics.Process.Start(dlg.FileName);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("PDF export failed: " + ex.Message, "MarkdownViewer++ Next",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void SetPageSize(CoreWebView2PrintSettings settings, PdfPageSize size)
        {
            switch (size)
            {
                case PdfPageSize.Letter: settings.PageWidth = 8.5;   settings.PageHeight = 11.0;  break;
                case PdfPageSize.Legal:  settings.PageWidth = 8.5;   settings.PageHeight = 14.0;  break;
                case PdfPageSize.A3:     settings.PageWidth = 11.69; settings.PageHeight = 16.54; break;
                case PdfPageSize.A5:     settings.PageWidth = 5.83;  settings.PageHeight = 8.27;  break;
                case PdfPageSize.A4:
                default:                 settings.PageWidth = 8.27;  settings.PageHeight = 11.69; break;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && this.webViewPanel != null)
            {
                this.webViewPanel.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

