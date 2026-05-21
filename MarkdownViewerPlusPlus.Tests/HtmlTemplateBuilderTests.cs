using Xunit;
using com.insanitydesign.MarkdownViewerPlusPlus.Core.Helper;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Tests
{
    public class HtmlTemplateBuilderTests
    {
        [Fact]
        public void BuildShell_ContainsContentDiv()
        {
            var html = HtmlTemplateBuilder.BuildShell("MyTitle", "/* css */");
            Assert.Contains("<div id=\"content\"></div>", html);
        }

        [Fact]
        public void BuildShell_EmbedsCss()
        {
            var html = HtmlTemplateBuilder.BuildShell("T", "body { color: red; }");
            Assert.Contains("body { color: red; }", html);
        }

        [Fact]
        public void BuildShell_EscapesTitle()
        {
            var html = HtmlTemplateBuilder.BuildShell("<script>x</script>", "");
            Assert.DoesNotContain("<script>x</script>", html);
            Assert.Contains("&lt;script&gt;x&lt;/script&gt;", html);
        }

        [Fact]
        public void BuildStandalone_WrapsBodyContent()
        {
            var html = HtmlTemplateBuilder.BuildStandalone("Title", "/* css */", "<p>hello</p>");
            Assert.Contains("<p>hello</p>", html);
            Assert.Contains("<title>Title</title>", html);
        }
    }
}
