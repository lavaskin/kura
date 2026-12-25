import { Category } from '@app/models/category';
import { LibraryCategories } from '@app/services/categories.service';
import { placeOf } from './place';

describe('placeOf', () => {
	const names = ['series', 'body_style', 'photo_artist'];
	const byId = new Map(names.map((name, index) => [index + 1, { name } as Category]));
	const categories = { byId: () => byId } as unknown as LibraryCategories;

	it("names each category in words (regression: a category's name kept its underscores)", () => {
		const place = placeOf([1, 2], categories, 3);

		expect(place).toContain("body style's");
		expect(place).toContain("photo artist's");
	});

	it.each([
		['no levels', []],
		['a level whose category is gone', [1, 9]],
	])('names no folder with %s', (_, levels) => {
		expect(placeOf(levels, categories, 3)).toBe('its place');
	});
});
