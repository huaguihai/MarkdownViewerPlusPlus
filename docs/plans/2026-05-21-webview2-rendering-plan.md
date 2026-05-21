# MarkdownViewer++ Next — WebView2 渲染重构实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把 Notepad++ 插件 MarkdownViewer++ 的渲染面板从 HtmlRenderer.WinForms 替换为 WebView2，让 GFM 表格、代码高亮、Mermaid、数学公式都能正确渲染。

**Architecture:** 保留 Notepad++ 插件壳与 Markdig 解析层，把渲染面板换成基于 Edge Chromium 内核的 WebView2。Markdig 出基础 HTML 框架，Mermaid/KaTeX/highlight.js 等前端 JS 库在 WebView2 内执行增强。前端资源作为 Embedded Resource 嵌入 DLL，运行时解压到 `%LOCALAPPDATA%`。

**Tech Stack:** C# .NET Framework 4.7.2 (从 4.0 升级)，Markdig 0.37+，Microsoft.Web.WebView2 1.0.2592.51+，Mermaid 11.4.0，KaTeX 0.16.11，highlight.js 11.10.0，xUnit 2.x（测试），GitHub Actions windows-latest（CI）。

**Spec:** `docs/specs/2026-05-21-webview2-rendering-design.md`

---

## 工作目录与环境

- 仓库根：`/root/oss/MarkdownViewerPlusPlus`
- 分支：`feat/webview2-rendering`（已建）
- 开发环境：Linux（本地） + CI windows-latest（编译/打包）
- 本地工具链：`dotnet` SDK 6+（跑单元测试 + restore），git
- 主项目编译只能在 Windows runner 上，每完成一个会影响主项目编译的 task 后 push 触发 CI

## 文件结构总览

### 新建文件
```
.github/workflows/build.yml                                # CI
MarkdownViewerPlusPlus.Tests/                              # 测试项目
  ├── MarkdownViewerPlusPlus.Tests.csproj
  ├── MarkdownPipelineTests.cs
  ├── HtmlTemplateBuilderTests.cs
  ├── WebResourceUnpackerTests.cs
  └── WebView2RuntimeCheckerTests.cs
MarkdownViewerPlusPlus/Forms/WebView2Panel.cs              # 新渲染面板
MarkdownViewerPlusPlus/Helper/WebView2RuntimeChecker.cs    # Runtime 探测
MarkdownViewerPlusPlus/Helper/WebResourceUnpacker.cs       # 前端资源解压
MarkdownViewerPlusPlus/Helper/HtmlTemplateBuilder.cs       # HTML 模板（从 AbstractRenderer 抽出）
MarkdownViewerPlusPlus/Resources/Web/index.html            # 前端模板
MarkdownViewerPlusPlus/Resources/Web/app.js                # 前端业务逻辑
MarkdownViewerPlusPlus/Resources/Web/app.css               # 前端基础样式
MarkdownViewerPlusPlus/Resources/Web/vendor/mermaid.min.js
MarkdownViewerPlusPlus/Resources/Web/vendor/highlight.min.js
MarkdownViewerPlusPlus/Resources/Web/vendor/katex.min.js
MarkdownViewerPlusPlus/Resources/Web/vendor/katex-auto-render.min.js
MarkdownViewerPlusPlus/Resources/Web/vendor/katex.min.css
MarkdownViewerPlusPlus/Resources/Web/vendor/highlight-github.min.css
MarkdownViewerPlusPlus/Resources/Web/vendor/katex-fonts/    # 字体目录
tests/fixtures/golden.md                                   # 手工回归基准
docs/plans/2026-05-21-webview2-rendering-plan.md           # 本文件
```

### 修改文件
```
MarkdownViewerPlusPlus.sln                  # 加测试项目引用
MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.csproj   # legacy → SDK style，net40 → net472，加 PackageReference
MarkdownViewerPlusPlus/Properties/AssemblyInfo.cs      # AssemblyTitle 加 " Next"
MarkdownViewerPlusPlus/Main.cs                          # PluginName 字段加 " Next"
MarkdownViewerPlusPlus/MarkdownViewer.cs                # 启动时调 RuntimeChecker；ConfigDir 改名
MarkdownViewerPlusPlus/Forms/AbstractRenderer.cs        # 升级 pipeline；HTML 模板抽到 HtmlTemplateBuilder；PDF 导出改 WebView2
MarkdownViewerPlusPlus/Forms/MarkdownViewerRenderer.cs  # 用 WebView2Panel 替换 MarkdownViewerHtmlPanel
README.md                                                # 标注是 fork + 上游链接
CHANGELOG.md                                             # 新增
```

### 删除文件
```
MarkdownViewerPlusPlus/Forms/MarkdownViewerHtmlPanel.cs   # 不再需要
MarkdownViewerPlusPlus/packages.config                     # SDK style 后不再需要
```

---

## Stage A：工程现代化

让项目能在 .NET SDK 工具链下 restore/build/test，为后续 WebView2 PackageReference 铺路。

### Task 1：把主项目迁到 SDK-style csproj + net472

**Files:**
- Modify: `MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.csproj`（整体重写）
- Delete: `MarkdownViewerPlusPlus/packages.config`
- Delete: `MarkdownViewerPlusPlus/ILMerge.props`（PackageReference 时代不再需要 ILMerge.Task；本插件改用 WebView2 后体积无所谓，单 DLL 通过 ILRepack 或直接多文件分发都行——本 plan 选多文件）
- Delete: `MarkdownViewerPlusPlus/ILMergeOrder.txt`
- Delete: `MarkdownViewerPlusPlus/app.config`（SDK style 会自动生成）

- [ ] **Step 1：备份原 csproj 内容**

```bash
cd /root/oss/MarkdownViewerPlusPlus
cp MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.csproj /tmp/legacy.csproj.bak
```

- [ ] **Step 2：用 SDK-style 重写 csproj**

把 `MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.csproj` **整体替换**为：

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net472</TargetFramework>
    <OutputType>Library</OutputType>
    <RootNamespace>com.insanitydesign.MarkdownViewerPlusPlus</RootNamespace>
    <AssemblyName>MarkdownViewerPlusPlus</AssemblyName>
    <UseWindowsForms>true</UseWindowsForms>
    <Platforms>AnyCPU;x86;x64</Platforms>
    <GenerateAssemblyInfo>false</GenerateAssemblyInfo>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
    <AppDesignerFolder>Properties</AppDesignerFolder>
    <LangVersion>9.0</LangVersion>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Markdig" Version="0.37.0" />
    <PackageReference Include="Microsoft.Web.WebView2" Version="1.0.2592.51" />
    <PackageReference Include="System.Text.Json" Version="8.0.5" />
    <PackageReference Include="Svg" Version="3.4.7" />
  </ItemGroup>

  <ItemGroup>
    <Reference Include="Microsoft.Office.Interop.Outlook">
      <HintPath>..\packages\Microsoft.Office.Interop.Outlook.15.0.4797.1003\lib\net20\Microsoft.Office.Interop.Outlook.dll</HintPath>
      <Private>False</Private>
    </Reference>
    <Reference Include="System.Drawing" />
    <Reference Include="System.Windows.Forms" />
    <Reference Include="System.Xml.Linq" />
    <Reference Include="PresentationCore" />
    <Reference Include="PresentationFramework" />
    <Reference Include="WindowsBase" />
  </ItemGroup>

  <ItemGroup>
    <!-- 前端资源（Task 4 才会真正存在；先建占位）-->
    <EmbeddedResource Include="Resources\Web\**\*.*" />
  </ItemGroup>

