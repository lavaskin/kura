import { readdirSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('..', import.meta.url));
const SRC = join(ROOT, 'src');
const SPARTAN = join(SRC, 'app/ui');

function* filesIn(directory) {
	for (const entry of readdirSync(directory, { withFileTypes: true })) {
		const path = join(directory, entry.name);
		if (path === SPARTAN) continue;
		if (entry.isDirectory()) yield* filesIn(path);
		else yield { path, file: relative(ROOT, path) };
	}
}

export const siteFiles = () => filesIn(SRC);
