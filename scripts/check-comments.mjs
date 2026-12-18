#!/usr/bin/env node
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import ts from 'typescript';

const ROOT = fileURLToPath(new URL('..', import.meta.url));
const BASELINE = join(ROOT, 'scripts/comment-baseline.json');

const NOT_TAILWIND = /Not Tailwind:/;

const TOOL_DIRECTIVES = [
	/^\/[/*]\s*@ts-expect-error\b/,
	/\bprettier-ignore\b/,
	/@vitest-environment\b/,
	/^\/\/\/\s*<reference\b/,
	/^#!/,
	/^#\s*shellcheck\b/,
];

const isAllowed = (text, inStylesheet) =>
	(inStylesheet && NOT_TAILWIND.test(text)) || TOOL_DIRECTIVES.some((pattern) => pattern.test(text.trim()));

function linesAt(source) {
	const starts = [0];
	for (let i = 0; i < source.length; i++) if (source[i] === '\n') starts.push(i + 1);
	return (position) => {
		let low = 0;
		let high = starts.length - 1;
		while (low < high) {
			const middle = (low + high + 1) >> 1;
			if (starts[middle] <= position) low = middle;
			else high = middle - 1;
		}
		return low + 1;
	};
}

function stringEnd(source, open) {
	const quote = source[open];
	for (let i = open + 1; i < source.length; i++) {
		if (source[i] === '\\') i++;
		else if (source[i] === quote) return i;
		else if (source[i] === '\n' && quote !== '`') return i - 1;
	}
	return source.length - 1;
}

function cStyleComments(source, { lineComments, quotes = ['"', "'"] }) {
	const ranges = [];
	for (let i = 0; i < source.length; i++) {
		const char = source[i];
		if (quotes.includes(char)) {
			i = stringEnd(source, i);
		} else if (char === 'u' && source.startsWith('url(', i)) {
			const end = source.indexOf(')', i);
			i = end === -1 ? source.length : end;
		} else if (char === '/' && source[i + 1] === '*') {
			const end = source.indexOf('*/', i + 2);
			const stop = end === -1 ? source.length : end + 2;
			ranges.push([i, stop]);
			i = stop - 1;
		} else if (lineComments && char === '/' && source[i + 1] === '/') {
			const end = source.indexOf('\n', i);
			const stop = end === -1 ? source.length : end;
			ranges.push([i, stop]);
			i = stop - 1;
		}
	}
	return ranges;
}

const stylesheet = (ranges) => ranges.map(([start, end]) => [start, end, true]);

function htmlComments(source) {
	const ranges = [];
	let from = 0;
	let open;
	while ((open = source.indexOf('<!--', from)) !== -1) {
		const end = source.indexOf('-->', open + 4);
		const stop = end === -1 ? source.length : end + 3;
		ranges.push([open, stop]);
		from = stop;
	}
	return ranges;
}

function hashComments(source, { docstrings = false } = {}) {
	const ranges = [];
	let lineStart = true;
	for (let i = 0; i < source.length; i++) {
		const char = source[i];
		if (char === '\n') {
			lineStart = true;
			continue;
		}
		if (docstrings && (source.startsWith('"""', i) || source.startsWith("'''", i))) {
			const end = source.indexOf(source.slice(i, i + 3), i + 3);
			const stop = end === -1 ? source.length : end + 3;
			if (lineStart) ranges.push([i, stop]);
			i = stop - 1;
			lineStart = false;
			continue;
		}
		if (char === '"' || char === "'") {
			i = stringEnd(source, i);
			lineStart = false;
			continue;
		}
		if (char === '#' && (lineStart || /\s/.test(source[i - 1]))) {
			const end = source.indexOf('\n', i);
			const stop = end === -1 ? source.length : end;
			ranges.push([i, stop]);
			i = stop - 1;
			continue;
		}
		if (!/\s/.test(char)) lineStart = false;
	}
	return ranges;
}

function leafTokens(node, sourceFile, visit) {
	if (node.kind >= ts.SyntaxKind.FirstJSDocNode && node.kind <= ts.SyntaxKind.LastJSDocNode) return;
	const children = node.getChildren(sourceFile);
	if (children.length === 0) visit(node);
	for (const child of children) leafTokens(child, sourceFile, visit);
}

function inlineText(node) {
	return ts.isStringLiteral(node) || ts.isNoSubstitutionTemplateLiteral(node) ? node : undefined;
}

function scriptComments(source, file) {
	const sourceFile = ts.createSourceFile(file, source, ts.ScriptTarget.Latest, true, ts.ScriptKind.TS);
	const seen = new Map();
	const add = (range) => seen.set(range.pos, [range.pos, range.end]);
	leafTokens(sourceFile, sourceFile, (token) => {
		ts.getLeadingCommentRanges(source, token.getFullStart())?.forEach(add);
		ts.getTrailingCommentRanges(source, token.getEnd())?.forEach(add);
	});

	const visit = (node) => {
		if (ts.isPropertyAssignment(node) && ts.isIdentifier(node.name)) {
			const literals =
				node.name.text === 'template'
					? [inlineText(node.initializer)]
					: node.name.text === 'styles'
						? ts.isArrayLiteralExpression(node.initializer)
							? node.initializer.elements.map(inlineText)
							: [inlineText(node.initializer)]
						: [];
			for (const literal of literals.filter(Boolean)) {
				const offset = literal.getStart(sourceFile) + 1;
				const text = literal.text;
				const inner =
					node.name.text === 'template' ? htmlComments(text) : stylesheet(cStyleComments(text, { lineComments: false }));
				for (const [start, end, inStylesheet] of inner) seen.set(offset + start, [offset + start, offset + end, inStylesheet]);
			}
		}
		ts.forEachChild(node, visit);
	};
	visit(sourceFile);
	return [...seen.values()];
}