</Project>
```

**关于 Outlook 引用**：原项目用 `Microsoft.Office.Interop.Outlook` 发邮件。SDK style 下推荐用 PackageReference 拉 `Microsoft.Office.Interop.Outlook` NuGet，但官方包 license 限制——保留原本地 HintPath 方式更安全。**Task 1 仅迁工程结构，Outlook 引用先按下不表**：如果原 packages 目录已删，编译时会报缺失；删掉 `sendAsTextMail_Click`/`sendAsHTMLMail_Click` 中的 Outlook 调用并把按钮隐藏（暂时禁用邮件功能，作为已知降级，1.0 前修复）。

把 Outlook Reference 段改为：

```xml
<!-- Outlook Interop 暂时禁用，1.0 前修复 -->
```

并在 `AbstractRenderer.cs` 找到 `IsOutlookInstalled()` 让它永远返回 `false`（按钮自动隐藏，无需删 UI 代码）。这一步在 Task 8 一起做，Task 1 先把 csproj 改干净。

- [ ] **Step 3：删除老格式残留文件**

```bash
rm MarkdownViewerPlusPlus/packages.config
rm MarkdownViewerPlusPlus/ILMerge.props
rm MarkdownViewerPlusPlus/ILMergeOrder.txt
rm MarkdownViewerPlusPlus/app.config
```

- [ ] **Step 4：本地 restore 验证**

```bash
cd /root/oss/MarkdownViewerPlusPlus
dotnet restore MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.csproj
```

预期：成功，输出类似 "Restored ... MarkdownViewerPlusPlus.csproj"。
如果报 net472 reference assemblies 缺失，装：`sudo apt-get install -y mono-devel` 或 `sudo apt-get install -y nuget`，或者用 `dotnet add` 命令安装 `Microsoft.NETFramework.ReferenceAssemblies` 这个 meta 包（一般 SDK 6+ 会自动处理）。

**Linux 上 build 主项目会失败**（缺 WebView2 native + Outlook DLL），这正常。本 task 只验证 csproj 语法和包能 restore。完整编译靠 CI（Task 12 加好后）。

- [ ] **Step 5：commit**

```bash
git add MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.csproj
git add -u  # 追加删除
git commit -m "refactor(build): migrate to SDK-style csproj and net472"
```

---

### Task 2：建 xUnit 测试项目

**Files:**
- Create: `MarkdownViewerPlusPlus.Tests/MarkdownViewerPlusPlus.Tests.csproj`
- Create: `MarkdownViewerPlusPlus.Tests/SmokeTests.cs`（一个不报错的 trivial 测试，验证管线通）
- Modify: `MarkdownViewerPlusPlus.sln`（加测试项目）

- [ ] **Step 1：建测试 csproj**

```bash
mkdir -p /root/oss/MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.Tests
```

新建 `MarkdownViewerPlusPlus.Tests/MarkdownViewerPlusPlus.Tests.csproj`：

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net472</TargetFramework>
    <IsPackable>false</IsPackable>
    <RootNamespace>com.insanitydesign.MarkdownViewerPlusPlus.Tests</RootNamespace>
    <LangVersion>9.0</LangVersion>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\MarkdownViewerPlusPlus\MarkdownViewerPlusPlus.csproj" />
  </ItemGroup>

</Project>
```

- [ ] **Step 2：建 smoke 测试**

新建 `MarkdownViewerPlusPlus.Tests/SmokeTests.cs`：

```csharp
using Xunit;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Tests
{
    public class SmokeTests
    {
        [Fact]
        public void TestProjectBootsUp()
        {
            Assert.Equal(2, 1 + 1);
        }
    }
}
```

- [ ] **Step 3：把测试项目加入 solution**

```bash
cd /root/oss/MarkdownViewerPlusPlus
dotnet sln MarkdownViewerPlusPlus.sln add MarkdownViewerPlusPlus.Tests/MarkdownViewerPlusPlus.Tests.csproj
```

预期：输出 "Project ... was added"。

- [ ] **Step 4：本地跑测试**

```bash
dotnet test MarkdownViewerPlusPlus.Tests/MarkdownViewerPlusPlus.Tests.csproj --no-build 2>&1 | tail -20
```

如果第一次跑报缺主项目编译产物，先 build：

```bash
dotnet build MarkdownViewerPlusPlus.Tests/MarkdownViewerPlusPlus.Tests.csproj
```

**预期**：Linux 上 build 主项目可能失败（WebView2 native）。如果失败，**临时把主项目的 ProjectReference 注释掉**，单跑 smoke test 验证测试基础设施 OK，下个 commit 再恢复。

或者更稳的做法：smoke test 暂时**不依赖主项目**，把测试 csproj 的 `<ProjectReference>` 整段先删，跑通后下个 task 再补回去：

```xml
<!-- Stage A 临时：不引主项目，等 Task 3 后再加 -->
<!-- <ProjectReference Include="..\MarkdownViewerPlusPlus\MarkdownViewerPlusPlus.csproj" /> -->
```

跑：
```bash
dotnet test MarkdownViewerPlusPlus.Tests/MarkdownViewerPlusPlus.Tests.csproj 2>&1 | tail -10
```

预期：`Passed!  - Failed:     0, Passed:     1, Skipped:     0, Total:     1`

- [ ] **Step 5：commit**

```bash
git add MarkdownViewerPlusPlus.Tests/ MarkdownViewerPlusPlus.sln
git commit -m "test: scaffold xUnit test project"
```

---

## Stage B：渲染重构核心

### Task 3：升级 Markdig pipeline + 抽出 HtmlTemplateBuilder（含单元测试）

**Files:**
- Create: `MarkdownViewerPlusPlus/Helper/HtmlTemplateBuilder.cs`
- Create: `MarkdownViewerPlusPlus.Tests/MarkdownPipelineTests.cs`
- Create: `MarkdownViewerPlusPlus.Tests/HtmlTemplateBuilderTests.cs`
- Modify: `MarkdownViewerPlusPlus.Tests/MarkdownViewerPlusPlus.Tests.csproj`（恢复 ProjectReference）
- Modify: `MarkdownViewerPlusPlus/Forms/AbstractRenderer.cs:70`（pipeline 配置）
- Modify: `MarkdownViewerPlusPlus/Forms/AbstractRenderer.cs:183-204`（删 BuildHtml 内联模板，改调 HtmlTemplateBuilder）

- [ ] **Step 1：在测试项目恢复 ProjectReference**

编辑 `MarkdownViewerPlusPlus.Tests/MarkdownViewerPlusPlus.Tests.csproj`，把注释打开：

```xml
<ItemGroup>
  <ProjectReference Include="..\MarkdownViewerPlusPlus\MarkdownViewerPlusPlus.csproj" />
</ItemGroup>
```

- [ ] **Step 2：写 pipeline 单元测试（先写失败的）**

新建 `MarkdownViewerPlusPlus.Tests/MarkdownPipelineTests.cs`：

```csharp
using Markdig;
using Xunit;
using com.insanitydesign.MarkdownViewerPlusPlus.Helper;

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
        public void MermaidFence_PreservedAsCodeBlock()
        {
            var md = "```mermaid\ngraph TD; A-->B;\n```\n";
            var html = Markdown.ToHtml(md, pipeline);
            // 前端 JS 靠这个 class 接管，C# 侧必须保留原文
            Assert.Contains("language-mermaid", html);
            Assert.Contains("graph TD; A--&gt;B;", html);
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
```

- [ ] **Step 3：跑测试确认失败（MarkdownPipelineFactory 不存在）**

```bash
cd /root/oss/MarkdownViewerPlusPlus
dotnet test MarkdownViewerPlusPlus.Tests/ --filter MarkdownPipelineTests 2>&1 | tail -15
```

预期：编译失败，`error CS0234: The type or namespace name 'MarkdownPipelineFactory' does not exist`。

- [ ] **Step 4：建 MarkdownPipelineFactory（最小实现）**

新建 `MarkdownViewerPlusPlus/Helper/MarkdownPipelineFactory.cs`：

```csharp
using Markdig;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Helper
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
```

- [ ] **Step 5：跑测试确认全部通过**

```bash
dotnet test MarkdownViewerPlusPlus.Tests/ --filter MarkdownPipelineTests 2>&1 | tail -10
```

预期：`Passed!  - Failed:     0, Passed:     5`。

如果 `MermaidFence_PreservedAsCodeBlock` 失败（Markdig 新版可能把围栏代码内的 `>` 不转义），断言改为同时容忍 `graph TD; A--&gt;B;` 或 `graph TD; A-->B;`：

```csharp
Assert.True(html.Contains("graph TD; A--&gt;B;") || html.Contains("graph TD; A-->B;"));
```

- [ ] **Step 6：写 HtmlTemplateBuilder 单元测试**

新建 `MarkdownViewerPlusPlus.Tests/HtmlTemplateBuilderTests.cs`：

```csharp
using Xunit;
using com.insanitydesign.MarkdownViewerPlusPlus.Helper;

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
```

- [ ] **Step 7：建 HtmlTemplateBuilder（最小实现）**

新建 `MarkdownViewerPlusPlus/Helper/HtmlTemplateBuilder.cs`：

```csharp
using System.Net;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Helper
{
    /// <summary>
    /// 构建供 WebView2 加载的壳 HTML（含前端 JS 接入点），以及离线导出用的完整 HTML。
    /// </summary>
    public static class HtmlTemplateBuilder
    {
        /// <summary>
        /// 用于 WebView2 首次加载：含 #content 占位、注入 vendor JS 与 app.js。
        /// 实际 markdown 内容靠 ExecuteScriptAsync 注入。
        /// </summary>
        public static string BuildShell(string title, string userCss)
        {
            var safeTitle = WebUtility.HtmlEncode(title ?? "");
            return $@"<!DOCTYPE html>
<html>
<head>
<meta charset=""UTF-8"" />
<title>{safeTitle}</title>
<link rel=""stylesheet"" href=""vendor/katex.min.css"" />
<link rel=""stylesheet"" href=""vendor/highlight-github.min.css"" />
<link rel=""stylesheet"" href=""app.css"" />
<style>
{userCss}
</style>
</head>
<body>
<div id=""content""></div>
<script src=""vendor/highlight.min.js""></script>
<script src=""vendor/mermaid.min.js""></script>
<script src=""vendor/katex.min.js""></script>
<script src=""vendor/katex-auto-render.min.js""></script>
<script src=""app.js""></script>
</body>
</html>";
        }

        /// <summary>
        /// 用于 HTML 导出/邮件/剪贴板：body 直接嵌入渲染后的 HTML，不依赖 JS。
        /// 注意：导出的 HTML 不含 Mermaid/KaTeX 动态结果——这是已知限制，1.0 后改成内联 SVG。
        /// </summary>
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
```

