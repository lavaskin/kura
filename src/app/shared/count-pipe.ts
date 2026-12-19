import { formatNumber } from '@angular/common';
import { inject, LOCALE_ID, Pipe, PipeTransform } from '@angular/core';

export function count(value: number, locale: string, one: string, many = `${one}s`): string {
	return `${formatNumber(value, locale)} ${value === 1 ? one : many}`;
}

@Pipe({ name: 'count' })
export class CountPipe implements PipeTransform {
	private readonly locale = inject(LOCALE_ID);

	transform(value: number, one: string, many?: string): string {
		return count(value, this.locale, one, many);
	}
}
