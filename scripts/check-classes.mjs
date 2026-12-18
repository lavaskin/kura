#!/usr/bin/env node
import { readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('..', import.meta.url));
const SRC = join(ROOT, 'src');
const VENDORED = join(SRC, 'app/ui');

const PALETTE = 'slate|gray|zinc|neutral|stone|mauve|olive|mist|taupe|red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose';
const COLOR_UTILITIES = 'bg|text|border(?:-[xytrblse])?|ring|ring-offset|outline|fill|stroke|from|via|to|decoration|shadow|inset-shadow|inset-ring|accent|caret|divide|placeholder';

const RULES = [
	{
		test: (token) => token.includes('['),
		why: 'a bracket value or selector: put it in the component\'s stylesheet, with a Not Tailwind: <why> comment over the rule',
	},
	{
		test: (_, utility) => new RegExp(`^-?(${COLOR_UTILITIES})-(${PALETTE})-\\d+(/\\d+)?$`).test(utility) || /^-?(bg|text|border|ring|fill|stroke)-(black|white)(\/\d+)?$/.test(utility),
		why: 'a colour from Tailwind\'s palette: use a theme colour (docs/design.md, Colour)',
	},
	{
		test: (_, utility) => /^text-([2-9]?xl)(\/.*)?$/.test(utility),
		why: 'a text size off the scale: use text-xs, text-sm, text-base, text-lg or text-title (docs/design.md, Type)',
	},
];

function utilityOf(token) {
	let depth = 0;
	let start = 0;
	for (let i = 0; i < token.length; i++) {
		if (token[i] === '[') depth++;
		else if (token[i] === ']') depth--;
		else if (token[i] === ':' && depth === 0) start = i + 1;
	}
	return token.slice(start).replace(/^!/, '');
}

function lineAt(source, index) {
	return source.slice(0, index).split('\n').length;
}

function* classLists(source) {
	for (const match of source.matchAll(/\bclass="([^"]*)"/g)) yield { text: match[1], index: match.index };
	for (const match of source.matchAll(/\bclass:\s*(['"`])([^'"`]*)\1/g)) yield { text: match[2], index: match.index };
	for (const match of source.matchAll(/\[class\.([^\]=\s]+)\]/g)) yield { text: match[1], index: match.index };
}

function* filesIn(directory) {
	for (const entry of readdirSync(directory, { withFileTypes: true })) {
		const path = join(directory, entry.name);
		if (path === VENDORED) continue;
		if (entry.isDirectory()) yield* filesIn(path);
		else yield path;
	}
}

const problems = [];

for (const path of filesIn(SRC)) {
	const file = relative(ROOT, path);
	const source = readFileSync(path, 'utf8');

	if (path.endsWith('.css')) {
		for (const match of source.matchAll(/@apply\b/g)) {
			problems.push(`${file}:${lineAt(source, match.index)}: @apply: write the utilities in the template, or make a component`);
		}
		continue;
	}
	if (!/\.(html|ts)$/.test(path) || path.endsWith('.spec.ts')) continue;

	for (const match of source.matchAll(/\sstyle="[^"]*"/g)) {
		problems.push(`${file}:${lineAt(source, match.index)}: a style attribute: use utilities, or a [style.x] binding for a value that changes`);
	}
	for (const { text, index } of classLists(source)) {
		for (const token of text.split(/\s+/).filter(Boolean)) {
			const rule = RULES.find((candidate) => candidate.test(token, utilityOf(token)));
			if (rule) problems.push(`${file}:${lineAt(source, index)}: ${token} is ${rule.why}`);
		}
	}
}

if (problems.length > 0) {
	for (const problem of problems) console.error(problem);
	console.error(`\n${problems.length} problem${problems.length === 1 ? '' : 's'} with the design system (docs/design.md).`);
	process.exit(1);
}
console.log('Every template class is within the design system.');
