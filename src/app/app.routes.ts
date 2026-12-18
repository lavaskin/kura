import { Routes } from '@angular/router';
import { libraryTitle } from './pages/library/library-title';

export const routes: Routes = [
	{
		path: '',
		title: 'Libraries',
		loadComponent: () => import('./pages/libraries/libraries.page').then((m) => m.LibrariesPage),
	},
	{
		path: 'libraries/:id',
		title: libraryTitle,
		loadComponent: () => import('./pages/library/library.page').then((m) => m.LibraryPage),
		children: [
			{
				path: 'images/:imageId',
				loadComponent: () => import('./pages/image/image.page').then((m) => m.ImagePage),
			},
		],
	},
	{
		path: '**',
		title: 'Page not found',
		loadComponent: () => import('./pages/not-found/not-found.page').then((m) => m.NotFoundPage),
	},
];
