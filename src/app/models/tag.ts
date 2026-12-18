export type TagCategory = 'artist' | 'series' | 'character' | 'general' | 'meta';
export type TagSource = 'hand' | 'folderRule' | 'suggestion';
export type TagSort = 'count' | 'name';

export interface Tag {
	id: number;
	name: string;
	category: TagCategory;
	count: number;
}

export interface TagList {
	tags: Tag[];
	total: number;
}

export interface TagCompletion extends Tag {
	alias: string | null;
}

export interface TagDetails {
	tag: Tag;
	description: string;
	aliases: string[];
	parents: Tag[];
	children: Tag[];
}

export interface TagChange {
	name?: string;
	category?: TagCategory;
	description?: string;
	merge?: boolean;
}

export interface ImageTag extends Tag {
	source: TagSource | null;
	impliedBy: string[];
}

export interface ImageTags {
	tagId: number;
	tags: ImageTag[];
}
