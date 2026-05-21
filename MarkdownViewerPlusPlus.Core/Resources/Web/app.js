(function () {
  // Cache HTML / scroll commands that arrive before DOMContentLoaded.
  let pendingHtml = null;
  let pendingScroll = null;
  let ready = false;

  function enhance() {
    const root = document.getElementById('content');
    if (!root) return;

    // 1) Syntax highlighting (skip mermaid / math fences).
    try {
      root.querySelectorAll('pre code').forEach((el) => {
        if (el.classList.contains('language-mermaid')) return;
        if (el.classList.contains('language-math')) return;
        hljs.highlightElement(el);
      });
    } catch (e) {
      console.warn('hljs failed', e);
    }

    // 2) Mermaid: Markdig's DiagramExtension already emits <div class="mermaid">.
    try {
      const blocks = root.querySelectorAll('.mermaid');
      if (blocks.length > 0) {
        mermaid.initialize({ startOnLoad: false, theme: 'default', securityLevel: 'loose' });
        mermaid.run({ nodes: blocks });
      }
    } catch (e) {
      console.warn('mermaid failed', e);
    }

    // 3) KaTeX: inline $...$ and block $$...$$.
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
      if (!ready) {
        pendingScroll = r;
        return;
      }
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
    if (pendingScroll !== null) {
      const r = pendingScroll;
      pendingScroll = null;
      window.MV.scrollToRatio(r);
    }
  });
})();