- [ ] **Step 8：跑所有测试**

```bash
dotnet test MarkdownViewerPlusPlus.Tests/ 2>&1 | tail -15
```

预期：`Passed!  - Failed:     0, Passed:    10`（5 pipeline + 4 template + 1 smoke）。

- [ ] **Step 9：让 AbstractRenderer 使用新工厂和模板**

修改 `MarkdownViewerPlusPlus/Forms/AbstractRenderer.cs`：

- 第 22 行 `using Markdig;` 下方加：
  ```csharp
  using com.insanitydesign.MarkdownViewerPlusPlus.Helper;
  ```

- 把第 70 行
  ```csharp
  protected MarkdownPipeline markdownPipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();
  ```
  改为：
  ```csharp
  protected MarkdownPipeline markdownPipeline = MarkdownPipelineFactory.CreateDefault();
  ```

- 把第 183-204 行的 `BuildHtml` 方法整段替换为：
  ```csharp
  protected string BuildHtml(string html = "", string title = "")
  {
      if (string.IsNullOrEmpty(title)) title = this.assemblyTitle;
      return HtmlTemplateBuilder.BuildStandalone(title, getCSS(), html);
  }
  ```

  注意：现有 `BuildHtml` 同时被 "导出/邮件/剪贴板"（需要完整 HTML）和"渲染面板"（旧 HtmlPanel）调用。Task 8 把渲染面板换成 WebView2 后，渲染面板不再走 `BuildHtml`——它走 Shell（一次性）+ ExecuteScriptAsync 注入。所以这里只服务"完整 HTML 导出"用途，使用 `BuildStandalone` 是正确的。

- [ ] **Step 10：commit**

```bash
git add MarkdownViewerPlusPlus/Helper/ MarkdownViewerPlusPlus/Forms/AbstractRenderer.cs MarkdownViewerPlusPlus.Tests/
git commit -m "feat(render): upgrade Markdig pipeline and extract HtmlTemplateBuilder"
```

---

### Task 4：嵌入前端资源（HTML/CSS/JS + vendor 库）

**Files:**
- Create: `MarkdownViewerPlusPlus/Resources/Web/index.html`
- Create: `MarkdownViewerPlusPlus/Resources/Web/app.css`
- Create: `MarkdownViewerPlusPlus/Resources/Web/app.js`
- Create: `MarkdownViewerPlusPlus/Resources/Web/vendor/mermaid.min.js`（下载）
- Create: `MarkdownViewerPlusPlus/Resources/Web/vendor/highlight.min.js`（下载）
- Create: `MarkdownViewerPlusPlus/Resources/Web/vendor/highlight-github.min.css`（下载）
- Create: `MarkdownViewerPlusPlus/Resources/Web/vendor/katex.min.js`（下载）
- Create: `MarkdownViewerPlusPlus/Resources/Web/vendor/katex-auto-render.min.js`（下载）
- Create: `MarkdownViewerPlusPlus/Resources/Web/vendor/katex.min.css`（下载）
- Create: `MarkdownViewerPlusPlus/Resources/Web/vendor/fonts/`（KaTeX 字体目录，从 katex 包 release tarball 取）

- [ ] **Step 1：建目录结构**

```bash
cd /root/oss/MarkdownViewerPlusPlus
mkdir -p MarkdownViewerPlusPlus/Resources/Web/vendor/fonts
```

- [ ] **Step 2：下载 vendor 库（pinned 版本）**

```bash
cd MarkdownViewerPlusPlus/Resources/Web/vendor
curl -sSL -o highlight.min.js     https://cdnjs.cloudflare.com/ajax/libs/highlight.js/11.10.0/highlight.min.js
curl -sSL -o highlight-github.min.css  https://cdnjs.cloudflare.com/ajax/libs/highlight.js/11.10.0/styles/github.min.css
curl -sSL -o mermaid.min.js       https://cdnjs.cloudflare.com/ajax/libs/mermaid/11.4.0/mermaid.min.js
curl -sSL -o katex.min.js         https://cdnjs.cloudflare.com/ajax/libs/KaTeX/0.16.11/katex.min.js
curl -sSL -o katex.min.css        https://cdnjs.cloudflare.com/ajax/libs/KaTeX/0.16.11/katex.min.css
curl -sSL -o katex-auto-render.min.js https://cdnjs.cloudflare.com/ajax/libs/KaTeX/0.16.11/contrib/auto-render.min.js

# KaTeX 字体（按 katex.min.css 引用列表批量下载）
cd fonts
for f in KaTeX_AMS-Regular KaTeX_Caligraphic-Bold KaTeX_Caligraphic-Regular \
         KaTeX_Fraktur-Bold KaTeX_Fraktur-Regular \
         KaTeX_Main-Bold KaTeX_Main-BoldItalic KaTeX_Main-Italic KaTeX_Main-Regular \
         KaTeX_Math-BoldItalic KaTeX_Math-Italic \
         KaTeX_SansSerif-Bold KaTeX_SansSerif-Italic KaTeX_SansSerif-Regular \
         KaTeX_Script-Regular \
         KaTeX_Size1-Regular KaTeX_Size2-Regular KaTeX_Size3-Regular KaTeX_Size4-Regular \
         KaTeX_Typewriter-Regular; do
  for ext in woff2 woff ttf; do
    curl -sSLf -o "${f}.${ext}" "https://cdnjs.cloudflare.com/ajax/libs/KaTeX/0.16.11/fonts/${f}.${ext}" || true
  done
done
cd ../../../../..
```

- [ ] **Step 3：验证下载完整**

```bash
ls -lh MarkdownViewerPlusPlus/Resources/Web/vendor/*.js MarkdownViewerPlusPlus/Resources/Web/vendor/*.css
ls MarkdownViewerPlusPlus/Resources/Web/vendor/fonts/ | wc -l
```

预期：6 个 js/css 文件，每个 > 10KB；字体目录 ≥ 40 个文件（每个字体 2-3 种格式）。

KaTeX 的 `katex.min.css` 内引用字体的 url 是相对路径 `fonts/KaTeX_xxx.woff2`，所以字体放在 `vendor/fonts/` 下能被加载到。

- [ ] **Step 4：建 app.css**

新建 `MarkdownViewerPlusPlus/Resources/Web/app.css`：

```css
body {
    font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Helvetica, Arial, sans-serif;
    font-size: 14px;
    line-height: 1.6;
    color: #24292e;
    padding: 16px 24px;
    margin: 0;
}

#content { max-width: 980px; }

h1, h2 { border-bottom: 1px solid #eaecef; padding-bottom: .3em; }
code { background: #f6f8fa; padding: .2em .4em; border-radius: 3px; font-family: Consolas, "Liberation Mono", monospace; }
pre { background: #f6f8fa; padding: 12px; border-radius: 6px; overflow: auto; }
pre code { background: transparent; padding: 0; }
table { border-collapse: collapse; margin: 1em 0; }
table th, table td { border: 1px solid #dfe2e5; padding: 6px 13px; }
table tr:nth-child(2n) { background: #f6f8fa; }
blockquote { color: #6a737d; border-left: .25em solid #dfe2e5; padding: 0 1em; margin: 1em 0; }
img { max-width: 100%; }
.mv-error { color: #b00020; font-size: 12px; }
```

- [ ] **Step 5：建 app.js**

新建 `MarkdownViewerPlusPlus/Resources/Web/app.js`：

