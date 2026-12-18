import { Route } from '@angular/router';
import { routes } from './app.routes';

async function childrenOf(route: Route): Promise<Route[]> {
	if (!route.loadChildren) return route.children ?? [];
	const loaded: unknown = await route.loadChildren();
	return Array.isArray(loaded) ? loaded : [];
}

async function pageRoutes(list: Route[], parent = '', inheritedTitle?: Route['title']): Promise<[string, Route['title']][]> {
	const found = await Promise.all(list.map(async (route) => {
		const path = [parent, route.path].filter(Boolean).join('/');
		const title = route.title ?? inheritedTitle;
		const own: [string, Route['title']][] = route.component || route.loadComponent ? [[`/${path}`, title]] : [];
		return [...own, ...await pageRoutes(await childrenOf(route), path, title)];
	}));
	return found.flat();
}

const pages = await pageRoutes(routes);

describe('app routes', () => {
	it('finds the pages, including the catch-all', () => {
		expect(pages.map(([path]) => path)).toEqual(expect.arrayContaining(['/', '/**']));
	});

	it.each(pages)('gives %s a title, so a new page has to have one', (_, title) => {
		expect(title).toBeTruthy();
	});
});
