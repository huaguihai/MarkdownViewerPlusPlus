# MarkdownViewer++ Next — WebView2 渲染重构设计文档

| 项 | 值 |
|---|---|
| 日期 | 2026-05-21 |
| 作者 | huaguihai |
| 状态 | Draft，待评审 |
| 目标版本 | 0.9.0（首个 Next 版本） |
| 上游 | nea/MarkdownViewerPlusPlus（已停更于 2018-04-29） |

## 1. 背景

MarkdownViewer++ 是 Notepad++ 的一个停滞已久（最后一次提交在 2018 年）的 Markdown 实时预览插件。当前渲染问题严重：GFM 表格、代码高亮、Mermaid 流程图、KaTeX 数学公式等常见 Markdown 特性**几乎全部失效**。

根本原因是渲染路径上 `HtmlRenderer.WinForms 1.5.1-beta3` 这个纯 C# HTML 引擎只支持 CSS 2.1 子集，无法支持 flex/grid/JS，导致：
- Markdig 输出的标准 HTML+CSS 表格被画错
- 任何依赖 JS 的能力（Mermaid/KaTeX/highlight.js）完全不可用
- 升级 Markdig 也无法解决问题——天花板在渲染层

## 2. 目标 / 非目标

### 目标
1. **核心**：Notepad++ 内的 Markdown 预览能正确渲染 GFM 表格、代码高亮、Mermaid 图表、数学公式
2. 保留原有功能：同步滚动、HTML 导出、PDF 导出、自定义 CSS、Outlook 邮件、剪贴板复制
3. 命名为 `MarkdownViewerPlusPlus-Next`，DLL 名 `MarkdownViewerPlusPlusNext.dll`，可与原版并存
4. Linux/Mac 开发，CI 编译发布（GitHub Actions windows-latest runner）

### 非目标
- 不脱离 Notepad++ 做独立应用
- 不改造命令栏 UI 风格
- 不引入"主题市场"等扩展机制（YAGNI）
- 不支持 Win7/Win8/无 WebView2 Runtime 环境——检测不到就弹引导提示
- 不做 Markdown 编辑（仅预览）

## 3. 技术选型

| 决策 | 选择 | 理由 |
|---|---|---|
| 渲染面板 | **WebView2**（Edge Chromium 内核） | 浏览器级渲染，能跑任何前端方案 |
| 集成方式 | `Microsoft.Web.WebView2.WinForms` NuGet | 官方提供 WinForms 控件，与现有 Form 结构无缝替换 |
| Runtime 缺失策略 | **不 fallback**，弹引导提示 | 保留 fallback 会让核心功能在部分用户处失效，违背产品定位 |
| 渲染管线 | C# 出 HTML 框架 + 前端 JS 增强 | Markdig 出基础 HTML，Mermaid/KaTeX/highlight.js 在 WebView2 内执行 |
| Markdig 版本 | 升到最新稳定（>= 0.37） | 修复大量 GFM 兼容性 bug，新增 GenericAttributes / SmartyPants |
| .NET 目标 | **从 net40 升到 net472** | WebView2 NuGet 不支持 net40；net472 几乎所有现役 Win10/11 都自带 |
| 命名 | `MarkdownViewerPlusPlus-Next` | 暗示延续 + 与原版并存 |
| PDF 导出 | 改走 WebView2 自带的 `PrintToPdfAsync` | PDFsharp 路径同样吃 HtmlRenderer 的亏，统一到浏览器内核 |

## 4. 架构

### 4.1 整体调用链（新）

```
Notepad++ 编辑器内容变化
   ↓
MarkdownViewer.Update()                       [MarkdownViewer.cs，不变]
   ↓
renderer.Render(text, fileInfo)               [MarkdownViewerRenderer.cs，签名不变]
   ↓ ① Markdig 转 HTML（同前，仅升级版本）
   ↓ ② 把 HTML payload 通过 JS 注入到 WebView2
   webView2.ExecuteScriptAsync($"window.MV.setBody({json})")
   ↓ ③ 前端 JS 接收 → 替换 #content → 触发 Mermaid/KaTeX/highlight.js 重渲染
```

### 4.2 模块边界

