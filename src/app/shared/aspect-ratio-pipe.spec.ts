import { TestBed } from '@angular/core/testing';
import { AspectRatioPipe } from './aspect-ratio-pipe';

describe('AspectRatioPipe', () => {
	const ratio = (width: number, height: number) =>
		TestBed.runInInjectionContext(() => new AspectRatioPipe()).transform(width, height);

	it('reduces the width and height to their smallest whole numbers, width first', () => {
		expect(ratio(1920, 1080)).toBe('16:9');
		expect(ratio(1920, 1200)).toBe('8:5');
		expect(ratio(1080, 1920)).toBe('9:16');
		expect(ratio(1000, 1000)).toBe('1:1');
	});

	it('keeps a ratio exact while neither side is over 32', () => {
		expect(ratio(3840, 1080)).toBe('32:9');
		expect(ratio(1080, 3840)).toBe('9:32');
	});

	it('falls back to a decimal with the shorter side as 1 when the reduced ratio is longer', () => {
		expect(ratio(2560, 1080)).toBe('2.37:1');
		expect(ratio(2894, 4093)).toBe('1:1.41');
	});

	it('keeps two decimal places, so a nearly square image is told apart from a square one', () => {
		expect(ratio(1919, 1918)).toBe('1.00:1');
		expect(ratio(1918, 1919)).toBe('1:1.00');
	});
});