```javascript
(function () {
  // 缓存初始化前的最后一次 setBody 调用，等 DOMContentLoaded 后回放
  let pendingHtml = null;
  let ready = false;

  function enhance() {
    const root = document.getElementById('content');
    if (!root) return;

    // 1) 代码高亮（排除 mermaid 与 math 块）
    try {
      root.querySelectorAll('pre code').forEach((el) => {
        if (el.classList.contains('language-mermaid')) return;
        if (el.classList.contains('language-math')) return;
        hljs.highlightElement(el);
      });
    } catch (e) {
      console.warn('hljs failed', e);
    }

    // 2) Mermaid：找出 .language-mermaid 的代码块，转成 <div class="mermaid">…</div>
    try {
      const mermaidBlocks = root.querySelectorAll('pre code.language-mermaid');
      mermaidBlocks.forEach((el) => {
        const div = document.createElement('div');
        div.className = 'mermaid';
        div.textContent = el.textContent;
        el.parentElement.replaceWith(div);
      });
      if (mermaidBlocks.length > 0) {
        mermaid.initialize({ startOnLoad: false, theme: 'default' });
        mermaid.run({ nodes: root.querySelectorAll('.mermaid') });
      }
    } catch (e) {
      console.warn('mermaid failed', e);
    }

    // 3) KaTeX 行内/块级：识别 $...$ 与 $$...$$
    try {
      renderMathInElement(root, {
        delimiters: [
          { left: '$$', right: '$$', display: true },
          { left: '$', right: '$', display: false },
          { left: '\\(', right: '\\)', display: false },
          { left: '\\[', right: '\\]', display: true }
        ],
        throwOnError: false
      });
    } catch (e) {
      console.warn('katex failed', e);
    }
  }

  window.MV = {
    setBody(html) {
      if (!ready) {
        pendingHtml = html;
        return;
      }
      document.getElementById('content').innerHTML = html;
      enhance();
    },
    scrollToRatio(r) {
      const el = document.documentElement;
      const max = el.scrollHeight - el.clientHeight;
      el.scrollTop = Math.max(0, max * r);
    }
  };

  document.addEventListener('DOMContentLoaded', () => {
    ready = true;
    if (pendingHtml !== null) {
      const html = pendingHtml;
      pendingHtml = null;
      window.MV.setBody(html);
    }
  });
})();
```

- [ ] **Step 6：建 index.html**

`HtmlTemplateBuilder.BuildShell` 已经会动态生成 shell HTML——但我们也保留一份静态 `index.html`，给"WebView2 直接加载 https://mvpp.local/index.html"模式用作 fallback / 调试。

新建 `MarkdownViewerPlusPlus/Resources/Web/index.html`：

```html
<!DOCTYPE html>
<html>
<head>
<meta charset="UTF-8" />
<title>MarkdownViewer++ Next</title>
<link rel="stylesheet" href="vendor/katex.min.css" />
<link rel="stylesheet" href="vendor/highlight-github.min.css" />
<link rel="stylesheet" href="app.css" />
</head>
<body>
<div id="content"></div>
<script src="vendor/highlight.min.js"></script>
<script src="vendor/mermaid.min.js"></script>
<script src="vendor/katex.min.js"></script>
<script src="vendor/katex-auto-render.min.js"></script>
<script src="app.js"></script>
</body>
</html>
```

设计上选 **index.html 静态加载**（不是动态拼 shell），原因：所有依赖路径相对固定，更易缓存。`HtmlTemplateBuilder.BuildShell` 仅用于"用户自定义 CSS 需要注入"的场景——Task 7 里 WebView2Panel 会在导航完成后用 ExecuteScriptAsync 注入用户 CSS。

把 `HtmlTemplateBuilder.BuildShell` **暂时保留**（已被测试覆盖），实际渲染走 index.html。

- [ ] **Step 7：验证 csproj 把这些资源识别为 EmbeddedResource**

```bash
cd /root/oss/MarkdownViewerPlusPlus
dotnet build MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.csproj --no-restore 2>&1 | grep -E "EmbeddedResource|Resources/Web" | head -5
```

如果 Linux 上 build 失败（缺 WebView2），把构建产物检查放 CI 上做。本地验证嵌入：

```bash
# 用一个最小命令看 MSBuild 收集到的 EmbeddedResource 项
dotnet msbuild MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.csproj -t:CoreCompile -getProperty:OutputPath 2>&1 | head -5
```

如果 csproj 的 `<EmbeddedResource Include="Resources\Web\**\*.*" />` 写得对，所有文件会被收为资源。

- [ ] **Step 8：commit**

```bash
git add MarkdownViewerPlusPlus/Resources/Web/
git commit -m "feat(web): embed mermaid/katex/highlight.js frontend assets"
```

注意单 commit 可能很大（vendor 字体若干 MB），可接受——这些文件未来很少变。

---

### Task 5：WebResourceUnpacker（把 EmbeddedResource 解压到 LocalAppData）

**Files:**
- Create: `MarkdownViewerPlusPlus/Helper/WebResourceUnpacker.cs`
- Create: `MarkdownViewerPlusPlus.Tests/WebResourceUnpackerTests.cs`

**为什么需要**：WebView2 `SetVirtualHostNameToFolderMapping` 需要真实磁盘目录，不能直接喂内存流。所以插件首次加载时把 EmbeddedResource 解压到 `%LOCALAPPDATA%\MarkdownViewerPlusPlusNext\webroot\`，WebView2 把它映射为 `https://mvpp.local/`。

- [ ] **Step 1：写单元测试**

新建 `MarkdownViewerPlusPlus.Tests/WebResourceUnpackerTests.cs`：

```csharp
using System;
using System.IO;
using Xunit;
using com.insanitydesign.MarkdownViewerPlusPlus.Helper;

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
            Assert.True(File.Exists(Path.Combine(tempRoot, "vendor", "mermaid.min.js")));
            Assert.True(File.Exists(Path.Combine(tempRoot, "vendor", "katex.min.js")));
            Assert.True(File.Exists(Path.Combine(tempRoot, "vendor", "highlight.min.js")));
        }

        [Fact]
        public void Unpack_IsIdempotent_WhenManifestUnchanged()
        {
            WebResourceUnpacker.UnpackTo(tempRoot);
            var manifest1 = File.ReadAllText(Path.Combine(tempRoot, ".manifest"));
            var time1 = File.GetLastWriteTimeUtc(Path.Combine(tempRoot, "index.html"));

            System.Threading.Thread.Sleep(50);  // 让时间戳能区分
            WebResourceUnpacker.UnpackTo(tempRoot);
            var manifest2 = File.ReadAllText(Path.Combine(tempRoot, ".manifest"));
            var time2 = File.GetLastWriteTimeUtc(Path.Combine(tempRoot, "index.html"));

            Assert.Equal(manifest1, manifest2);
            Assert.Equal(time1, time2);  // 第二次没重写文件
        }
    }
}
```

- [ ] **Step 2：跑测试确认失败**

```bash
cd /root/oss/MarkdownViewerPlusPlus
dotnet test MarkdownViewerPlusPlus.Tests/ --filter WebResourceUnpackerTests 2>&1 | tail -10
```

预期：编译失败，`WebResourceUnpacker` 不存在。

- [ ] **Step 3：实现 WebResourceUnpacker**

新建 `MarkdownViewerPlusPlus/Helper/WebResourceUnpacker.cs`：

```csharp
using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Helper
{
    /// <summary>
    /// 把嵌入的前端资源（Resources/Web/**）解压到磁盘上的目标目录。
    /// 用 .manifest 记录已解压版本（基于资源名+大小哈希），版本一致则跳过。
    /// </summary>
    public static class WebResourceUnpacker
    {
        private const string ResourcePrefix = "com.insanitydesign.MarkdownViewerPlusPlus.Resources.Web.";

        public static void UnpackTo(string targetRoot)
        {
            if (string.IsNullOrEmpty(targetRoot)) throw new ArgumentException(nameof(targetRoot));

            var asm = typeof(WebResourceUnpacker).Assembly;
            var allNames = asm.GetManifestResourceNames();
            var manifestNew = ComputeManifest(asm, allNames);

            var manifestPath = Path.Combine(targetRoot, ".manifest");
            if (Directory.Exists(targetRoot) && File.Exists(manifestPath))
            {
                var manifestExisting = File.ReadAllText(manifestPath);
                if (manifestExisting == manifestNew) return;  // 已是最新
            }

            Directory.CreateDirectory(targetRoot);

            foreach (var name in allNames)
            {
                if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal)) continue;
                var relative = name.Substring(ResourcePrefix.Length);  // e.g. "vendor.fonts.KaTeX_Main-Regular.woff2"
                var diskPath = ResourceNameToDiskPath(targetRoot, relative);

                Directory.CreateDirectory(Path.GetDirectoryName(diskPath));
                using (var src = asm.GetManifestResourceStream(name))
                using (var dst = File.Create(diskPath))
                {
                    src.CopyTo(dst);
                }
            }

            File.WriteAllText(manifestPath, manifestNew);
        }

        /// <summary>
        /// EmbeddedResource 名规则：把目录分隔符替换成 '.'。
        /// 例：Resources/Web/vendor/fonts/KaTeX_Main-Regular.woff2
        ///  → com.insanitydesign.MarkdownViewerPlusPlus.Resources.Web.vendor.fonts.KaTeX_Main-Regular.woff2
        /// 反推：把除最后一段（扩展名）外的所有 '.' 还原为 '/'，但文件名里的 '.' 不能动。
        /// 用启发式：从右边数到第一个 '.' 是扩展名，再往前的所有 '.' 视作目录分隔符。
        /// </summary>
        private static string ResourceNameToDiskPath(string root, string relative)
        {
            var lastDot = relative.LastIndexOf('.');
            if (lastDot < 0) return Path.Combine(root, relative);
            var ext = relative.Substring(lastDot);            // ".woff2"
            var stem = relative.Substring(0, lastDot);        // "vendor.fonts.KaTeX_Main-Regular"
            // 文件名（最后一段）里可能含 '-' 等，但 '.' 在 EmbeddedResource 命名里都会被吃掉。
            // 我们规定：所有 '.' 都视作目录分隔；文件名不允许带 '.'（除扩展名外）。
            var diskPath = stem.Replace('.', Path.DirectorySeparatorChar) + ext;
            return Path.Combine(root, diskPath);
        }

        private static string ComputeManifest(Assembly asm, string[] names)
        {
            var sb = new StringBuilder();
            sb.Append(asm.GetName().Version).Append('\n');
            foreach (var n in names)
            {
                if (!n.StartsWith(ResourcePrefix, StringComparison.Ordinal)) continue;
                using (var s = asm.GetManifestResourceStream(n))
                {
                    sb.Append(n).Append('|').Append(s.Length).Append('\n');
                }
            }
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                return Convert.ToBase64String(hash);
            }
        }
    }
}
```

