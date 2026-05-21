using System;
using System.Threading.Tasks;
using System.Windows.Forms;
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
