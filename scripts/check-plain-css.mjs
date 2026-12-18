#!/usr/bin/env node
import { readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('..', import.meta.url));
const APP = join(ROOT, 'src/app');
const SKIP_MARKER = 'Not Tailwind:';

const BREAKPOINTS = ['40rem', '48rem', '64rem', '80rem', '96rem'];
const CONTAINER_SIZES = ['16rem', '18rem', '20rem', '24rem', '28rem', '32rem', '36rem', '42rem', '48rem', '56rem', '64rem', '72rem', '80rem'];

function onScale(value) {
	const rem = /^(-?\d*\.?\d+)rem$/.exec(value);
	if (rem) return Number.isInteger(Number(rem[1]) * 16);
	const px = /^(-?\d+)px$/.exec(value);
	return Boolean(px);
}

const LONE_VARIABLE = /^var\(--[\w-]+\)$/;

const LENGTH_KEYWORDS = new Set(['0', 'auto', '100%', '50%', '25%', '75%', '100vh', '100dvh', '100svh', '100vw', 'fit-content', 'min-content', 'max-content']);

function isLength(value) {
	return onScale(value) || LENGTH_KEYWORDS.has(value) || LONE_VARIABLE.test(value);
}

function allParts(value, test) {
	const parts = value.split(/\s+/);
	return parts.length > 0 && parts.every(test);
}

const KEYWORD = /^-?[a-z-]+$/;
const COLOR_KEYWORDS = new Set(['transparent', 'inherit', 'currentColor', 'currentcolor']);
const isColor = (value) => COLOR_KEYWORDS.has(value) || LONE_VARIABLE.test(value);

const SPACING_PROPERTIES = [
	'gap', 'row-gap', 'column-gap', 'margin', 'margin-top', 'margin-right', 'margin-bottom', 'margin-left', 'margin-block',
	'margin-inline', 'padding', 'padding-top', 'padding-right', 'padding-bottom', 'padding-left', 'padding-block',
	'padding-inline', 'inset', 'top', 'right', 'bottom', 'left', 'width', 'height', 'min-width', 'min-height', 'max-width',
	'max-height', 'flex-basis', 'scroll-margin-top', 'scroll-margin-bottom',
];

const PLAIN = {
	display: (v) => ['block', 'inline', 'inline-block', 'flex', 'inline-flex', 'grid', 'inline-grid', 'none', 'contents', 'flow-root', 'table', 'table-cell', 'list-item'].includes(v),
	position: (v) => ['static', 'relative', 'absolute', 'fixed', 'sticky'].includes(v),
	'flex-direction': (v) => KEYWORD.test(v),
	'flex-wrap': (v) => KEYWORD.test(v),
	'align-items': (v) => KEYWORD.test(v),
	'align-self': (v) => KEYWORD.test(v),
	'align-content': (v) => KEYWORD.test(v),
	'justify-content': (v) => KEYWORD.test(v),
	'justify-items': (v) => KEYWORD.test(v),
	'justify-self': (v) => KEYWORD.test(v),
	'place-items': (v) => KEYWORD.test(v),
	'place-content': (v) => KEYWORD.test(v),
	flex: (v) => ['1', 'none', 'auto', 'initial'].includes(v) || /^\d+ \d+ (\S+)$/.test(v) && isLength(v.split(' ')[2]),
	'flex-grow': (v) => /^\d+$/.test(v),
	'flex-shrink': (v) => /^\d+$/.test(v),
	order: (v) => /^-?\d+$/.test(v),
	...Object.fromEntries(SPACING_PROPERTIES.map((property) => [property, (v) => allParts(v, isLength)])),
	'font-size': (v) => LONE_VARIABLE.test(v),
	'font-weight': (v) => /^([1-9]00|normal|bold)$/.test(v),
	'font-style': (v) => ['normal', 'italic'].includes(v),
	'line-height': (v) => ['1', '1.25', '1.375', '1.5', '1.625', '2', 'normal'].includes(v) || onScale(v),
	'letter-spacing': (v) => ['normal', '0', '-0.05em', '-0.025em', '0.025em', '0.05em', '0.1em'].includes(v),
	color: isColor,
	background: isColor,
	'background-color': isColor,
	'border-color': isColor,
	'border-width': (v) => allParts(v, (part) => /^\d+px$|^0$/.test(part)),
	'border-style': (v) => ['solid', 'dashed', 'dotted', 'double', 'none'].includes(v),
	border: (v) => v === '0' || v === 'none' || allParts(v, (part) => /^\d+px$/.test(part) || ['solid', 'dashed', 'dotted'].includes(part) || isColor(part)),
	'border-radius': (v) => ['0', '50%', '999px', '9999px'].includes(v) || LONE_VARIABLE.test(v),
	'text-align': (v) => ['left', 'right', 'center', 'start', 'end', 'justify'].includes(v),
	'text-transform': (v) => ['uppercase', 'lowercase', 'capitalize', 'none'].includes(v),
	'text-decoration': (v) => ['none', 'underline', 'line-through'].includes(v),
	'text-overflow': (v) => ['ellipsis', 'clip'].includes(v),
	'white-space': (v) => KEYWORD.test(v),
	'overflow-wrap': (v) => ['normal', 'anywhere', 'break-word'].includes(v),
	'word-break': (v) => KEYWORD.test(v),
	overflow: (v) => KEYWORD.test(v),
	'overflow-x': (v) => KEYWORD.test(v),
	'overflow-y': (v) => KEYWORD.test(v),
	'list-style': (v) => v === 'none',
	'list-style-type': (v) => KEYWORD.test(v),
	cursor: (v) => KEYWORD.test(v),
	'user-select': (v) => KEYWORD.test(v),
	'pointer-events': (v) => ['none', 'auto'].includes(v),
	visibility: (v) => KEYWORD.test(v),
	'vertical-align': (v) => KEYWORD.test(v),
	opacity: (v) => /^(0|1|0?\.\d+)$/.test(v),
	'z-index': (v) => /^(-?\d+|auto)$/.test(v),
	'aspect-ratio': (v) => /^(\d+( \/ \d+)?|auto)$/.test(v),
	'grid-template-columns': (v) => /^repeat\(\d+, minmax\(0, 1fr\)\)$|^none$|^subgrid$/.test(v),
	'grid-template-rows': (v) => /^repeat\(\d+, minmax\(0, 1fr\)\)$|^none$|^subgrid$/.test(v),
	'grid-auto-flow': (v) => /^(row|column)?( ?dense)?$/.test(v),
	'box-sizing': (v) => KEYWORD.test(v),
	'table-layout': (v) => ['auto', 'fixed'].includes(v),
	'border-collapse': (v) => ['collapse', 'separate'].includes(v),
};