**重要约束**：所有 `Resources/Web/` 下的文件名（除扩展名外）**不能含 `.`**。这是已知限制，列入 README troubleshooting。例：`highlight-github.min.css` 里 `.min` 会被当作目录分隔——所以下载时改名为 `highlight-github-min.css`！

更正 Task 4 的下载步骤：

```bash
# Task 4 Step 2 修正：
curl -sSL -o highlight-github-min.css ...github.min.css
# 其他同理：
curl -sSL -o mermaid-min.js    ...mermaid.min.js
curl -sSL -o highlight-min.js  ...highlight.min.js
curl -sSL -o katex-min.js      ...katex.min.js
curl -sSL -o katex-min.css     ...katex.min.css
curl -sSL -o katex-auto-render-min.js ...auto-render.min.js
```

并把 `index.html`、`app.css` 中引用的文件名一并改为不含 `.min`：

`index.html` 改：
```html
<link rel="stylesheet" href="vendor/katex-min.css" />
<link rel="stylesheet" href="vendor/highlight-github-min.css" />
...
<script src="vendor/highlight-min.js"></script>
<script src="vendor/mermaid-min.js"></script>
<script src="vendor/katex-min.js"></script>
<script src="vendor/katex-auto-render-min.js"></script>
```

KaTeX 字体名带 `_`（如 `KaTeX_Main-Regular.woff2`），无 `.` 在 stem 部分（只在 `.woff2` 扩展名处），安全。

**如果你前面已经 commit 了 Task 4 的旧文件名**，先 git mv：

```bash
cd MarkdownViewerPlusPlus/Resources/Web/vendor
git mv highlight.min.js highlight-min.js
git mv highlight-github.min.css highlight-github-min.css
git mv mermaid.min.js mermaid-min.js
git mv katex.min.js katex-min.js
git mv katex.min.css katex-min.css
git mv katex-auto-render.min.js katex-auto-render-min.js
cd ../../../..
# 同步改 index.html 的引用
```

- [ ] **Step 4：跑测试确认通过**

```bash
dotnet test MarkdownViewerPlusPlus.Tests/ --filter WebResourceUnpackerTests 2>&1 | tail -10
```

预期：3 个测试通过。

如果 `Unpack_IsIdempotent_WhenManifestUnchanged` 失败，可能是 dotnet test 跑测试时主项目尚未编译出 EmbeddedResource。先 build 一次：

```bash
dotnet build MarkdownViewerPlusPlus.Tests/ 2>&1 | tail -5
dotnet test MarkdownViewerPlusPlus.Tests/ --no-build --filter WebResourceUnpackerTests
```

Linux 上主项目编译可能因为 WebView2 native 失败。绕开方案：临时把主项目 csproj 中的 `<PackageReference Include="Microsoft.Web.WebView2" ...>` 注释掉，跑完测试再恢复。WebResourceUnpacker 本身不依赖 WebView2，只依赖 Reflection。

- [ ] **Step 5：commit**

```bash
git add MarkdownViewerPlusPlus/Helper/WebResourceUnpacker.cs MarkdownViewerPlusPlus.Tests/WebResourceUnpackerTests.cs
# 如果 Task 4 文件名改了，也 git add 那些 rename
git commit -m "feat(web): add WebResourceUnpacker to extract embedded frontend assets"
```

---

### Task 6：WebView2RuntimeChecker（探测 + 缺失提示）

**Files:**
- Create: `MarkdownViewerPlusPlus/Helper/WebView2RuntimeChecker.cs`
- Create: `MarkdownViewerPlusPlus.Tests/WebView2RuntimeCheckerTests.cs`

- [ ] **Step 1：写单元测试**

新建 `MarkdownViewerPlusPlus.Tests/WebView2RuntimeCheckerTests.cs`：

```csharp
using Xunit;
using com.insanitydesign.MarkdownViewerPlusPlus.Helper;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Tests
{
    public class WebView2RuntimeCheckerTests
    {
        [Fact]
        public void IsAvailable_DoesNotThrow_OnAnyPlatform()
        {
            // 在 Linux 上一定返回 false；在 Windows 上根据系统而定。
            // 我们只验证不抛异常。
            var _ = WebView2RuntimeChecker.IsAvailable();
        }

        [Fact]
        public void GetDownloadUrl_ReturnsOfficialMicrosoftUrl()
        {
            var url = WebView2RuntimeChecker.GetDownloadUrl();
            Assert.StartsWith("https://", url);
            Assert.Contains("microsoft.com", url);
        }
    }
}
```

- [ ] **Step 2：跑测试确认失败**

```bash
dotnet test MarkdownViewerPlusPlus.Tests/ --filter WebView2RuntimeCheckerTests 2>&1 | tail -8
```

预期：编译失败。

- [ ] **Step 3：实现 WebView2RuntimeChecker**

新建 `MarkdownViewerPlusPlus/Helper/WebView2RuntimeChecker.cs`：

```csharp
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
        /// 显示一个引导对话框。在 IsAvailable() == false 时调用。
        /// 返回 true 表示用户点了"打开下载页"，调用方应自行 ShellExecute。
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
```

- [ ] **Step 4：跑测试**

```bash
dotnet test MarkdownViewerPlusPlus.Tests/ --filter WebView2RuntimeCheckerTests 2>&1 | tail -8
```

预期：在 Linux 上跑 `IsAvailable` 测试会成功（catch 到异常返回 false）。

如果 Linux 上 dotnet test 不能加载 Microsoft.Web.WebView2 程序集（Windows-only native dep），测试会编译失败。绕开方案：用 `Type.GetType` + 反射避免直接引用，但代码不够干净。**接受 Linux 上跑不了这个测试**，加 trait 跳过：

```csharp
[Fact(Skip = "Requires Windows for WebView2 reference assembly")]
public void IsAvailable_DoesNotThrow_OnAnyPlatform() { ... }
```

把 Skip 在 CI（Windows）上去掉。或者更简单：本 task 的两个测试都加 `[Trait("Platform", "Windows")]`，在 CI 上跑、本地略过。

- [ ] **Step 5：commit**

```bash
git add MarkdownViewerPlusPlus/Helper/WebView2RuntimeChecker.cs MarkdownViewerPlusPlus.Tests/WebView2RuntimeCheckerTests.cs
git commit -m "feat(runtime): add WebView2 runtime detection with install prompt"
```

---

### Task 7：WebView2Panel（封装 WebView2 控件 + 异步初始化 + JS 桥）

**Files:**
- Create: `MarkdownViewerPlusPlus/Forms/WebView2Panel.cs`

无单元测试（涉及 UI/COM 启动，xUnit 在 headless 上跑不动），靠手工/CI smoke 验证。

- [ ] **Step 1：实现 WebView2Panel**

新建 `MarkdownViewerPlusPlus/Forms/WebView2Panel.cs`：

```csharp
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using com.insanitydesign.MarkdownViewerPlusPlus.Helper;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Forms
{
    /// <summary>
    /// 用 WebView2 替代 HtmlPanel 的渲染面板。
    /// 异步初始化，未就绪前缓存 setMarkdownHtml 调用，就绪后回放。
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
                var script = $"window.MV.scrollToRatio({ratio.ToString(System.Globalization.CultureInfo.InvariantCulture)});";
                await webView.CoreWebView2.ExecuteScriptAsync(script);
            }
            catch
            {
                // 忽略偶发滚动注入失败
            }
        }

        public async Task PrintToPdfAsync(string filePath, CoreWebView2PrintSettings settings)
        {
            if (!ready) throw new InvalidOperationException("WebView2 not ready yet.");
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
```