const SCANNERS = [
	[/\.(ts|mts|cts|js|mjs|cjs)$/, scriptComments],
	[/\.html$/, htmlComments],
	[/\.scss$/, (source) => stylesheet(cStyleComments(source, { lineComments: true }))],
	[/\.css$/, (source) => stylesheet(cStyleComments(source, { lineComments: false }))],
	[/\.jsonc?$/, (source) => cStyleComments(source, { lineComments: true, quotes: ['"'] })],
	[/\.(sh|ya?ml)$/, (source) => hashComments(source)],
	[/\.py$/, (source) => hashComments(source, { docstrings: true })],
];

const IGNORED = [/^public\//, /^scripts\/comment-baseline\.json$/];

function trackedFiles() {
	return execFileSync('git', ['ls-files', '--cached', '--others', '--exclude-standard'], { cwd: ROOT, encoding: 'utf8' })
		.split('\n')
		.filter(Boolean)
		.filter((file) => !IGNORED.some((pattern) => pattern.test(file)))
		.filter((file) => existsSync(join(ROOT, file)));
}

function mergeAdjacent(source, ranges) {
	const merged = [];
	for (const range of ranges.sort((a, b) => a[0] - b[0])) {
		const last = merged.at(-1);
		const gap = last ? source.slice(last[1], range[0]) : '';
		if (last && /^\s*$/.test(gap) && (gap.match(/\n/g) ?? []).length <= 1) last[1] = range[1];
		else merged.push([...range]);
	}
	return merged;
}

export function commentsIn(file, source) {
	const scanner = SCANNERS.find(([pattern]) => pattern.test(file))?.[1];
	if (!scanner) return [];
	const counted = [];
	let continuing = null;
	for (const [start, end, inStylesheet = false] of scanner(source, file).sort((a, b) => a[0] - b[0])) {
		const text = source.slice(start, end);
		const gap = continuing === null ? null : source.slice(continuing, start);
		const continues = gap !== null && /^[ \t]*\r?\n[ \t]*$/.test(gap);
		if (isAllowed(text, inStylesheet)) continuing = NOT_TAILWIND.test(text) ? end : null;
		else if (continues) continuing = end;
		else {
			counted.push([start, end]);
			continuing = null;
		}
	}
	const lineOf = linesAt(source);
	return mergeAdjacent(source, counted).map(([start, end]) => ({
		line: lineOf(start),
		endLine: lineOf(end - 1),
		text: source.slice(start, end),
	}));
}

function currentCounts() {
	const counts = {};
	const comments = {};
	for (const file of trackedFiles()) {
		const found = commentsIn(file, readFileSync(join(ROOT, file), 'utf8'));
		if (found.length > 0) {
			counts[file] = found.length;
			comments[file] = found;
		}
	}
	return { counts, comments };
}

function sorted(counts) {
	return Object.fromEntries(Object.entries(counts).sort(([a], [b]) => a.localeCompare(b)));
}

const preview = (text) => text.replace(/\s+/g, ' ').slice(0, 100);

function main(args) {
	const { counts, comments } = currentCounts();
	const baseline = existsSync(BASELINE) ? JSON.parse(readFileSync(BASELINE, 'utf8')) : {};

	if (args[0] === '--list') {
		const prefix = args[1] ?? '';
		for (const [file, found] of Object.entries(sorted(comments))) {
			if (!file.startsWith(prefix)) continue;
			for (const comment of found) {
				const lines = comment.line === comment.endLine ? comment.line : `${comment.line}-${comment.endLine}`;
				console.log(`${file}:${lines}: ${preview(comment.text)}`);
			}
		}
		return 0;
	}

	const over = Object.keys(counts).filter((file) => counts[file] > (baseline[file] ?? 0));
	const under = Object.keys(baseline).filter((file) => (counts[file] ?? 0) < baseline[file]);

	for (const file of over) {
		const allowed = baseline[file] ?? 0;
		console.error(`${file}: ${counts[file]} comments, ${allowed === 0 ? 'and it had none' : `over its ${allowed}`}:`);
		for (const comment of comments[file]) console.error(`  ${file}:${comment.line}: ${preview(comment.text)}`);
	}

	if (args[0] === '--update') {
		const lowered = Object.fromEntries(
			Object.entries(baseline)
				.filter(([file]) => counts[file] > 0)
				.map(([file, allowed]) => [file, Math.min(allowed, counts[file])]),
		);
		writeFileSync(BASELINE, `${JSON.stringify(sorted(lowered), null, '\t')}\n`);
		const total = Object.values(lowered).reduce((sum, count) => sum + count, 0);
		console.log(`Baseline lowered for ${under.length} file${under.length === 1 ? '' : 's'}: ${total} comments left.`);
		if (over.length > 0) console.error('\nThe baseline never goes up: delete the comments above instead.');
		return over.length > 0 ? 1 : 0;
	}

	if (under.length > 0) {
		for (const file of under) console.error(`${file}: ${counts[file] ?? 0} comments, under its baseline of ${baseline[file]}`);
		console.error('\nLower the baseline to match: npm run check:comments -- --update');
	}
	if (over.length > 0) {
		console.error(
			'\nNo new comments: the code says what it does, and a decision behind it goes in an ADR (docs/adr/). ' +
				'Delete them, and see the delete-comment skill for where each kind goes.',
		);
	}
	if (over.length > 0 || under.length > 0) return 1;
	const total = Object.values(counts).reduce((sum, count) => sum + count, 0);
	console.log(`No new comments (${total} left in the baseline).`);
	return 0;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) process.exitCode = main(process.argv.slice(2));
