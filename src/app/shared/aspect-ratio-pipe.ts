import { formatNumber } from '@angular/common';
import { inject, LOCALE_ID, Pipe, PipeTransform } from '@angular/core';

const LARGEST_EXACT_TERM = 32;

@Pipe({ name: 'aspectRatio' })
export class AspectRatioPipe implements PipeTransform {
	private readonly locale = inject(LOCALE_ID);

	transform(width: number, height: number): string {
		const divisor = greatestCommonDivisor(width, height);
		const across = width / divisor;
		const down = height / divisor;
		if (across <= LARGEST_EXACT_TERM && down <= LARGEST_EXACT_TERM) {
			return `${across}:${down}`;
		}
		return width > height ? `${this.decimal(width / height)}:1` : `1:${this.decimal(height / width)}`;
	}

	private decimal(value: number): string {
		return formatNumber(value, this.locale, '1.2-2');
	}
}

function greatestCommonDivisor(a: number, b: number): number {
	return b === 0 ? a : greatestCommonDivisor(b, a % b);
}
