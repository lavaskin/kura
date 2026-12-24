import { sourceLink } from './image-source';

describe('sourceLink', () => {
	it.each([
		['https://i.pximg.net/img-original/img/2022/10/08/00/00/12/101752123_p0.png', 'https://www.pixiv.net/artworks/101752123'],
		['https://i.pximg.net/img-master/img/2022/10/08/00/00/12/101752123_p12_master1200.jpg', 'https://www.pixiv.net/artworks/101752123'],
		['https://i.pximg.net/img-zip-ugoira/img/2020/08/25/10/01/26/83920673_ugoira1920x1080.zip', 'https://www.pixiv.net/artworks/83920673'],
	])("opens the artwork's page for pixiv's file %s", (source, link) => {
		expect(sourceLink(source)).toBe(link);
	});

	it.each([
		'https://www.pixiv.net/artworks/101752123',
		'https://pixiv.pximg.net/fanbox/public/images/post/123/cover/456.jpeg',
		'https://example.com/img/2022/101752123_p0.png',
	])('leaves %s as it is', (source) => {
		expect(sourceLink(source)).toBe(source);
	});

	it('returns null for null', () => {
		expect(sourceLink(null)).toBeNull();
	});
});
