using Markdig;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Core.Helper
{
    public static class MarkdownPipelineFactory
    {
        public static MarkdownPipeline CreateDefault()
        {
            return new MarkdownPipelineBuilder()
                .UseAdvancedExtensions()
                .UseGenericAttributes()
                .UseAutoLinks()
                .Build();
        }
    }
}
