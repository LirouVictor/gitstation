import { build } from 'esbuild';
import { resolve } from 'node:path';
import { mkdir, copyFile, rm } from 'node:fs/promises';

const outdir = 'dist';
await rm(outdir, { recursive: true, force: true });
await mkdir(outdir);
await build({
    entryPoints: {
        diff: resolve('diff.js'),
        'editor.worker': resolve('node_modules/monaco-editor/esm/vs/editor/editor.worker.js'),
        'json.worker': resolve('node_modules/monaco-editor/esm/vs/language/json/json.worker.js'),
        'css.worker': resolve('node_modules/monaco-editor/esm/vs/language/css/css.worker.js'),
        'html.worker': resolve('node_modules/monaco-editor/esm/vs/language/html/html.worker.js'),
        'ts.worker': resolve('node_modules/monaco-editor/esm/vs/language/typescript/ts.worker.js'),
    },
    outdir,
    bundle: true,
    splitting: true,
    format: 'esm',
    minify: true,
    loader: { '.ttf': 'file' },
    legalComments: 'eof',
});
for (const file of ['index.html', 'style.css']) await copyFile(file, outdir + '/' + file);
for (const file of ['LICENSE', 'ThirdPartyNotices.txt']) {
    await copyFile('node_modules/monaco-editor/' + file, outdir + '/' + file);
}
