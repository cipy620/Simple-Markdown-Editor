import { copyFileSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const out = process.argv[2];
mkdirSync(out, { recursive: true });

const assets = [
  ['codemirror.css', 'codemirror@5.65.21/lib/codemirror.css'],
  ['codemirror.js', 'codemirror@5.65.21/lib/codemirror.js'],
  ['github-markdown-dark.css', 'github-markdown-css@5.5.1/github-markdown-dark.css'],
  ['github-markdown-light.css', 'github-markdown-css@5.5.1/github-markdown-light.css'],
  ['highlight-dark.css', '@highlightjs/cdn-assets@11.9.0/styles/github-dark.min.css'],
  ['highlight-light.css', '@highlightjs/cdn-assets@11.9.0/styles/github.min.css'],
  ['highlight.js', '@highlightjs/cdn-assets@11.9.0/highlight.min.js'],
  ['marked.js', 'marked@9.1.6/marked.min.js'],
  ['purify.js', 'dompurify@3.5.1/dist/purify.min.js'],
];

function replaceOnce(text, token, replacement) {
  if (text.indexOf(token) < 0 || text.indexOf(token) !== text.lastIndexOf(token)) {
    throw Error(`Expected exactly one ${token} in the shared editor`);
  }
  return text.replace(token, () => replacement);
}

const source = readFileSync('../markdown-renderer.html', 'utf8');
const headEnd = source.indexOf('</head>');
if (headEnd < 0) throw Error('Missing editor head');
let head = source.slice(0, headEnd).replace(/^<link data-web-only\b[^\r\n]*>\r?\n/gm, '');
for (const [name, pin] of assets) {
  head = replaceOnce(head, `https://cdn.jsdelivr.net/npm/${pin}`, `/${name}`);
  copyFileSync(`node_modules/${pin.replace(/@[\d.]+\//, '/')}`, join(out, name));
}
if (/<(?:script|link)\b[^>]*(?:src|href)="https?:/i.test(head)) throw Error('Unbundled editor asset');

const body = source.slice(headEnd);
const script = body.match(/<script>\s*([\s\S]*?)<\/script>/g);
if (script?.length !== 1) throw Error('Expected one inline app script');
writeFileSync(join(out, 'editor.js'), script[0].slice('<script>'.length, -'</script>'.length));
writeFileSync(join(out, 'index.html'), head + replaceOnce(body, script[0], '<script src="/editor.js"></script>'));
