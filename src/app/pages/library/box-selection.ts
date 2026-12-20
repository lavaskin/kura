export interface Box {
	left: number;
	top: number;
	right: number;
	bottom: number;
}

export interface GridLayout {
	width: number;
	columns: number;
	rowHeight: number;
	gap: number;
	tiles: number;
}

export function boxBetween(x1: number, y1: number, x2: number, y2: number): Box {
	return { left: Math.min(x1, x2), top: Math.min(y1, y2), right: Math.max(x1, x2), bottom: Math.max(y1, y2) };
}

export function tilesInBox(box: Box, layout: GridLayout): number[] {
	const { width, columns, rowHeight, gap, tiles } = layout;
	const tileWidth = (width - gap * (columns - 1)) / columns;
	const tileHeight = rowHeight - gap;
	const rows = Math.ceil(tiles / columns);
	const indexes: number[] = [];
	const firstRow = Math.max(0, Math.floor(box.top / rowHeight));
	const lastRow = Math.min(rows - 1, Math.floor(box.bottom / rowHeight));
	for (let row = firstRow; row <= lastRow; row++) {
		const top = row * rowHeight;
		if (box.bottom <= top || box.top >= top + tileHeight) continue;
		for (let column = 0; column < columns; column++) {
			const left = column * (tileWidth + gap);
			const index = row * columns + column;
			if (index < tiles && box.right > left && box.left < left + tileWidth) indexes.push(index);
		}
	}
	return indexes;
}
