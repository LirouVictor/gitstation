import { build } from 'esbuild';
import { resolve } from 'node:path';
import { mkdir, copyFile, readFile, writeFile, rm } from 'node:fs/promises';

const outdir = 'dist';
await rm(outdir, { recursive: true, force: true });
await mkdir(outdir);
await build({
    entryPoints: {
        diff: resolve('diff.js'),
        'editor.worker': resolve('node_modules/monaco-editor/esm/vs/editor/editor.worker.js'),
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
await writeFile(outdir + '/textos.js', (await readFile('textos.js', 'utf8')).replace(/\r\n/g, '\n'));
for (const file of ['LICENSE', 'ThirdPartyNotices.txt']) {
    await copyFile('node_modules/monaco-editor/' + file, outdir + '/' + file);
}