function isPlain([property, value]) {
	const test = PLAIN[property];
	return Boolean(test) && !value.includes('!important') && test(value);
}

class Unclosed extends Error {
	constructor(what, line) {
		super(`${what} that's never closed`);
		this.line = line;
	}
}

function closing(css, token, from, what, line) {
	const end = css.indexOf(token, from);
	if (end === -1) throw new Unclosed(what, line);
	return end;
}

function queriesOf(stack) {
	return stack.filter((frame) => frame.kind === 'at').map((frame) => frame.prelude);
}

function rulesOf(css, { lineComments }) {
	const rules = [];
	const stack = [];
	let text = '';
	let comments = '';
	let line = 1;
	let startLine = 1;

	const current = () => [...stack].reverse().find((frame) => frame.kind === 'rule');

	for (let i = 0; i < css.length; i++) {
		const char = css[i];
		if (char === '\n') line++;

		if (char === '/' && css[i + 1] === '*') {
			const end = closing(css, '*/', i + 2, 'A comment', line);
			const comment = css.slice(i, end + 2);
			comments += comment;
			line += (comment.match(/\n/g) ?? []).length;
			i = end + 1;
			continue;
		}
		if (lineComments && char === '/' && css[i + 1] === '/' && css[i - 1] !== ':') {
			const end = css.indexOf('\n', i);
			comments += css.slice(i, end === -1 ? css.length : end);
			i = (end === -1 ? css.length : end) - 1;
			continue;
		}
		if (char === '#' && css[i + 1] === '{') {
			const end = closing(css, '}', i, 'An interpolation', line);
			text += css.slice(i, end + 1);
			i = end;
			continue;
		}
		if (char === '"' || char === "'") {
			const end = closing(css, char, i + 1, 'A string', line);
			text += css.slice(i, end + 1);
			i = end;
			continue;
		}

		if (char === '{') {
			const prelude = text.trim();
			const rule = current();
			if (prelude.startsWith('@')) {
				stack.push({ kind: 'at', prelude });
			} else {
				const selector = rule ? nest(rule.selector, prelude) : prelude;
				const frame = { kind: 'rule', selector, queries: queriesOf(stack), declarations: [], comments, line: startLine };
				stack.push(frame);
				rules.push(frame);
			}
			text = '';
			comments = '';
			startLine = line;
		} else if (char === ';' || char === '}') {
			const declaration = text.trim();
			if (declaration && declaration.includes(':')) {
				const at = stack.at(-1);
				const rule = current();
				if (rule) {
					const [property, ...value] = declaration.split(':');
					const target = at?.kind === 'at' ? ruleUnderQuery(rules, rule, stack, startLine) : rule;
					target.declarations.push([property.trim(), value.join(':').trim()]);
				}
			}
			if (char === '}') stack.pop();
			text = '';
			comments = '';
			startLine = line;
		} else {
			if (!text.trim() && /\S/.test(char)) startLine = line;
			text += char;
		}
	}
	return rules;
}

