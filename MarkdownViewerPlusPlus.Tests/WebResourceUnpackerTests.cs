using System;
using System.IO;
using Xunit;
using com.insanitydesign.MarkdownViewerPlusPlus.Core.Helper;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Tests
{
    public class WebResourceUnpackerTests : IDisposable
    {
        private readonly string tempRoot;

        public WebResourceUnpackerTests()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "mvpp-test-" + Guid.NewGuid().ToString("N"));
        }

        public void Dispose()
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }

        [Fact]
        public void Unpack_CreatesIndexHtml()
        {
            WebResourceUnpacker.UnpackTo(tempRoot);
            Assert.True(File.Exists(Path.Combine(tempRoot, "index.html")));
        }

        [Fact]
        public void Unpack_CreatesVendorJs()
        {
            WebResourceUnpacker.UnpackTo(tempRoot);
            Assert.True(File.Exists(Path.Combine(tempRoot, "vendor", "mermaid-min.js")));
            Assert.True(File.Exists(Path.Combine(tempRoot, "vendor", "katex-min.js")));
            Assert.True(File.Exists(Path.Combine(tempRoot, "vendor", "highlight-min.js")));
        }

        [Fact]
        public void Unpack_CreatesKaTeXFonts()
        {
            WebResourceUnpacker.UnpackTo(tempRoot);
            Assert.True(File.Exists(Path.Combine(tempRoot, "vendor", "fonts", "KaTeX_Main-Regular.woff2")));
        }

        [Fact]
        public void Unpack_IsIdempotent_WhenManifestUnchanged()
        {
            WebResourceUnpacker.UnpackTo(tempRoot);
            var manifest1 = File.ReadAllText(Path.Combine(tempRoot, ".manifest"));
            var time1 = File.GetLastWriteTimeUtc(Path.Combine(tempRoot, "index.html"));

            System.Threading.Thread.Sleep(50);
            WebResourceUnpacker.UnpackTo(tempRoot);
            var manifest2 = File.ReadAllText(Path.Combine(tempRoot, ".manifest"));
            var time2 = File.GetLastWriteTimeUtc(Path.Combine(tempRoot, "index.html"));

            Assert.Equal(manifest1, manifest2);
            Assert.Equal(time1, time2);
        }
    }
}
