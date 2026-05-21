# MarkdownViewer++ Next — Rendering Golden Cases

Open this file in Notepad++ with the MarkdownViewer++ Next plugin enabled.
Every section below must render correctly. Compare against the screenshots in
`docs/screenshots/v0.9.0/` (added once a maintainer captures them).

## 1. GFM tables

| Left | Center | Right |
|:-----|:------:|------:|
| a    |   b    |     c |
| 1    |   2    |     3 |

Cells with **inline `code`** and *emphasis* should still align.

## 2. Task list

- [x] done
- [ ] todo
- [x] another done

## 3. Code blocks

```python
def hello(name: str) -> str:
    return f"hello, {name}"
```

```javascript
const sum = (a, b) => a + b;
console.log(sum(1, 2));
```

```rust
fn main() {
    println!("Hello, world!");
}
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

## 5. Math (KaTeX)

Inline: $E = mc^2$ and $\alpha + \beta = \gamma$.

Block:

$$
\int_{-\infty}^{\infty} e^{-x^2} \, dx = \sqrt{\pi}
$$

$$
\begin{pmatrix} a & b \\ c & d \end{pmatrix} \begin{pmatrix} x \\ y \end{pmatrix}
= \begin{pmatrix} ax + by \\ cx + dy \end{pmatrix}
$$

## 6. Emphasis, strikethrough, nested quotes

~~deleted~~ **bold** *italic* `inline code`

> outer
> > nested
> > > deeper

## 7. Images and links

![logo](https://raw.githubusercontent.com/huaguihai/MarkdownViewerPlusPlus/main/MarkdownViewerPlusPlus/Resources/markdown-16x16-solid.png)

<https://example.com>

[link with title](https://example.com "an example")
