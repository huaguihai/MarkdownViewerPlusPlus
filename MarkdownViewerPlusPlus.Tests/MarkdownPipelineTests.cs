using Markdig;
using Xunit;
using com.insanitydesign.MarkdownViewerPlusPlus.Core.Helper;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Tests
{
    public class MarkdownPipelineTests
    {
        private readonly MarkdownPipeline pipeline = MarkdownPipelineFactory.CreateDefault();

        [Fact]
        public void GfmTable_RendersAsTable()
        {
            var md = "| A | B |\n|---|---|\n| 1 | 2 |\n";
            var html = Markdown.ToHtml(md, pipeline);
            Assert.Contains("<table>", html);
            Assert.Contains("<th>A</th>", html);
            Assert.Contains("<td>1</td>", html);
        }

        [Fact]
        public void TaskList_RendersCheckbox()
        {
            var md = "- [x] done\n- [ ] todo\n";
            var html = Markdown.ToHtml(md, pipeline);
            Assert.Contains("type=\"checkbox\"", html);
        }

        [Fact]
        public void MermaidFence_ConvertedToDiagramDiv()
        {
            // Markdig's UseAdvancedExtensions includes DiagramExtension which auto-converts
            // ```mermaid fences to <div class="mermaid">…</div> for client-side renderers.
            var md = "```mermaid\ngraph TD; A-->B;\n```\n";
            var html = Markdown.ToHtml(md, pipeline);
            Assert.Contains("class=\"mermaid\"", html);
            Assert.Contains("graph TD; A-->B;", html);
        }

        [Fact]
        public void Strikethrough_Works()
        {
            var md = "~~deleted~~";
            var html = Markdown.ToHtml(md, pipeline);
            Assert.Contains("<del>deleted</del>", html);
        }

        [Fact]
        public void AutoLink_Works()
        {
            var md = "https://example.com";
            var html = Markdown.ToHtml(md, pipeline);
            Assert.Contains("<a href=\"https://example.com\">", html);
        }
    }
}
