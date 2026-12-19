export type CategoryColour = 'orange' | 'yellow' | 'lime' | 'green' | 'teal' | 'cyan' | 'blue' | 'indigo' | 'purple' | 'pink';

export interface Category {
	id: number;
	name: string;
	colour: CategoryColour;
	prefixes: string[];
	default: boolean;
	tagCount: number;
}

export interface CategoryChange {
	name?: string;
	colour?: CategoryColour;
	position?: number;
	default?: boolean;
}
