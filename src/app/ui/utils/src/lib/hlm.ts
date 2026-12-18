import { brnClasses, type BrnClassesOptions } from '@spartan-ng/brain/core';
import { type ClassValue, cn } from 'cn';

export const hlm = cn;

export function classes(computed: () => ClassValue[] | string, options: Omit<BrnClassesOptions, 'merge'> = {}) {
	brnClasses(computed, { ...options, merge: hlm });
}
