import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Library } from '@app/models/library';
import { injectReloadWhenChanged } from './open-library';

describe('injectReloadWhenChanged', () => {
	it('reloads when the open library changes, not when it first loads, changes elsewhere or gives way to another', () => {
		const library = signal<Library | undefined>(undefined);
		let reloads = 0;
		const reloadsAfter = (change: Partial<Library>): number => {
			library.set({ ...library(), ...change } as Library);
			TestBed.tick();
			return reloads;
		};
		TestBed.runInInjectionContext(() =>
			injectReloadWhenChanged(
				library,
				(open) => [open.imageCount],
				() => reloads++,
			),
		);

		expect(reloadsAfter({ id: 'teyvat', imageCount: 1 })).toBe(0);
		expect(reloadsAfter({ name: 'Teyvat' })).toBe(0);
		expect(reloadsAfter({ imageCount: 2 })).toBe(1);
		expect(reloadsAfter({ id: 'liyue', imageCount: 3 })).toBe(1);
		expect(reloadsAfter({ imageCount: 4 })).toBe(2);
	});
});
