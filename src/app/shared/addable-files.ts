export const ADDABLE_EXTENSIONS = ['.png', '.jpg', '.jpeg', '.webp', '.gif', '.avif', '.bmp', '.mp4', '.webm', '.mov', '.mkv'] as const;

export const ADDABLE_ACCEPT = ADDABLE_EXTENSIONS.join(',');

export const WHAT_KURA_READS = 'kura reads pictures and animations in PNG, JPEG, WebP, GIF, AVIF and BMP, and videos in MP4, WebM, MOV and MKV.';

export function isAddable(name: string): boolean {
	const dot = name.lastIndexOf('.');
	const extension = dot < 0 ? '' : name.slice(dot).toLowerCase();
	return ADDABLE_EXTENSIONS.some((addable) => addable === extension);
}