function nest(parent, child) {
	return child
		.split(',')
		.map((part) => (part.includes('&') ? part.replaceAll('&', parent) : `${parent} ${part.trim()}`))
		.join(',');
}

function ruleUnderQuery(rules, rule, stack, line) {
	const queries = queriesOf(stack);
	const key = `${rule.selector}|${queries.join('|')}`;
	let frame = rules.find((candidate) => candidate.key === key);
	if (!frame) {
		frame = { kind: 'rule', key, selector: rule.selector, queries, declarations: [], comments: rule.comments, line };
		rules.push(frame);
	}
	return frame;
}

function isVariant(prelude) {
	const match = /^@(media|container)\s*\(width\s*(>=|<)\s*([\d.]+rem)\)$/.exec(prelude);
	if (!match) return false;
	return (match[1] === 'media' ? BREAKPOINTS : CONTAINER_SIZES).includes(match[3]);
}

function plainRules(css, file, { offset = 0, lineComments = true } = {}) {
	return rulesOf(css, { lineComments })
		.filter((rule) => /^(\.[A-Za-z_][\w-]*|:host)$/.test(rule.selector.trim()))
		.filter((rule) => rule.queries.every(isVariant))
		.filter((rule) => rule.declarations.length > 0 && rule.declarations.every(isPlain))
		.filter((rule) => !rule.comments.includes(SKIP_MARKER))
		.map((rule) => ({ file, line: rule.line + offset, selector: rule.selector.trim(), queries: rule.queries, declarations: rule.declarations }));
}

const QUOTES = ['`', "'", '"'];

function stringEnd(source, open) {
	for (let i = open + 1; i < source.length; i++) {
		if (source[i] === '\\') i++;
		else if (source[i] === source[open]) return i;
	}
	return -1;
}

function inlineStyles(source) {
	const found = [];
	const add = (open) => {
		const end = stringEnd(source, open);
		if (end === -1) return -1;
		found.push({ css: source.slice(open + 1, end), line: source.slice(0, open + 1).split('\n').length - 1 });
		return end;
	};

	const pattern = /styles:\s*/g;
	let match;
	while ((match = pattern.exec(source))) {
		let i = pattern.lastIndex;
		if (QUOTES.includes(source[i])) {
			add(i);
		} else if (source[i] === '[') {
			for (i++; i < source.length; i++) {
				if (QUOTES.includes(source[i])) {
					i = add(i);
					if (i === -1) break;
				} else if (source[i] !== ',' && /\S/.test(source[i])) {
					break;
				}
			}
		}
	}
	return found;
}

function* filesIn(directory) {
	for (const entry of readdirSync(directory, { withFileTypes: true })) {
		const path = join(directory, entry.name);
		if (entry.isDirectory()) yield* filesIn(path);
		else yield path;
	}
}

const problems = [];
const unreadable = [];

function check(css, file, options) {
	try {
		problems.push(...plainRules(css, file, options));
	} catch (error) {
		if (!(error instanceof Unclosed)) throw error;
		unreadable.push(`${file}:${error.line + (options.offset ?? 0)}: ${error.message}, so it can't be checked`);
	}
}

for (const path of filesIn(APP)) {
	const file = relative(ROOT, path);
	if (/\.(scss|css)$/.test(path)) {
		check(readFileSync(path, 'utf8'), file, { lineComments: path.endsWith('.scss') });
	} else if (path.endsWith('.ts') && !path.endsWith('.spec.ts')) {
		for (const { css, line } of inlineStyles(readFileSync(path, 'utf8'))) {
			check(css, file, { offset: line, lineComments: false });
		}
	}
}

for (const message of unreadable) {
	console.error(message);
}
if (problems.length > 0) {
	for (const problem of problems) {
		const where = problem.queries.length > 0 ? ` (in ${problem.queries.join(' ')})` : '';
		const declarations = problem.declarations.map(([property, value]) => `${property}: ${value}`).join('; ');
		console.error(`${problem.file}:${problem.line}: ${problem.selector}${where} is only plain layout and text: ${declarations}`);
	}
	console.error(
		`\n${problems.length} rule${problems.length === 1 ? '' : 's'} Tailwind already says. Put the utilities in the template ` +
			`(a host's in its \`host: { class }\`) and drop the rule, or, if it has to stay, say why over it: // ${SKIP_MARKER} <why>`,
	);
}
if (unreadable.length > 0 || problems.length > 0) {
	process.exit(1);
}
console.log('No component rules that Tailwind already says.');