| 模块 | 文件 | 职责 | 接口 |
|---|---|---|---|
| 渲染面板 | `Forms/WebView2Panel.cs`（新） | 封装 WebView2 控件 + 异步初始化 + JS 桥接 | `SetMarkdownHtml(string)`、`ScrollByRatio(double)`、`PrintToPdfAsync(path, options)` |
| 渲染器 | `Forms/MarkdownViewerRenderer.cs`（改） | 用 `WebView2Panel` 替换 `MarkdownViewerHtmlPanel` | 对外 API 不变（`Render`、`ScrollByRatioVertically`） |
| 抽象渲染器 | `Forms/AbstractRenderer.cs`（改） | 升级 Markdig pipeline；`BuildHtml` 模板加 JS 占位 | 对外 API 不变 |
| Runtime 探测 | `Helper/WebView2RuntimeChecker.cs`（新） | 启动时检测 WebView2 Runtime，缺失则弹提示 | `static bool IsAvailable()`、`static void ShowMissingDialog()` |
| 前端资源 | `Resources/Web/index.html`、`app.js`、`vendor/` | HTML 模板 + Mermaid/KaTeX/highlight.js | 嵌入 DLL 作为 Embedded Resource，运行时解压到临时目录 |
| 配置 | `MarkdownViewerConfiguration.cs`（小改） | 新增主题/前端特性开关 | 沿用现有 `Options` 结构 |

### 4.3 前端资源打包

**问题**：前端依赖（Mermaid ~700KB、KaTeX ~280KB、highlight.js ~200KB）需要离线可用，不能联网 CDN。

**方案**：
1. 构建时把前端文件作为 Embedded Resource 编译进 DLL
2. 插件首次加载时解压到 `%LOCALAPPDATA%\MarkdownViewerPlusPlus-Next\webroot\`
3. WebView2 用 `SetVirtualHostNameToFolderMapping("mvpp.local", webroot, CoreWebView2HostResourceAccessKind.Allow)` 把这个目录映射成虚拟主机
4. 加载 `https://mvpp.local/index.html`

**优点**：单 DLL 分发；用户无网也能用；版本一致

**前端版本固定**：
- Mermaid: 11.4.0
- KaTeX: 0.16.11
- highlight.js: 11.10.0

## 5. 数据流细节

### 5.1 Markdown → HTML（C# 侧）

```csharp
// AbstractRenderer.cs
protected MarkdownPipeline markdownPipeline = new MarkdownPipelineBuilder()
    .UseAdvancedExtensions()      // GFM 表格/任务列表/Footnote 等
    .UseGenericAttributes()
    .UseSoftlineBreakAsHardlineBreak()  // 可配置
    .Build();
```

代码块的 ` ```mermaid ` 和 ` ```math ` 不在 C# 侧转换，**保留原始 `<pre><code class="language-mermaid">...</code></pre>`**，由前端 JS 接管。

### 5.2 HTML → WebView2（注入）

```csharp
// WebView2Panel.cs
public async Task SetMarkdownHtml(string html)
{
    await EnsureInitialized();
    string json = JsonSerializer.Serialize(html);  // 避免转义问题
    await webView.CoreWebView2.ExecuteScriptAsync($"window.MV.setBody({json});");
}
```

### 5.3 前端 JS（app.js 骨架）

```javascript
window.MV = {
    setBody(html) {
        document.getElementById('content').innerHTML = html;
        this.enhance();
    },
    enhance() {
        // 1) 代码高亮（除 mermaid/math 外）
        document.querySelectorAll('pre code:not(.language-mermaid):not(.language-math)')
            .forEach(el => hljs.highlightElement(el));
        // 2) Mermaid
        mermaid.run({ querySelector: '.language-mermaid' });
        // 3) KaTeX：行内 $...$ / 块级 $$...$$ 由 auto-render 处理
        renderMathInElement(document.getElementById('content'));
    },
    scrollToRatio(r) {
        const el = document.documentElement;
        el.scrollTop = (el.scrollHeight - el.clientHeight) * r;
    }
};
```

### 5.4 同步滚动

旧路径：`HtmlPanel.VerticalScroll.Value = max * ratio`（同步）
新路径：`webView.CoreWebView2.ExecuteScriptAsync($"window.MV.scrollToRatio({ratio})")`（异步，fire-and-forget）

`Update()` 那侧调用方不需要感知异步——继续 fire-and-forget。

### 5.5 PDF 导出

旧：`HtmlRenderer.PdfSharp.PdfGenerator.GeneratePdf(html, config)`
新：

```csharp
await EnsureInitialized();
await webView.CoreWebView2.PrintToPdfAsync(path, new CoreWebView2PrintSettings {
    PageWidth = ..., PageHeight = ..., MarginTop = ..., ...
});
```

`OptionsPanelPDF` UI 不动，仅适配字段映射。

## 6. 错误处理

