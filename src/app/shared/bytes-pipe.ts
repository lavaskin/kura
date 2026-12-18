import { formatNumber } from '@angular/common';
import { inject, LOCALE_ID, Pipe, PipeTransform } from '@angular/core';

const UNITS = ['bytes', 'KB', 'MB', 'GB', 'TB'];

@Pipe({ name: 'bytes' })
export class BytesPipe implements PipeTransform {
	private readonly locale = inject(LOCALE_ID);

	transform(bytes: number): string {
		const unit = Math.min(UNITS.length - 1, Math.max(0, Math.floor(Math.log(bytes) / Math.log(1024))));
		const value = bytes / 1024 ** unit;
		return `${formatNumber(value, this.locale, unit === 0 || value >= 100 ? '1.0-0' : '1.0-1')} ${UNITS[unit]}`;
	}
}
