using System.Net;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Core.Helper
{
    public static class HtmlTemplateBuilder
    {
        public static string BuildShell(string title, string userCss)
        {
            var safeTitle = WebUtility.HtmlEncode(title ?? "");
            return $@"<!DOCTYPE html>
<html>
<head>
<meta charset=""UTF-8"" />
<title>{safeTitle}</title>
<link rel=""stylesheet"" href=""vendor/katex-min.css"" />
<link rel=""stylesheet"" href=""vendor/highlight-github-min.css"" />
<link rel=""stylesheet"" href=""app.css"" />
<style>
{userCss}
</style>
</head>
<body>
<div id=""content""></div>
<script src=""vendor/highlight-min.js""></script>
<script src=""vendor/mermaid-min.js""></script>
<script src=""vendor/katex-min.js""></script>
<script src=""vendor/katex-auto-render-min.js""></script>
<script src=""app.js""></script>
</body>
</html>";
        }

        public static string BuildStandalone(string title, string userCss, string bodyHtml)
        {
            var safeTitle = WebUtility.HtmlEncode(title ?? "");
            return $@"<!DOCTYPE html>
<html>
<head>
<meta charset=""UTF-8"" />
<title>{safeTitle}</title>
<style>
{userCss}
</style>
</head>
<body>
{bodyHtml}
</body>
</html>";
        }
    }
}
