export type TagSource = 'hand' | 'folder' | 'suggestion';
export type TagSort = 'count' | 'least' | 'name';

export interface Tag {
	id: number;
	name: string;
	categoryId: number;
	count: number;
}

export interface KeyedTag {
	key: number;
	tag: Tag;
}

export interface TagList {
	tags: Tag[];
	total: number;
}

export interface TypedTag {
	id: number | null;
	name: string;
	categoryId: number | null;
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
	categoryId?: number;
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
	created: boolean;
	deleted: boolean;
}

export interface SelectedTag {
	id: number;
	name: string;
	categoryId: number;
	count: number;
	given: number;
	removable: number;
	impliedBy: string[];
}

export interface TaggedImages {
	tagId: number;
	ids: number[];
	created: boolean;
}