| 场景 | 处理 |
|---|---|
| WebView2 Runtime 缺失 | 启动检测，弹 MessageBox 含官方下载链接，插件停用 |
| WebView2 初始化失败（极少见，如用户数据目录权限不足） | 弹错误对话框，渲染面板显示纯文本错误信息 |
| 前端 JS 执行异常（用户 Markdown 含畸形 Mermaid 等） | 在前端 `enhance()` 内 try/catch 每个 enhancer，单个块出错只影响该块 |
| Markdig 抛异常 | 沿用现有行为（基本不会发生） |
| 网络图片加载失败 | WebView2 自带处理（显示 broken image），不接管 |

## 7. 测试

### 7.1 单元测试（新增）

新建 `MarkdownViewerPlusPlusNext.Tests` 项目（xUnit + net472）：
- Markdig pipeline 配置：给定输入 → 输出 HTML 含预期标签（断言 GFM 表格、Mermaid 代码块原样保留、任务列表 checkbox）
- HTML 模板构建：`BuildHtml` 输出符合预期结构

### 7.2 集成/手工测试用例

写一份 `tests/fixtures/golden.md`，涵盖：
- GFM 表格（含对齐、跨行）
- ` ```language ` 代码块若干语言
- ` ```mermaid ` 流程图、时序图、甘特图
- 行内 `$E=mc^2$` 与块级 `$$\int...$$`
- 任务列表、Footnote、删除线、Emoji
- 自动链接、图片、SVG

CI 不跑 UI 测试（Notepad++ headless 太麻烦），由维护者本地装上 DLL 后**对照 golden.md 逐项目视**，并把截图存到 `docs/screenshots/v0.9.0/` 作为回归基线。

### 7.3 CI

GitHub Actions `build.yml`：
- runs-on: `windows-latest`
- 安装 .NET Framework 4.7.2 dev pack（runner 自带）
- `msbuild /p:Configuration=Release`
- 打 zip 含 `MarkdownViewerPlusPlusNext.dll` + 嵌入的 web resources
- 推 tag 时附到 GitHub Release

## 8. 命名与目录

| 项 | 旧 | 新 |
|---|---|---|
| 解决方案文件 | `MarkdownViewerPlusPlus.sln` | 保留（避免 git 历史断裂） |
| 项目目录 | `MarkdownViewerPlusPlus/` | 保留 |
| 程序集名 | `MarkdownViewerPlusPlus` | `MarkdownViewerPlusPlusNext` |
| 命名空间 | `com.insanitydesign.MarkdownViewerPlusPlus` | 保留（致敬原作者 + 减少 diff） |
| 用户菜单标题 | `MarkdownViewer++` | `MarkdownViewer++ Next` |
| 用户数据目录 | （沿用 Notepad++ Plugins Config） | 新目录 `MarkdownViewerPlusPlusNext` 避免误读原版配置 |
| 仓库默认分支 | `master` | `main`（顺手现代化） |

## 9. 版本与发布

- 首版 `0.9.0`（区别于上游 0.8.2，预留 1.0 给"功能稳定+文档齐"里程碑）
- CHANGELOG 区分 "Inherited" / "Added" / "Changed" / "Fixed"
- README 顶部明确说明是 fork，标注上游仓库与停更原因

## 10. 开放问题（已有倾向）

| 问题 | 倾向 |
|---|---|
| 暗色主题 | 1.0 前不做，跟随系统主题足够 |
| 自定义 CSS UI 风格 | 沿用，不重写 OptionsPanelHTML |
| Mermaid 主题切换 | 1.0 前用 default，options 里加开关在 1.0 后 |
| 自动滚动方向（Viewer → Editor 反向同步） | 不做，原项目就单向 |

## 11. 风险与缓解

| 风险 | 概率 | 影响 | 缓解 |
|---|---|---|---|
| WebView2 异步初始化与 Notepad++ 事件循环冲突 | 中 | 中 | 用 `TaskCompletionSource` 缓存初始化前的 HTML，初始化完成后回放 |
| 前端资源解压失败（如杀软拦截） | 低 | 中 | 失败时落到 `%TEMP%`，再失败弹错误 |
| 嵌入资源使 DLL 体积膨胀到 ~2MB | 高 | 低 | 接受，Notepad++ 插件几 MB 很常见 |
| Notepad++ 32/64 位都要支持 | 中 | 中 | WebView2 NuGet 含两份 native，msbuild 分别打 x86/x64 zip |
| 原项目 PluginInfrastructure 已老旧 | 低 | 低 | 暂不动，1.0 后跟随 Notepad++ 官方模板更新 |

## 12. 不在本 spec 范围

- 暗色主题完整实现
- 双向滚动同步
- 编辑功能
- 插件市场分发（先 GitHub Release，进 plugin-list 是后续 PR）
- 国际化（i18n）
