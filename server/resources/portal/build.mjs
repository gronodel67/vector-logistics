import { createHash } from 'node:crypto';
import { mkdir, readFile, readdir, rename, rm, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { build } from 'esbuild';

const source = new URL('./', import.meta.url);
const target = new URL('../../public/portal/', import.meta.url);
await mkdir(target, {recursive: true});
const previous = JSON.parse(await readFile(new URL('manifest.json', target), 'utf8').catch(error => {
    if (error.code !== 'ENOENT') throw error;
    return '{}';
}));
const manifest = {};
const entries = (await readdir(source)).filter(name => /\.(css|js)$/.test(name)).sort();
for (const name of entries) {
    const outfile = fileURLToPath(new URL(name, target));
    const result = await build({
        entryPoints: [fileURLToPath(new URL(name, source))],
        outfile,
        bundle: true,
        format: 'esm',
        minify: true,
        legalComments: 'inline',
        external: ['./inter.*.woff2'],
        plugins: [{
            name: 'editor-without-latex',
            setup(builder) {
                builder.onResolve({filter: /\/latex\.css$/}, () => ({path: 'latex', namespace: 'disabled-crepe-feature'}));
                builder.onLoad({filter: /.*/, namespace: 'disabled-crepe-feature'}, () => ({contents: '', loader: 'css'}));
            },
        }],
        write: false,
    });
    for (const file of result.outputFiles) {
        const output = file.path.split(/[\\/]/).at(-1);
        const hash = createHash('sha256').update(file.contents).digest('hex').slice(0, 12);
        const hashed = output.replace(/\.(css|js)$/, `.${hash}.$1`);
        manifest[output] = hashed;
        await writeFile(new URL(hashed, target), file.contents);
    }
}
for (const name of Object.keys(previous)) {
    if (/\.(webp|svg|woff2)$/.test(name)) manifest[name] = previous[name];
}
const temp = new URL('manifest.tmp', target);
await writeFile(temp, JSON.stringify(manifest, null, 2) + '\n');
await rename(temp, new URL('manifest.json', target));
for (const name of Object.values(previous)) {
    if (!(Object.values(manifest).includes(name)) && /^[a-z0-9.-]+\.[a-f0-9]{12}\.(js|css)$/.test(name)) {
        await rm(new URL(name, target), {force: true});
    }
}