- [ ] **Step 2：本地编译（确认语法）**

Linux 上完整编译主项目会因 WebView2 native 失败。只验证语法：

```bash
cd /root/oss/MarkdownViewerPlusPlus
dotnet build MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.csproj /p:RestorePackagesPath=$HOME/.nuget/packages 2>&1 | tail -20
```

如果只有 native 相关 warning（如 "could not find Microsoft.Web.WebView2.Core.dll native deps"），但 C# 语法 OK，就算通过。

如果 build 完全跑不起来，本地 step 跳过，靠 Task 12 的 CI 验证。

- [ ] **Step 3：commit**

```bash
git add MarkdownViewerPlusPlus/Forms/WebView2Panel.cs
git commit -m "feat(render): add WebView2Panel with async init and JS bridge"
```

---

### Task 8：把 MarkdownViewerRenderer 接到 WebView2Panel

**Files:**
- Modify: `MarkdownViewerPlusPlus/Forms/MarkdownViewerRenderer.cs`（整体替换）
- Modify: `MarkdownViewerPlusPlus/Forms/AbstractRenderer.cs`：第 380-392 行 `IsOutlookInstalled` 改为永远返回 false（暂时禁用 Outlook 邮件功能）
- Delete: `MarkdownViewerPlusPlus/Forms/MarkdownViewerHtmlPanel.cs`

- [ ] **Step 1：替换 MarkdownViewerRenderer.cs**

把 `MarkdownViewerPlusPlus/Forms/MarkdownViewerRenderer.cs` 整体改为：

```csharp
using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using static com.insanitydesign.MarkdownViewerPlusPlus.MarkdownViewer;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Forms
{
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
            base.Render(text, fileInfo);  // 触发 Markdig 解析 → ConvertedText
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
```

注意：`AbstractRenderer.ConvertedText` 是 protected——把其声明（第 60 行）改为 `protected` 即可（原本是 `protected virtual`，现在 setter 在 base.Render 里赋值，子类只读使用，OK 不动）。

如果编译报"无法访问 protected setter"，把 `AbstractRenderer.cs` 第 60 行：
```csharp
protected virtual string ConvertedText { get; set; }
```
不需要改。子类访问父类 protected 属性合法。

- [ ] **Step 2：删 MarkdownViewerHtmlPanel.cs**

```bash
cd /root/oss/MarkdownViewerPlusPlus
git rm MarkdownViewerPlusPlus/Forms/MarkdownViewerHtmlPanel.cs
```

- [ ] **Step 3：禁用 Outlook 邮件功能**

修改 `MarkdownViewerPlusPlus/Forms/AbstractRenderer.cs` 第 380-392 行 `IsOutlookInstalled` 方法：

```csharp
public bool IsOutlookInstalled()
{
    // Outlook Interop 在 SDK-style net472 项目里需要 COM Interop NuGet，
    // 暂时禁用邮件功能，1.0 前修复（issue #N）。
    return false;
}
```

并删除 csproj 里 Outlook 相关 Reference 注释（Task 1 已删）。

如果原代码里直接 `using Outlook = Microsoft.Office.Interop.Outlook;` 还在（AbstractRenderer.cs:12），把 using 和所有 `Outlook.*` 调用注释掉或删掉。简洁起见，**直接删 using + 把 `sendAsTextMail_Click` / `sendAsHTMLMail_Click` 方法体里的代码注释掉**。

具体：
- `AbstractRenderer.cs:12` 删除：`using Outlook = Microsoft.Office.Interop.Outlook;`
- `AbstractRenderer.cs:211-224` `sendAsTextMail_Click` 方法体清空，只留空大括号
- `AbstractRenderer.cs:231-244` `sendAsHTMLMail_Click` 方法体清空

- [ ] **Step 4：commit**

```bash
git add MarkdownViewerPlusPlus/Forms/MarkdownViewerRenderer.cs MarkdownViewerPlusPlus/Forms/AbstractRenderer.cs
git add -u  # 含删除
git commit -m "refactor(render): replace HtmlPanel with WebView2Panel; disable Outlook (temp)"
```

---

### Task 9：PDF 导出走 WebView2.PrintToPdfAsync

**Files:**
- Modify: `MarkdownViewerPlusPlus/Forms/AbstractRenderer.cs`：第 287-320 行 `exportAsPDFMenuItem_Click`
- Modify: `MarkdownViewerPlusPlus/Forms/MarkdownViewerRenderer.cs`：override PDF 导出方法

策略：把 `exportAsPDFMenuItem_Click` 在子类 override，调用 `WebView2Panel.PrintToPdfAsync`。父类版本保留旧 PDFsharp 实现但实际不被触发（一年内删除）。

更干净的做法：在父类把 `exportAsPDFMenuItem_Click` 改为虚方法，子类 override。

- [ ] **Step 1：在父类把方法标 virtual（如果还不是）**

查看 `AbstractRenderer.cs:287`：

```csharp
protected virtual void exportAsPDFMenuItem_Click(object sender, EventArgs e)
```

已经是 virtual（原项目就是）。✓

- [ ] **Step 2：清掉父类的 PDFsharp 实现**

把 `AbstractRenderer.cs:287-320` 整段替换为：

```csharp
protected virtual void exportAsPDFMenuItem_Click(object sender, EventArgs e)
{
    // PDF 导出实际由 MarkdownViewerRenderer 重写。父类保留空实现以便后续若有其他子类不支持 PDF 时能优雅处理。
    MessageBox.Show("PDF export is not implemented in this renderer.", "MarkdownViewer++ Next");
}
```

同时删除文件头部不再需要的 using：
- `using TheArtOfDev.HtmlRenderer.PdfSharp;` → 删
- `using PdfSharp.Pdf;` → 删
- `using System.Drawing.Printing;` → 保留（其他地方可能用）

也删除 `MilimiterToPoint` 方法（第 371-374 行）和 `BuildHtml` 中已被 HtmlTemplateBuilder 替代的内容（Task 3 已做）。

- [ ] **Step 3：在子类 override PDF 导出**

修改 `MarkdownViewerPlusPlus/Forms/MarkdownViewerRenderer.cs`，加入：

```csharp
using System.IO;
using Microsoft.Web.WebView2.Core;

// 在 class MarkdownViewerRenderer 内追加：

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

        settings.Orientation = opts.pdfOrientation == "Portrait"
            ? CoreWebView2PrintOrientation.Portrait
            : CoreWebView2PrintOrientation.Landscape;

        // PageSize 字符串如 "A4" / "Letter" → 转 inch
        SetPageSize(settings, opts.pdfPageSize);

        var margins = opts.GetMargins();
        // 旧版 margins 单位是 mm，WebView2 是 inch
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

private static void SetPageSize(CoreWebView2PrintSettings settings, string size)
{
    // 单位是 inch。常用尺寸映射。
    switch ((size ?? "A4").ToUpperInvariant())
    {
        case "LETTER": settings.PageWidth = 8.5;  settings.PageHeight = 11.0;  break;
        case "LEGAL":  settings.PageWidth = 8.5;  settings.PageHeight = 14.0;  break;
        case "A3":     settings.PageWidth = 11.69; settings.PageHeight = 16.54; break;
        case "A5":     settings.PageWidth = 5.83;  settings.PageHeight = 8.27;  break;
        case "A4":
        default:       settings.PageWidth = 8.27;  settings.PageHeight = 11.69; break;
    }
}
```

如果 `Options.pdfOrientation` 在原 OptionsPanelPDF 里是 `PdfSharp.PageOrientation` 枚举（不是 string），先 grep 确认：

```bash
grep -n "pdfOrientation\|pdfPageSize" MarkdownViewerPlusPlus/MarkdownViewerConfiguration.cs MarkdownViewerPlusPlus/Forms/OptionsPanelPDF.cs
```

如果是枚举，把上面 PDF 代码里的字符串比较换成枚举比较，并去掉对 PDFsharp 类型的依赖（Task 1 已把 PDFsharp 移除）。**必要时也要把 `MarkdownViewerConfiguration.cs` 里 `pdfOrientation` 字段改为 string，并改 `OptionsPanelPDF` UI 绑定。**这部分依赖 grep 结果决定，子任务化：

  - Step 3a：grep 出 `pdfOrientation` / `pdfPageSize` 的类型定义
  - Step 3b：如果是 PDFsharp 枚举，全部改为 string
  - Step 3c：同步改 `OptionsPanelPDF.Designer.cs` 里 ComboBox 的值绑定

- [ ] **Step 4：commit**

```bash
git add MarkdownViewerPlusPlus/Forms/
git commit -m "feat(pdf): switch PDF export to WebView2 PrintToPdfAsync"
```

---

## Stage C：改名、启动接入、CI、文档

