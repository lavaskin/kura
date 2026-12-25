#!/usr/bin/env node
import { readFileSync } from 'node:fs';
import { siteFiles } from './site-files.mjs';

const THEME = new Set(['src/styles.css', 'src/theme.css']);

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

const HEX_COLOUR = /(?:^|[;{\s])[\w-]+\s*:[^;{}\n'"`]*?(?<=[\s:,(])#(?:[0-9a-f]{8}|[0-9a-f]{6}|[0-9a-f]{3,4})\b/gim;

function utilityOf(token) {
	let depth = 0;
	let start = 0;
	for (let i = 0; i < token.length; i++) {
		if (token[i] === '[') depth++;
		else if (token[i] === ']') depth--;
		else if (token[i] === ':' && depth === 0) start = i + 1;
	}
	return token.slice(start).replace(/^!|!$/g, '');
}

function lineAt(source, index) {
	return source.slice(0, index).split('\n').length;
}

function literalsIn(expression) {
	return [...expression.matchAll(/'([^']*)'|"([^"]*)"|`([^`]*)`/g)].map((match) => match[1] ?? match[2] ?? match[3]);
}

function* classLists(source) {
	for (const match of source.matchAll(/\bclass=(["'])(.*?)\1/gs)) yield { text: match[2], index: match.index };
	for (const match of source.matchAll(/\bclass:\s*(['"`])([^'"`]*)\1/g)) yield { text: match[2], index: match.index };
	for (const match of source.matchAll(/\[class\.([^\]=\s]+)\]/g)) yield { text: match[1], index: match.index };
	for (const match of source.matchAll(/\[(?:class|ngClass)\]=(["'])(.*?)\1/gs)) {
		for (const text of literalsIn(match[2])) yield { text, index: match.index };
	}
	for (const match of source.matchAll(/(['"])\[class\]\1\s*:\s*(['"`])(.*?)\2/gs)) {
		for (const text of literalsIn(match[3])) yield { text, index: match.index };
	}
}

const problems = [];
const report = (file, source, index, message) => problems.push(`${file}:${lineAt(source, index)}: ${message}`);

for (const { path, file } of siteFiles()) {
	const stylesheet = path.endsWith('.css');
	const script = path.endsWith('.ts') && !path.endsWith('.spec.ts');
	if (!stylesheet && !script && !path.endsWith('.html')) continue;
	const source = readFileSync(path, 'utf8');

	if (stylesheet || script) {
		for (const match of source.matchAll(/@apply\b/g)) {
			report(file, source, match.index, '@apply: write the utilities in the template, or make a component');
		}
	}
	if ((stylesheet && !THEME.has(file)) || script) {
		for (const match of source.matchAll(HEX_COLOUR)) {
			report(file, source, match.index, 'a hex colour: use a theme colour (docs/design.md, Colour)');
		}
	}
	if (stylesheet) continue;

	for (const match of source.matchAll(/\sstyle=["']/g)) {
		report(file, source, match.index, 'a style attribute: use utilities, or a [style.x] binding for a value that changes');
	}
	for (const { text, index } of classLists(source)) {
		for (const token of text.split(/\s+/).filter(Boolean)) {
			const rule = RULES.find((candidate) => candidate.test(token, utilityOf(token)));
			if (rule) report(file, source, index, `${token} is ${rule.why}`);
		}
	}
}

if (problems.length > 0) {
	for (const problem of problems) console.error(problem);
	console.error(`\n${problems.length} problem${problems.length === 1 ? '' : 's'} with the design system (docs/design.md).`);
	process.exit(1);
}
console.log('Every template class is within the design system.');
