vi.stubEnv('TZ', 'America/New_York');

Element.prototype.scrollIntoView ??= () => undefined;

const view = document.defaultView!;
view.matchMedia ??= (query: string): MediaQueryList => ({
	matches: false,
	media: query,
	onchange: null,
	addEventListener: () => undefined,
	removeEventListener: () => undefined,
	addListener: () => undefined,
	removeListener: () => undefined,
	dispatchEvent: () => false,
});