### Task 10：改名为 MarkdownViewer++ Next（DLL/菜单/数据目录）

**Files:**
- Modify: `MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.csproj`：`<AssemblyName>` 改为 `MarkdownViewerPlusPlusNext`
- Modify: `MarkdownViewerPlusPlus/Properties/AssemblyInfo.cs`：`AssemblyTitle` 加 " Next"，`AssemblyVersion` 设为 `0.9.0.0`
- Modify: `MarkdownViewerPlusPlus/Main.cs`：`PluginName` 字段加 " Next"
- Modify: `MarkdownViewerPlusPlus/MarkdownViewerConfiguration.cs`：用户数据目录名加后缀 `Next`

- [ ] **Step 1：改 csproj AssemblyName**

把 `MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.csproj` 的：
```xml
<AssemblyName>MarkdownViewerPlusPlus</AssemblyName>
```
改为：
```xml
<AssemblyName>MarkdownViewerPlusPlusNext</AssemblyName>
```

- [ ] **Step 2：改 AssemblyInfo.cs**

```bash
cat MarkdownViewerPlusPlus/Properties/AssemblyInfo.cs
```

找到 `AssemblyTitle("MarkdownViewerPlusPlus")` → 改为 `AssemblyTitle("MarkdownViewer++ Next")`。
找到 `AssemblyVersion("0.8.2.0")` 和 `AssemblyFileVersion("0.8.2.0")` → 改为 `0.9.0.0`。

- [ ] **Step 3：改 Main.cs PluginName**

```bash
grep -n "PluginName" MarkdownViewerPlusPlus/Main.cs
```

找到形如 `public const string PluginName = "MarkdownViewer++";` 改为：
```csharp
public const string PluginName = "MarkdownViewer++ Next";
```

- [ ] **Step 4：改用户数据目录**

```bash
grep -n "Plugins\\\\Config\|ConfigDir\|GetConfigDirectory\|MarkdownViewerPlusPlus\\\\" MarkdownViewerPlusPlus/MarkdownViewerConfiguration.cs MarkdownViewerPlusPlus/MarkdownViewer.cs
```

找到原来插件用的配置目录名（一般是 Notepad++ Plugins/Config/MarkdownViewerPlusPlus），改为 `MarkdownViewerPlusPlusNext`。

- [ ] **Step 5：commit**

```bash
git add MarkdownViewerPlusPlus/
git commit -m "chore: rename plugin to MarkdownViewer++ Next"
```

---

### Task 11：启动时接入 RuntimeChecker

**Files:**
- Modify: `MarkdownViewerPlusPlus/MarkdownViewer.cs`：在 ToggleMarkdownViewerCommand（第一次打开 Viewer 时）做 Runtime 检测

- [ ] **Step 1：找到打开 Viewer 的入口**

```bash
grep -n "ToggleMarkdownViewerCommand\|ToggleToolbarIcon\|NPPM_DMMSHOW" MarkdownViewerPlusPlus/MarkdownViewer.cs
```

找到 `ToggleMarkdownViewerCommand`（用户点工具栏图标或 Ctrl+Shift+M 触发的方法）。

- [ ] **Step 2：插入 Runtime 检测**

在 `ToggleMarkdownViewerCommand` 方法体最开头加：

```csharp
using com.insanitydesign.MarkdownViewerPlusPlus.Helper;  // 文件头部已加则不重复
// ...
public void ToggleMarkdownViewerCommand()
{
    if (!WebView2RuntimeChecker.IsAvailable())
    {
        if (WebView2RuntimeChecker.ShowMissingDialog(null))
        {
            try
            {
                System.Diagnostics.Process.Start(WebView2RuntimeChecker.GetDownloadUrl());
            }
            catch { }
        }
        return;
    }
    // ... 原有逻辑
}
```

如果方法签名/位置不同，找到等价入口（用户首次"看到 Viewer"前的最后一个钩子点）。一般是这两个之一：
- `MarkdownViewer.ToggleMarkdownViewerCommand`
- `MarkdownViewer.SetToolBarIcon`

只插入一次检测足够——后续渲染都走 WebView2Panel 内部异步初始化。

- [ ] **Step 3：commit**

```bash
git add MarkdownViewerPlusPlus/MarkdownViewer.cs
git commit -m "feat: prompt user to install WebView2 runtime if missing"
```

---

### Task 12：GitHub Actions CI（windows-latest 编译 + 打包）

**Files:**
- Create: `.github/workflows/build.yml`

- [ ] **Step 1：建 CI 工作流**

新建 `.github/workflows/build.yml`：

```yaml
name: build

on:
  push:
    branches: [main, "feat/**"]
    tags: ["v*"]
  pull_request:
    branches: [main]

jobs:
  build:
    runs-on: windows-latest
    strategy:
      matrix:
        platform: [x86, x64]
    steps:
      - uses: actions/checkout@v4

      - name: Setup .NET
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '8.0.x'

      - name: Restore
        run: dotnet restore MarkdownViewerPlusPlus.sln

      - name: Build (Release / ${{ matrix.platform }})
        run: dotnet build MarkdownViewerPlusPlus/MarkdownViewerPlusPlus.csproj -c Release /p:Platform=${{ matrix.platform }} --no-restore

      - name: Test (AnyCPU)
        if: matrix.platform == 'x64'
        run: dotnet test MarkdownViewerPlusPlus.Tests/MarkdownViewerPlusPlus.Tests.csproj -c Release --no-build --verbosity normal

      - name: Stage zip contents
        shell: pwsh
        run: |
          $stage = "stage-${{ matrix.platform }}"
          New-Item -ItemType Directory -Path $stage | Out-Null
          $bin = "MarkdownViewerPlusPlus\bin\${{ matrix.platform }}\Release"
          if (-not (Test-Path $bin)) { $bin = "MarkdownViewerPlusPlus\bin\Release" }
          Copy-Item "$bin\*" $stage -Recurse -Force
          # 删 .pdb / .xml 减小体积
          Get-ChildItem $stage -Include *.pdb,*.xml -Recurse | Remove-Item -Force

      - name: Zip
        shell: pwsh
        run: |
          $version = "0.9.0-${{ github.run_number }}"
          Compress-Archive -Path "stage-${{ matrix.platform }}\*" -DestinationPath "MarkdownViewerPlusPlusNext-$version-${{ matrix.platform }}.zip"

      - name: Upload artifact
        uses: actions/upload-artifact@v4
        with:
          name: plugin-${{ matrix.platform }}
          path: "MarkdownViewerPlusPlusNext-*.zip"

  release:
    if: startsWith(github.ref, 'refs/tags/v')
    needs: build
    runs-on: ubuntu-latest
    permissions:
      contents: write
    steps:
      - uses: actions/download-artifact@v4
        with:
          path: dist
      - name: Create GitHub Release
        uses: softprops/action-gh-release@v2
        with:
          files: dist/**/*.zip
          generate_release_notes: true
```

- [ ] **Step 2：commit + push 触发 CI**

```bash
cd /root/oss/MarkdownViewerPlusPlus
git add .github/workflows/build.yml
git commit -m "ci: add GitHub Actions build workflow"
git push -u origin feat/webview2-rendering
```

- [ ] **Step 3：观察 CI 结果**

在 GitHub 上看 `feat/webview2-rendering` 分支的 Actions 跑通：
```bash
gh run watch -R huaguihai/MarkdownViewerPlusPlus 2>&1 | tail -20
```
或网页 https://github.com/huaguihai/MarkdownViewerPlusPlus/actions

预期：x86 / x64 build 都过；test job 过。

**常见失败 + 修法**：
- `MSBUILD : error MSB1009: Project file does not exist`：检查 sln/csproj 路径
- `error NU1605: Detected package downgrade`：在 csproj 加 `<PackageReference>` 显式指定下游包版本
- `error CS0234: 'Microsoft.Web.WebView2.Core' not found`：检查 WebView2 NuGet 版本与 SDK style csproj 兼容性

修一个推一个，直到绿。

---

### Task 13：README + CHANGELOG + golden.md fixtures

**Files:**
- Modify: `README.md`
- Create: `CHANGELOG.md`
- Create: `tests/fixtures/golden.md`

- [ ] **Step 1：写 golden.md**

```bash
mkdir -p /root/oss/MarkdownViewerPlusPlus/tests/fixtures
```

新建 `tests/fixtures/golden.md`：

````markdown
# MarkdownViewer++ Next — Rendering Golden Cases

Sections below MUST all render correctly. Compare to `docs/screenshots/v0.9.0/`.

## 1. GFM 表格

| Left | Center | Right |
|:-----|:------:|------:|
| a    |   b    |     c |
| 1    |   2    |     3 |

## 2. 任务列表

- [x] done
- [ ] todo

## 3. 代码块

```python
def hello(name: str) -> str:
    return f"hello, {name}"
```

