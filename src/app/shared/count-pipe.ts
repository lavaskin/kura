import { formatNumber } from '@angular/common';
import { inject, LOCALE_ID, Pipe, PipeTransform } from '@angular/core';

@Pipe({ name: 'count' })
export class CountPipe implements PipeTransform {
	private readonly locale = inject(LOCALE_ID);

	transform(count: number, one: string, many = `${one}s`): string {
		return `${formatNumber(count, this.locale)} ${count === 1 ? one : many}`;
	}
}
