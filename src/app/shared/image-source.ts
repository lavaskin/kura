const PIXIV_FILE = /^https?:\/\/i\.(?:pximg|pixiv)\.net\/.*\/img\/.*\/(\d+)(?:_[^/]*)?\.\w+$/i;

export function sourceLink(source: string): string;
export function sourceLink(source: string | null): string | null;
export function sourceLink(source: string | null): string | null {
	if (source === null) return null;
	const artwork = PIXIV_FILE.exec(source)?.[1];
	return artwork === undefined ? source : `https://www.pixiv.net/artworks/${artwork}`;
}