```javascript
const sum = (a, b) => a + b;
console.log(sum(1, 2));
```

## 4. Mermaid

```mermaid
graph TD
    A[Start] --> B{Choice}
    B -->|Yes| C[OK]
    B -->|No| D[Cancel]
```

```mermaid
sequenceDiagram
    Alice->>Bob: Hello
    Bob-->>Alice: Hi
```

## 5. 数学公式

行内：$E = mc^2$ 与 $\\alpha + \\beta = \\gamma$。

块级：

$$
\\int_{-\\infty}^{\\infty} e^{-x^2} \\, dx = \\sqrt{\\pi}
$$

## 6. 删除线、强调、嵌套引用

~~deleted~~ **bold** *italic* `inline code`

> outer
> > nested
> > > deeper

## 7. 图片与链接

![logo](https://raw.githubusercontent.com/huaguihai/MarkdownViewerPlusPlus/main/MarkdownViewerPlusPlus/Resources/markdown-16x16-solid.png)

<https://example.com>
````

- [ ] **Step 2：改 README**

把 `README.md` 顶部加一段（在标题下、徽章后）：

```markdown
> **Fork notice**: This is an actively maintained fork of [nea/MarkdownViewerPlusPlus](https://github.com/nea/MarkdownViewerPlusPlus), which has been unmaintained since 2018. Renamed to **MarkdownViewer++ Next**. Compatible installation alongside the original (different DLL name).

## What's new in 0.9.0

- 🚀 Renderer switched from HtmlRenderer to **WebView2** (Edge Chromium kernel)
- ✅ GFM tables, task lists, strikethrough fully working
- ✅ **Mermaid** diagrams (flowchart, sequence, gantt, …)
- ✅ **KaTeX** math formulas (inline `$…$` and block `$$…$$`)
- ✅ **highlight.js** code highlighting (180+ languages)
- ✅ Markdig upgraded 0.15 → 0.37+
- ✅ PDF export uses Chromium printer (much better fidelity)
- ⚠️ Requires Microsoft Edge **WebView2 Runtime** (ships free with Win10 1803+/Win11; older systems: [download](https://developer.microsoft.com/en-us/microsoft-edge/webview2/))
- ⚠️ Outlook email integration temporarily disabled (see issue #N, to fix before 1.0)
```

- [ ] **Step 3：建 CHANGELOG**

新建 `CHANGELOG.md`：

```markdown
# Changelog

## [0.9.0] - 2026-05-21

### Inherited
- Forked from nea/MarkdownViewerPlusPlus@1a3dddc (last update 2018-04-29)

### Added
- WebView2-based rendering panel (Edge Chromium kernel)
- Mermaid 11.4.0 diagrams support
- KaTeX 0.16.11 math formulas support
- highlight.js 11.10.0 code highlighting
- xUnit test project with Markdig pipeline / template / unpacker coverage
- GitHub Actions CI (x86 + x64 builds)
- WebView2 Runtime detection with friendly install prompt

### Changed
- .NET Framework target: 4.0 → 4.7.2
- Project format: legacy → SDK-style with PackageReference
- Markdig: 0.15.0 → 0.37.0
- HTML template extracted to `HtmlTemplateBuilder`
- Markdown pipeline factory extracted to `MarkdownPipelineFactory`
- PDF export: PDFsharp → WebView2.PrintToPdfAsync (Chromium fidelity)
- Plugin DLL: `MarkdownViewerPlusPlus.dll` → `MarkdownViewerPlusPlusNext.dll` (coexists with original)
- Menu title: "MarkdownViewer++" → "MarkdownViewer++ Next"
- User data folder: `MarkdownViewerPlusPlus` → `MarkdownViewerPlusPlusNext`

### Removed
- HtmlRenderer.WinForms / HtmlRenderer.PdfSharp / HtmlRenderer.Core dependencies
- PDFsharp dependency
- ILMerge build step (multi-file distribution now)
- `Forms/MarkdownViewerHtmlPanel.cs`

### Known Limitations
- Outlook "Send as Email" temporarily disabled
- HTML export does not include rendered Mermaid/KaTeX (1.0 will inline SVG)
- Requires Win10 1803+ / Win11 (WebView2 Runtime)
```

- [ ] **Step 4：commit + push**

```bash
cd /root/oss/MarkdownViewerPlusPlus
git add README.md CHANGELOG.md tests/fixtures/golden.md
git commit -m "docs: add fork notice, changelog, and rendering golden fixtures"
git push
```

- [ ] **Step 5：在 Windows 装上 DLL，手工对照 golden.md 验收**

需要一台 Windows + Notepad++ 8.6+：

1. 下载 CI artifact `MarkdownViewerPlusPlusNext-0.9.0-x64.zip`
2. 解压到 `<Notepad++ install dir>\plugins\MarkdownViewerPlusPlusNext\`
3. 启动 Notepad++，打开 `tests/fixtures/golden.md`
4. Plugins → MarkdownViewer++ Next → 切显（Ctrl+Shift+M）
5. 逐节对照预期渲染

如果某一项不通：开 issue，分配回某个 task（一般是 Task 4 前端 / Task 7 WebView2Panel）。

- [ ] **Step 6：把首批截图存到 `docs/screenshots/v0.9.0/`**

```bash
mkdir -p docs/screenshots/v0.9.0
# 把手工截图（gfm-table.png / mermaid.png / katex.png / hljs.png）放进去
git add docs/screenshots/
git commit -m "docs: add v0.9.0 rendering baseline screenshots"
git push
```

---

## 全部完成后的发布步骤（不在本 plan 范围，但写在这供执行者参考）

```bash
# 在 main 分支
git checkout main
git merge --no-ff feat/webview2-rendering
git tag v0.9.0
git push origin main --tags
# CI 的 release job 会自动发 GitHub Release，带两个平台 zip
```

---

## Self-Review

**1. Spec coverage check**

| Spec 节 | 实现 task |
|---|---|
| §3 选型：WebView2 | Task 7 |
| §3 选型：.NET 4.7.2 | Task 1 |
| §3 选型：Markdig 0.37+ | Task 1（PackageRef）+ Task 3（pipeline） |
| §3 选型：不 fallback + 弹引导 | Task 6 + Task 11 |
| §3 选型：PDF 走 PrintToPdfAsync | Task 9 |
| §3 选型：命名 MarkdownViewer++ Next | Task 10 |
| §4.2 模块：WebView2Panel | Task 7 |
| §4.2 模块：MarkdownViewerRenderer 改 | Task 8 |
| §4.2 模块：AbstractRenderer 改 | Task 3 + Task 8 + Task 9 |
| §4.2 模块：WebView2RuntimeChecker | Task 6 + Task 11 |
| §4.2 模块：前端资源 | Task 4 |
| §4.3 资源解压到 LocalAppData + SetVirtualHostNameToFolderMapping | Task 5 + Task 7 |
| §5.1 pipeline 配置 | Task 3 |
| §5.2 ExecuteScriptAsync 注入 | Task 7 |
| §5.3 前端 enhance() | Task 4 |
| §5.4 同步滚动 | Task 7 + Task 8 |
| §5.5 PDF | Task 9 |
| §6 错误处理：Runtime 缺失/初始化失败/前端异常 | Task 6 / Task 7 / Task 4 |
| §7.1 单元测试 | Task 3 / Task 5 / Task 6 |
| §7.2 golden.md | Task 13 |
| §7.3 CI | Task 12 |
| §8 命名表 | Task 10 |
| §9 版本号 0.9.0 + CHANGELOG | Task 10 + Task 13 |

无遗漏。

**2. Placeholder scan**

无 TBD/TODO/"implement later"。Task 9 Step 3a-3c 是显式拆解的小步（grep 出类型后选分支），不是占位符。

**3. Type consistency**

- `WebResourceUnpacker.UnpackTo(string)` 一致
- `WebView2RuntimeChecker.IsAvailable() / GetDownloadUrl() / ShowMissingDialog(IWin32Window)` 三处签名一致
- `WebView2Panel.SetMarkdownHtmlAsync / ScrollByRatioAsync / PrintToPdfAsync / CreatePrintSettings` 与 `MarkdownViewerRenderer` 调用点匹配
- `HtmlTemplateBuilder.BuildShell / BuildStandalone` 与 `AbstractRenderer.BuildHtml` 调用匹配
- `MarkdownPipelineFactory.CreateDefault()` 与 `AbstractRenderer` 字段初始化匹配

一致。

**已知风险/灰色区**：
- Task 9 Step 3 中 `Options.pdfOrientation` 类型未确定，已显式拆为 3 个子步骤靠 grep 决定分支
- Linux 上 dotnet test 可能跑不动 Windows-only 程序集，已用 `[Trait]`/`[Skip]` 备选方案标注
- Task 1 删 Outlook 引用后 Task 8 同步禁用功能，已说明这是临时降级



